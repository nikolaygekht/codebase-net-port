using CodeBase.Net.Cdx;
using CodeBase.Net.Expressions;

namespace CodeBase.Net.Dbf;

/// <summary>
/// Navigates a table's records in a tag's order, by moving the tag and then reading the record it names.
///
/// This is the part that belongs to neither subsystem. The index knows about keys and record numbers; the
/// table knows about records and a cursor; this couples them, and carries the two behaviours the C library
/// has here that neither half would predict:
///
/// An entry naming a record the table does not have is **skipped**, in the direction of travel, rather
/// than refused (d4skip.c:1296-1308). The C library's own comment says why — another process may have
/// added a key before the record — and a reader that refused would fail on a file it reads.
///
/// Running out of entries sets **both** end flags (d4skip.c:1281-1285), which is the same shape an empty
/// table has. The port already models the two ends separately, so it can be faithful here at no cost.
///
/// Governing specification: CDX-FORMAT.md section 2, DBF-FORMAT.md section 2.3.
/// </summary>
internal sealed class TableTagCursor
{
    private readonly Tag tag;
    private readonly TagCursor cursor;
    private readonly IReadOnlyList<FieldDefinition> fields;
    private readonly int codePage;
    private readonly EvaluationContext evaluation;
    private readonly string alias;
    private readonly bool longFieldNames;

    private SeekConverter? converter;
    private IKeyValueSource? source;
    private byte[]? buffer;
    private KeySearch active;
    private bool searching;

    /// <summary>
    /// Initializes a new instance over a tag.
    /// </summary>
    /// <param name="tag">The tag whose order to follow.</param>
    /// <param name="fields">The fields of the table, which say what the tag's keys are made of.</param>
    /// <param name="codePage">The table's code page, which says which weights a collation means.</param>
    /// <param name="evaluation">What evaluating the tag's expression needs besides the record.</param>
    /// <param name="alias">The name a field reference in the expression may be qualified by.</param>
    /// <param name="longFieldNames">Whether the table stores long field names, from its header.</param>
    /// <exception cref="CodeBaseException">
    /// The tag's key expression is not one this library can type, so its keys cannot be padded correctly.
    /// </exception>
    public TableTagCursor(
        Tag tag,
        IReadOnlyList<FieldDefinition> fields,
        int codePage,
        EvaluationContext evaluation,
        string alias,
        bool longFieldNames)
    {
        this.tag = tag;
        this.fields = fields;
        this.codePage = codePage;
        this.evaluation = evaluation;
        this.alias = alias;
        this.longFieldNames = longFieldNames;

        // Resolving the converter here is the point rather than a side effect. It compiles the tag's
        // key expression, and a tag whose expression this library cannot read has to be refused when
        // a caller asks to use the tag — not part-way through a walk, when the first leaf block
        // happens to be decoded or the first key happens to be built. It subsumes the pad byte, which
        // used to be forced here for the same reason and comes off the same compile now.
        _ = Converter;

        cursor = tag.Inner.OpenCursor();
    }

    /// <summary>Gets the tag being followed.</summary>
    public Tag Tag => tag;

    /// <summary>Gets the tag's compiled key expression, which resolving the converter produced.</summary>
    public CompiledExpression Compiled => Converter.Compiled;

    /// <summary>
    /// Gets what the tag's keys are made of.
    /// </summary>
    /// <value>
    /// The query optimizer reads it to decide whether it may answer a term with this tag, because the
    /// reference implementation refuses four key types outright (r4log.c:127-139).
    /// </value>
    public KeyKind KeyKind => Converter.Kind;

    /// <summary>Gets a value indicating whether the tag's keys carry the leading null marker.</summary>
    public bool KeyCanBeAbsent => Converter.HasNullIndicator;


    /// <summary>Gets a value indicating whether a search is running that Next can continue.</summary>
    public bool HasSearch => searching;

    /// <summary>
    /// Forgets the active search, so a later Next cannot continue one the caller has moved away from.
    /// </summary>
    /// <remarks>
    /// Called by every positioning move that is not a seek. A search that outlived the position it
    /// was made for would answer a question nobody asked.
    /// </remarks>
    public void ForgetSearch() => searching = false;

    /// <summary>
    /// Forgets the block this cursor holds as well as any search in progress.
    /// </summary>
    /// <remarks>
    /// The per-tag half of dropping a table's cached blocks: the pool's windows are the engine's, and
    /// this is the copy a parked cursor is still holding.
    /// </remarks>
    public void ForgetBlocks()
    {
        cursor.Forget();
        searching = false;
    }

    /// <summary>
    /// Builds a search over this tag's keys, into the cursor's own buffer.
    /// </summary>
    /// <param name="value">The value to look for, in its stored form.</param>
    /// <param name="prefix">Whether a short value stands for a prefix rather than a whole key.</param>
    /// <returns>The search.</returns>
    /// <exception cref="CodeBaseException">
    /// The tag's keys are not character, so text is not a value they can be searched for.
    /// </exception>
    public KeySearch SearchFor(ReadOnlySpan<byte> value, bool prefix)
    {
        SeekConverter resolved = Converter;
        int indicator = resolved.HasNullIndicator ? 1 : 0;
        Span<byte> into = Buffer.AsSpan(indicator);
        int length;

        switch (resolved.Kind)
        {
            case KeyKind.Character when resolved.Conversion != KeyConversion.None:
                // The tag stores ASCEND or DESCEND of the text, so the text is converted the same way
                // before it is sought (ADR-64).
                length = ConversionSearch.Write(resolved, value, prefix, into);
                break;

            case KeyKind.Character:
                length = prefix ? Math.Min(value.Length, into.Length) : into.Length;
                value[..Math.Min(value.Length, into.Length)].CopyTo(into);
                if (!prefix)
                    into[Math.Min(value.Length, into.Length)..].Fill(resolved.PadByte);
                break;

            case KeyKind.WideCharacter:
                length = WideSearch(value, prefix, into);
                break;

            case KeyKind.CollatedWideCharacter when prefix:
                length = CollatedKey.WriteWideSearch(
                    value[..(Math.Min(value.Length, resolved.Compiled.Length) & ~1)],
                    resolved.Collation,
                    resolved.CodePage,
                    into);
                break;

            case KeyKind.CollatedWideCharacter:
                // A whole search pads the text with U+2000 to the field's width, as CodeBase blanks a
                // stored value, so it weighs to the key of the text that was assigned (ADR-85).
                Span<byte> wide = stackalloc byte[resolved.Compiled.Length];
                for (int i = 0; i + 1 < wide.Length; i += 2)
                {
                    wide[i] = 0x00;
                    wide[i + 1] = 0x20;
                }

                value[..(Math.Min(value.Length, wide.Length) & ~1)].CopyTo(wide);
                length = CollatedKey.WriteWide(wide, resolved.Collation, resolved.CodePage, into);
                break;

            case KeyKind.CollatedCharacter when prefix:
                length = CollatedKey.WriteSearch(
                    value, resolved.Collation, resolved.CodePage, resolved.KeyLength, into);
                break;

            case KeyKind.CollatedCharacter:
                // A whole-key search weighs the value at the expression's own width, padding first,
                // so that its tails land where a stored key's do. The width is the expression's
                // result length and not half the key length: those two agree only because a
                // collation that adds one byte per character doubles a bare field's width, and an
                // expression's key length is its own arithmetic.
                Span<byte> padded = stackalloc byte[resolved.Compiled.Length];
                padded.Fill((byte)' ');
                value[..Math.Min(value.Length, padded.Length)].CopyTo(padded);
                length = CollatedKey.Write(
                    padded, resolved.Collation, resolved.CodePage, includeTails: true, into);
                break;

            default:
                // Text is not converted into a number, a date or a truth value. Read as a field's
                // stored bytes it would seek a plausible wrong key — a numeric tag the key for zero —
                // so it is refused before the buffer or the running search is touched. Seek takes
                // the exact type (ADR-58).
                throw new CodeBaseException(
                    ErrorCode.Info,
                    $"Tag '{tag.Name}' holds {resolved.Kind} keys, so it cannot be searched for text. " +
                    TypedSeekFor(resolved.Kind));
        }

        active = KeySearch.Into(Buffer, Indicated(indicator, length), resolved.KeyLength, resolved.PadByte);
        searching = true;

        return active;
    }


    /// <summary>
    /// Writes UTF-16 text as a wide tag's key, each code unit swapped (i4conv.c:184-189).
    /// </summary>
    /// <param name="value">The text, little-endian UTF-16.</param>
    /// <param name="prefix">Whether a short value stands for a prefix rather than a whole key.</param>
    /// <param name="into">Where to write, the key's width.</param>
    /// <returns>How many bytes the search compares.</returns>
    /// <value>
    /// Whole code units only, so a key is never cut between the two bytes of one. A whole-key search
    /// is padded with U+2000, which is what CodeBase fills the rest of a wide field with when it
    /// assigns a shorter string, so a value is found by the text that was assigned.
    /// </value>
    private static int WideSearch(ReadOnlySpan<byte> value, bool prefix, Span<byte> into)
    {
        int length = Math.Min(value.Length, into.Length) & ~1;

        for (int i = 0; i < length; i += 2)
        {
            into[i] = value[i + 1];
            into[i + 1] = value[i];
        }

        if (prefix)
            return length;

        for (int i = length; i + 1 < into.Length; i += 2)
        {
            into[i] = 0x20;
            into[i + 1] = 0x00;
        }

        return into.Length;
    }

    /// <summary>Builds a search for a double-valued key.</summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>The search.</returns>
    /// <exception cref="CodeBaseException">This tag's keys are not numbers.</exception>
    public KeySearch SearchForDouble(double value) =>
        Numeric(KeyKind.Double, "a number", into => KeyTransform.FromDouble(value, into));

    /// <summary>Builds a search for an integer-valued key.</summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>The search.</returns>
    /// <exception cref="CodeBaseException">This tag's keys are not integers.</exception>
    public KeySearch SearchForInt32(int value) =>
        Numeric(KeyKind.Int32, "an integer", into => KeyTransform.FromInt32(value, into));

    /// <summary>Builds a search for a date-valued key.</summary>
    /// <param name="value">The date to look for.</param>
    /// <returns>The search.</returns>
    /// <exception cref="CodeBaseException">This tag's keys are not dates.</exception>
    public KeySearch SearchForDate(DateOnly value) =>
        Numeric(KeyKind.Date, "a date", into => KeyTransform.FromDate(value, into));

    /// <summary>Builds a search for a currency-valued key.</summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>The search.</returns>
    /// <exception cref="CodeBaseException">
    /// This tag's keys are not currencies, or the value has more than four decimals (ADR-80).
    /// </exception>
    /// <value>
    /// A currency holds ten-thousandths. The key transform would cut a fifth decimal off, and a seek
    /// for the cut value would then report Found for a value no key equals, so it is refused instead,
    /// before the search buffer that a running search still reads is touched.
    /// </value>
    public KeySearch SearchForCurrency(decimal value)
    {
        Expect(KeyKind.Currency, "a currency");

        if (decimal.Round(value, 4) != value)
        {
            throw new CodeBaseException(
                ErrorCode.Info,
                $"{value} has more than four decimals, and a currency is held in ten-thousandths, so no " +
                $"key in tag '{tag.Name}' can equal it.");
        }

        return Numeric(KeyKind.Currency, "a currency", into => KeyTransform.FromCurrency(value, into));
    }

    /// <summary>Builds a search for a datetime-valued key.</summary>
    /// <param name="value">The moment to look for, read as wall-clock time whatever its kind.</param>
    /// <returns>The search.</returns>
    /// <exception cref="CodeBaseException">
    /// This tag's keys are not datetimes, or a CodeBase type 7 tag is sought finer than a millisecond.
    /// </exception>
    /// <value>
    /// A T key is a whole second, so the moment is rounded half up to one, as the key, the text form
    /// and a read of the field all round it (ADR-78, ADR-79). A type 7 key keeps milliseconds and
    /// nothing finer, so a moment with ticks below one is refused rather than cut (ADR-80).
    /// </value>
    public KeySearch SearchForDateTime(DateTime value)
    {
        SeekConverter resolved = Expect(KeyKind.DateTime, "a datetime");
        bool keepMilliseconds = resolved.Compiled.ResultType == ExpressionType.TimestampWithMilliseconds;
        long ticks = value.TimeOfDay.Ticks;
        int milliseconds;

        if (keepMilliseconds)
        {
            if (ticks % TimeSpan.TicksPerMillisecond != 0)
            {
                throw new CodeBaseException(
                    ErrorCode.Info,
                    $"Tag '{tag.Name}' holds milliseconds and nothing finer, and {value:HH:mm:ss.fffffff} " +
                    "is not a whole millisecond.");
            }

            milliseconds = (int)(ticks / TimeSpan.TicksPerMillisecond);
        }
        else
        {
            milliseconds = (int)((ticks + (TimeSpan.TicksPerSecond / 2)) / TimeSpan.TicksPerSecond * 1000);
        }

        int julian = (int)FoxDate.ToJulian(value.Year, value.Month, value.Day);

        return Numeric(
            KeyKind.DateTime,
            "a datetime",
            into => KeyTransform.FromDateTime(julian, milliseconds, into, keepMilliseconds));
    }

    /// <summary>
    /// Names the seek a caller should have used for a tag of a kind that does not take text.
    /// </summary>
    /// <param name="kind">The tag's key kind.</param>
    /// <returns>A sentence for the end of a refusal.</returns>
    private static string TypedSeekFor(KeyKind kind) => kind switch
    {
        KeyKind.Double => "Seek it with a double.",
        KeyKind.Int32 => "Seek it with an int.",
        KeyKind.Date => "Seek it with a DateOnly.",
        KeyKind.Currency => "Seek it with a decimal.",
        KeyKind.DateTime => "Seek it with a DateTime.",
        _ => "No seek by value is available for this kind of key yet.",
    };

    /// <summary>
    /// Returns this tag's converter, refusing a tag whose keys are not of the kind a search is for.
    /// </summary>
    private SeekConverter Expect(KeyKind expected, string what)
    {
        SeekConverter resolved = Converter;

        if (resolved.Kind != expected)
        {
            throw new CodeBaseException(
                ErrorCode.Info,
                $"Tag '{tag.Name}' holds {resolved.Kind} keys, so it cannot be searched for {what}.");
        }

        return resolved;
    }

    private KeySearch Numeric(KeyKind expected, string what, KeyWriter write)
    {
        SeekConverter resolved = Expect(expected, what);

        int indicator = resolved.HasNullIndicator ? 1 : 0;
        int length = write(Buffer.AsSpan(indicator));

        active = KeySearch.Into(Buffer, Indicated(indicator, length), resolved.KeyLength, resolved.PadByte);
        searching = true;

        return active;
    }

    /// <summary>
    /// Writes a key's value bytes, returning how many were written.
    /// </summary>
    private delegate int KeyWriter(Span<byte> destination);

    /// <summary>
    /// Puts the leading byte of a key whose value can be absent in front of a search already written after it.
    /// </summary>
    /// <param name="indicator">One for a tag whose keys carry the byte, zero otherwise.</param>
    /// <param name="length">How many value bytes the search covers.</param>
    /// <returns>How many bytes the whole search covers.</returns>
    /// <value>
    /// Such a tag's keys begin with 0x80 for a value and are all zeros for an absent one, so a
    /// value is sought behind 0x80, as the reference seeks it (tfile4stok, D4SEEK.C:47-57, and the
    /// numeric forms at 154-156 and 177-179). Without it a value's first byte is compared against the
    /// indicator and nothing is found.
    /// </value>
    private int Indicated(int indicator, int length)
    {
        if (indicator == 0)
            return length;

        Buffer[0] = 0x80;
        return length + 1;
    }

    /// <summary>
    /// Positions on the first entry at or after a search value.
    /// </summary>
    /// <param name="search">The search.</param>
    /// <param name="recordCount">How many records the table holds.</param>
    /// <param name="record">The record reached, valid when the outcome is not Eof.</param>
    /// <returns>What the seek found.</returns>
    public SeekOutcome SeekAtOrAfter(KeySearch search, int recordCount, out int record) =>
        Landed(cursor.Seek(search), forwards: true, recordCount, out record);

    /// <summary>
    /// Positions on the last entry at or before a search value.
    /// </summary>
    /// <param name="search">The search.</param>
    /// <param name="recordCount">How many records the table holds.</param>
    /// <param name="record">The record reached, valid when the outcome is not Bof.</param>
    /// <returns>What the seek found.</returns>
    public SeekOutcome SeekAtOrBefore(KeySearch search, int recordCount, out int record) =>
        Landed(cursor.SeekAtOrBefore(search), forwards: false, recordCount, out record);

    /// <summary>
    /// Moves to the next entry still matching the active search.
    /// </summary>
    /// <param name="recordCount">How many records the table holds.</param>
    /// <param name="record">The record reached, valid when the outcome is Found.</param>
    /// <returns>What the step found.</returns>
    public SeekOutcome SeekNext(int recordCount, out int record) =>
        Landed(cursor.SeekNext(active), forwards: true, recordCount, out record);

    /// <summary>
    /// Moves to the previous entry still matching the active search.
    /// </summary>
    /// <param name="recordCount">How many records the table holds.</param>
    /// <param name="record">The record reached, valid when the outcome is Found.</param>
    /// <returns>What the step found.</returns>
    public SeekOutcome SeekPrevious(int recordCount, out int record) =>
        Landed(cursor.SeekPrevious(active), forwards: false, recordCount, out record);

    /// <summary>
    /// Turns a seek's landing into a record number, stepping over entries the table does not have.
    /// </summary>
    private SeekOutcome Landed(SeekOutcome outcome, bool forwards, int recordCount, out int record)
    {
        record = 0;

        if (outcome is SeekOutcome.Eof or SeekOutcome.Bof or SeekOutcome.NoEntry)
            return outcome;

        return Land(true, forwards, recordCount, out record)
            ? outcome
            : forwards ? SeekOutcome.Eof : SeekOutcome.Bof;
    }

    /// <summary>
    /// Gets the converter that turns values into this tag's keys, resolved on first use.
    /// </summary>
    public SeekConverter Converter =>
        converter ??= SeekConverter.For(
            tag.Inner.Header, fields, codePage, evaluation.Options, alias, longFieldNames);

    private IKeyValueSource Source => source ??= new ExpressionValueSource(Converter.Compiled, evaluation);

    private byte[] Buffer => buffer ??= new byte[Converter.KeyLength];

    /// <summary>
    /// Moves to the first record in the tag's order.
    /// </summary>
    /// <param name="recordCount">How many records the table holds.</param>
    /// <param name="record">The record number to read, valid only when this returns true.</param>
    /// <returns>Whether the tag reached a record the table has.</returns>
    public bool First(int recordCount, out int record) =>
        Land(cursor.Top(), forwards: true, recordCount, out record);

    /// <summary>
    /// Moves to the last record in the tag's order.
    /// </summary>
    /// <param name="recordCount">How many records the table holds.</param>
    /// <param name="record">The record number to read, valid only when this returns true.</param>
    /// <returns>Whether the tag reached a record the table has.</returns>
    public bool Last(int recordCount, out int record) =>
        Land(cursor.Bottom(), forwards: false, recordCount, out record);

    /// <summary>
    /// Moves by a number of entries in the tag's order.
    /// </summary>
    /// <param name="count">How far to move. Negative moves backwards; zero stays put.</param>
    /// <param name="recordCount">How many records the table holds.</param>
    /// <param name="record">The record number to read, valid unless this returns Nowhere.</param>
    /// <returns>How far it got.</returns>
    public TagLanding Step(int count, int recordCount, out int record)
    {
        long moved = cursor.Skip(count);

        if (moved == count)
            return Land(true, forwards: count >= 0, recordCount, out record) ? TagLanding.Moved : TagLanding.Nowhere;

        // Ran out of entries. Backwards, the C library puts the cursor back on the tag's first entry and
        // leaves that record readable, reporting only the beginning flag (tfile4skip's tfile4top,
        // I4TAG.C:2543-2549, and d4skip.c:1343-1354) — the same shape a backwards skip in record order
        // has. Forwards, the table is simply at its end (d4skip.c:1277-1279).
        if (count < 0 && Land(cursor.Top(), forwards: true, recordCount, out record))
            return TagLanding.Stopped;

        record = 0;
        return count < 0 ? TagLanding.Nowhere : TagLanding.AtEnd;
    }

    /// <summary>
    /// Positions the tag on whichever entry names a given record, so that stepping from it continues in
    /// the tag's order rather than from wherever the tag happened to be.
    /// </summary>
    /// <param name="record">The record the table's cursor is on.</param>
    /// <param name="current">The record buffer, which the key is rebuilt from.</param>
    /// <returns>Whether an entry for that record was found.</returns>
    /// <remarks>
    /// Needed because a caller may move by record number and then step in tag order. Finding the entry
    /// costs a walk, so it is done only when the two have actually drifted apart. The C library solves
    /// the same problem by re-deriving the record's key through the expression
    /// (d4seekSynchToCurrentPos, D4SEEK.C:1141), which needs the expression engine; walking is the
    /// version available now, and the difference is speed rather than answer.
    /// </remarks>
    public bool Synchronize(uint record, RecordBuffer current)
    {
        if (cursor.IsOnKey && cursor.Current.Record == record)
            return true;

        // Rebuild the key this record has in this tag, then descend to it. The tree is ordered by
        // key and not by record number, so looking for the number itself means reading every entry;
        // deriving the key turns that walk into a descent. It is what the reference does
        // (d4seekSynchToCurrentPos, D4SEEK.C:1141), and it does not need the expression engine here
        // because a selectable tag's expression is always a bare field name (ADR-28).
        byte[] into = Buffer;
        int length = RecordKey.Write(Converter, Source, current, (int)record, into);
        KeySearch key = KeySearch.Into(into, length, Converter.KeyLength, Converter.PadByte);

        // The record number is what picks this entry out of a run of equal keys, which is exactly
        // what SeekExact takes it for.
        bool exact = cursor.SeekExact(key, record) == SeekOutcome.Found;

        // A record the tag does not list still has a key, and the reference carries on from where
        // that key would sit rather than refusing: tfile4go leaves the cursor at the nearest entry
        // in byte order and reports that it was not the one asked for (d4skip.c:1248-1274,
        // I4TAG.C:1339-1516). A filtered or unique tag omits records for ordinary reasons, so this
        // is a normal path and not a corrupt one.
        AtNearest = !exact;

        if (!exact && !cursor.SeekNearestByBytes(key))
        {
            // Every key in the tag sorts below this record's, so there is nothing to carry on from
            // in that direction. The caller's step then runs off the end, which it would have done
            // from the record's own entry too.
            searching = false;
            return false;
        }

        // The search was built to find a position, not to answer a caller's question, so it must not
        // be left behind for SeekNext to continue.
        searching = false;

        return true;
    }

    /// <summary>
    /// Gets a value indicating whether the last synchronize landed near a record rather than on it.
    /// </summary>
    /// <value>
    /// True when the tag does not list the record the table's cursor is on, so the cursor sits at the
    /// nearest key instead. A step from there has already covered one entry, which is why the count
    /// is adjusted for it.
    /// </value>
    public bool AtNearest { get; private set; }


    /// <summary>
    /// Takes the entry the cursor landed on and skips forward over any that name records the table does
    /// not have.
    /// </summary>
    private bool Land(bool moved, bool forwards, int recordCount, out int record)
    {
        record = 0;

        if (!moved || !cursor.IsOnKey)
            return false;

        while (true)
        {
            uint named = cursor.Current.Record;

            if (named >= 1 && named <= (uint)recordCount)
            {
                record = (int)named;
                return true;
            }

            // An entry pointing past the end of the table: step over it the way the walk was headed.
            if (!(forwards ? cursor.Next() : cursor.Previous()))
                return false;
        }
    }
}

/// <summary>
/// How far a move through a tag got.
/// </summary>
internal enum TagLanding
{
    /// <summary>It moved as far as it was asked to, and named a record the table has.</summary>
    Moved,

    /// <summary>
    /// It ran out of entries backwards and stopped on the tag's first, whose record stays readable.
    /// </summary>
    Stopped,

    /// <summary>It ran out of entries going forwards, so the table is at its end.</summary>
    AtEnd,

    /// <summary>
    /// It got where it was going, but every entry there names a record the table does not have.
    /// </summary>
    Nowhere,
}
