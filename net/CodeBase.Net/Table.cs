using CodeBase.Net.Cdx;
using System.Text;
using CodeBase.Net.Dbf;
using CodeBase.Net.Expressions;
using CodeBase.Net.IO;
using CodeBase.Net.Memo;
using CodeBase.Net.Queries;
using CodeBase.Net.Relations;

namespace CodeBase.Net;

/// <summary>
/// An open table: its shape, and a cursor over its records.
///
/// The shape is what the header says about itself, all of it available without reading a record:
/// how many records there are and how wide they are, what fields exist and where each sits, whether
/// a memo file accompanies it, and what code page its text is in.
///
/// The cursor is one record deep. Moving it reads that record into a buffer the field accessors
/// then read out of, so a table holds one record at a time and moving is what changes it. A table
/// starts on no record: call [c]Top[/c], [c]Bottom[/c] or [c]Go[/c] before reading a field.
///
/// Closing a table closes the files it opened. Closing the engine that opened it does the same, so
/// a caller that keeps the engine in a using statement cannot leak a handle by forgetting a table.
///
/// **One operation at a time, and the caller's to enforce.** A table is not thread-safe, and the unit
/// that has to be serialised is not a call but a **sequence** of them: the cursor is the protocol, so
/// [c]Seek[/c] then [c]SeekNext[/c] then [c]GetString[/c] mean something only because the position
/// survives between them. A lock inside each method would make every call atomic and leave the sequence
/// wrong — another thread's [c]Seek[/c] landing between the first two hands the reader someone else's
/// record while every individual call behaves correctly — which is why there is none. Serialise around
/// your own unit of work, exactly as with a database connection.
///
/// **Moving between threads is fine; being in two at once is not.** What is forbidden is *concurrency*,
/// not *thread affinity*: an [c]await[/c] resuming on another pool thread is ordinary and safe, because
/// only one operation is in flight and the task machinery orders the writes. Breaking the rule is
/// **reported rather than tolerated** — a second operation entering while one is still running throws,
/// so a missing lock shows up as an exception instead of a plausible-looking wrong record.
///
/// Two *different* tables of one engine may be used in parallel. What they share is the engine's block
/// cache, and that is synchronised internally because its operations are self-contained.
/// </summary>
public sealed class Table : IDisposable
{
    private readonly OpenedTable opened;
    private readonly Encoding? defaultEncoding;
    private readonly Action<Table> onClosed;
    private readonly RecordReader reader;
    private readonly RecordBuffer record;
    private readonly RecordPosition position = new();
    private readonly byte[] blankRecord;
    private readonly MemoReader? memoReader;
    private readonly Dictionary<Tag, TableTagCursor> tagCursors = [];
    private readonly CodeBaseEngine engine;

    /// <summary>
    /// The managed thread id of whoever is in the middle of an operation, or zero when idle.
    /// </summary>
    /// <remarks>
    /// Diagnosis, not protection. The caller's lock is the protection; this is what tells them it is
    /// missing, by turning a torn read into an exception instead of a record that looks right. It is a
    /// single uncontended interlocked exchange per operation, which is nothing against a read.
    /// </remarks>
    private int owner;
    private int depth;
    private Encoding? textEncoding;
    private CaseMap? caseMap;
    private WideNarrowing? narrowing;
    private TableTagCursor? selected;
    private bool closed;
    private string alias;

    internal Table(
        string path,
        OpenedTable opened,
        Encoding? defaultEncoding,
        ExpressionOptions expressionOptions,
        QueryTagScope queryTagScope,
        CodeBaseEngine engine,
        Action<Table> onClosed)
    {
        Path = path;
        alias = TableAlias.Default(path);
        Owner = new TableFieldOwner(this);
        this.engine = engine;
        ExpressionOptions = expressionOptions;
        QueryTagScope = queryTagScope;
        this.opened = opened;
        this.defaultEncoding = defaultEncoding;
        this.onClosed = onClosed;

        Fields = new FieldCollection(opened.Fields.Fields);
        Tags = new TagCollection(
            opened.Index is null ? [] : [.. opened.Index.Tags.Select(t => new Tag(t))]);
        CodePage = CodePageMap.Resolve(opened.Header.CodePage);

        reader = new RecordReader(opened.Data, opened.Header.HeaderLength, opened.Header.RecordLength);
        record = new RecordBuffer(opened.Header.RecordLength);
        blankRecord = BlankRecord.Build(opened.Fields.Fields, opened.Header.RecordLength);

        if (opened.Memo is not null && opened.MemoHeader is not null)
        {
            memoReader = new MemoReader(opened.Memo, opened.MemoHeader.Value.BlockSize);
        }

        // A table opens on no record at all, with a blank buffer rather than whatever the array
        // happened to hold. Reading a field before positioning then answers blank, not zeros.
        record.Blank(blankRecord);
    }

    /// <summary>
    /// Gets the path the table was opened from.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets or sets the name the table answers to when an expression qualifies a field with it.
    /// </summary>
    /// <value>
    /// By default the name the table was opened by, without its folder or extension, with blanks
    /// turned into underscores and cut at 32 characters, as CodeBase names it. Two handles of one file
    /// therefore start with the same name; renaming one of them is how an expression tells them apart,
    /// in a self-join for instance.
    ///
    /// A new name must be 1 to 32 letters, digits and underscores, since no expression could name
    /// anything else, and no other table open in the same engine may have it already, in any case.
    /// CodeBase checks neither. A table's own name always means that table in an expression compiled
    /// over it, whatever else is open (ADR-92).
    /// </value>
    /// <exception cref="ArgumentException">
    /// The name is not 1 to 32 letters, digits and underscores, or another open table of the same engine has it.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public string Alias
    {
        get => Volatile.Read(ref alias);
        set
        {
            using Hold hold = Enter();
            TableAlias.Check(value);
            engine.Rename(this, value);
        }
    }

    /// <summary>
    /// Gets what identifies this table as the owner of a field another table's expression names.
    /// </summary>
    internal IFieldOwner Owner { get; }

    /// <summary>
    /// Stores a new alias, which the engine has already found free.
    /// </summary>
    /// <param name="value">The alias.</param>
    internal void AssignAlias(string value) => Volatile.Write(ref alias, value);

    /// <summary>
    /// Gets the engine that opened this table, and whose other open tables its expressions may name.
    /// </summary>
    internal CodeBaseEngine Engine => engine;

    /// <summary>
    /// Refuses a table that has been closed, without doing anything else.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    internal void EnsureOpen()
    {
        using Hold hold = Enter();
    }

    /// <summary>
    /// Describes one of this table's tags as a relation needs it: its compiled expression, its key length, and whether a key can be absent.
    /// </summary>
    /// <param name="tag">One of this table's tags.</param>
    /// <returns>The tag's key shape.</returns>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <exception cref="CodeBaseException">The tag is not this table's, or its expression cannot be compiled.</exception>
    internal TagKeyShape DescribeTag(Tag tag)
    {
        using Hold hold = Enter();
        TableTagCursor cursor = CursorFor(tag);

        return new TagKeyShape(cursor.Compiled, tag.KeyLength, cursor.KeyCanBeAbsent);
    }

    /// <summary>
    /// Gets the version byte, exactly as the file stores it.
    /// </summary>
    /// <value>
    /// Reported rather than normalized, so a caller can tell a table using CodeBase extensions from
    /// a plain one even though both are read the same way.
    /// </value>
    public byte Version => opened.Header.Version;

    /// <summary>
    /// Gets the date the table was last written, as the three numbers the file stores.
    /// </summary>
    /// <value>
    /// Not a date, because the year is stored as two digits and the century is not recoverable from
    /// the file. Reporting a guess as a date would be a lie the type system could not undo.
    /// </value>
    public (int Year, int Month, int Day) LastUpdate =>
        (opened.Header.LastUpdateYear, opened.Header.LastUpdateMonth, opened.Header.LastUpdateDay);

    /// <summary>
    /// Gets the number of records the table holds, including those flagged as deleted.
    /// </summary>
    public int RecordCount => opened.Header.RecordCount;

    /// <summary>
    /// Gets the number of bytes in one record, including its leading deletion flag.
    /// </summary>
    public int RecordLength => opened.Header.RecordLength;

    /// <summary>
    /// Gets the number of bytes before the first record.
    /// </summary>
    public int HeaderLength => opened.Header.HeaderLength;

    /// <summary>
    /// Gets the table's index tags, empty when it declares no production index.
    /// </summary>
    public TagCollection Tags { get; }

    /// <summary>
    /// Gets a value indicating whether the table has a production index open.
    /// </summary>
    /// <value>
    /// True when the header declared one and it was opened with the table. A declared index whose file is
    /// missing is an error at open rather than a table that quietly navigates in record order.
    /// </value>
    public bool HasIndex => opened.Index is not null;

    /// <summary>
    /// Gets the tag whose order the cursor follows, or null when it follows record order.
    /// </summary>
    public Tag? SelectedTag => selected?.Tag;

    /// <summary>
    /// Gets the code page the table names for its text.
    /// </summary>
    public CodePage CodePage { get; }

    /// <summary>
    /// Gets the code page mark exactly as stored, whether or not it names a known code page.
    /// </summary>
    /// <value>
    /// This is the value that round-trips. A mark this library does not recognize is still a mark the
    /// file owns, and writing the table back preserves it rather than replacing it with something
    /// derived.
    /// </value>
    public byte CodePageByte => opened.Header.CodePage;

    /// <summary>
    /// Gets the number of the code page the table names, or null where it names none.
    /// </summary>
    /// <value>
    /// The number, such as 1251, rather than the mark stored in the header, which for that code page
    /// is [c]0xC9[/c]. Null covers both an unmarked table and a mark outside the twenty-six Visual
    /// FoxPro documents; [clink=CodeBase.Net.CodePage]CodePage[/clink] tells the two apart.
    /// Reading this needs no encoding provider registered, and answers even for the two marks whose
    /// code page .NET cannot supply.
    /// </value>
    public int? CodePageNumber => CodePageMap.NumberFor(CodePage);

    /// <summary>
    /// Gets the encoding record text should be read with.
    /// </summary>
    /// <value>
    /// Resolved when first asked for rather than when the table is opened, so that reading a
    /// table's shape needs no encoding provider registered. Reading its text does. See ADR-17.
    /// </value>
    /// <exception cref="CodeBaseException">
    /// The encoding is unavailable because no provider for the legacy code pages is registered.
    /// </exception>
    public Encoding TextEncoding => textEncoding ??= CodePageMap.EncodingFor(CodePage, defaultEncoding);

    /// <summary>
    /// Gets how [c]UPPER[/c] and [c]LOWER[/c] change case in this table's expressions.
    /// </summary>
    /// <value>
    /// By the table's own code page when it names one this library knows. An unmarked table maps the
    /// ASCII letters only, as CodeBase does for one, unless the host set
    /// [c]CodeBaseEngine.DefaultEncoding[/c] and so said what its unmarked tables hold (ADR-65). The
    /// map is built on its first use, so a table whose encoding is unavailable still opens and
    /// selects its tags.
    /// </value>
    internal CaseMap CaseMap => caseMap ??= CodePageNumber is null && defaultEncoding is null
        ? CaseMap.Ascii
        : CaseMap.For(() => TextEncoding);

    /// <summary>
    /// Gets how STR narrows a wide field in this table's expressions.
    /// </summary>
    /// <value>
    /// By the code page the table's text is read in, rather than the host's as CodeBase does
    /// (ADR-77). Built on first use, so a table whose encoding is unavailable still opens.
    /// </value>
    internal WideNarrowing Narrowing => narrowing ??= WideNarrowing.For(() => TextEncoding.CodePage);

    /// <summary>
    /// Gets a value indicating whether a memo file accompanies the table.
    /// </summary>
    public bool HasMemo => opened.Memo is not null;

    /// <summary>
    /// Gets the number of bytes in a memo block.
    /// </summary>
    /// <value>
    /// Null when the table has no memo file. Zero is a legal value meaning byte granularity, so it
    /// is not the same answer as no memo at all.
    /// </value>
    public int? MemoBlockSize => opened.MemoHeader?.BlockSize;

    /// <summary>
    /// Gets the table's fields, in file order.
    /// </summary>
    /// <value>
    /// Excludes the hidden field holding the null bitmap, matching the field list the C library
    /// reports. That field is available on its own property.
    /// </value>
    public FieldCollection Fields { get; }

    /// <summary>
    /// Gets the hidden field holding the bitmap of which nullable fields are null.
    /// </summary>
    /// <value>Null when the table has no nullable field, which is the usual case.</value>
    public FieldDefinition? NullFlags => opened.Fields.NullFlags;

    /// <summary>
    /// Gets the field descriptors exactly as the file stores them.
    /// </summary>
    /// <value>
    /// The stored view, for tooling and diagnostics. It differs from the field list in ways that
    /// matter when inspecting a file rather than using it: it includes the null-flags field, keeps
    /// names in their stored case, and reports the stored type letters.
    /// </value>
    public IReadOnlyList<FieldDescriptor> Descriptors => opened.Descriptors;

    /// <summary>
    /// Gets a value indicating whether the table stores its field names in CodeBase's long-name layout.
    /// </summary>
    /// <value>
    /// Every expression compiled over the table takes it, because only then may an expression name a
    /// field longer than ten characters (e4parse.c:2404-2417).
    /// </value>
    internal bool LongFieldNames => opened.Header.Flags.UsesLongFieldNames;

    /// <summary>
    /// Gets the record the cursor is on.
    /// </summary>
    /// <value>
    /// One past the record count when the cursor is past the last record, and -1 when it is on no
    /// record at all, which is where a freshly opened table starts and where a failed positioning
    /// leaves it.
    /// </value>
    public int RecordNumber => position.Number;

    /// <summary>
    /// Gets a value indicating whether the cursor is past the last record.
    /// </summary>
    /// <value>
    /// An empty table is past its last record and at its beginning at the same time, so this and
    /// [c]Bof[/c] can both be true.
    /// </value>
    public bool Eof => position.Eof;

    /// <summary>
    /// Gets a value indicating whether the cursor is at the beginning of the table.
    /// </summary>
    /// <value>
    /// True after a backwards skip ran out of records, which leaves the cursor on record one rather
    /// than before it. So this being true does not mean nothing can be read.
    /// </value>
    public bool Bof => position.Bof;

    /// <summary>
    /// Gets a value indicating whether the current record is flagged as deleted.
    /// </summary>
    /// <value>
    /// True for any first byte other than a space, which is what the C library reports. A blank
    /// record, which is what the cursor sees when it is on no record, is not deleted.
    /// </value>
    public bool Deleted => record.Deleted;

    /// <summary>
    /// Moves the cursor to a record by number.
    /// </summary>
    /// <param name="recordNumber">The record, counting from one.</param>
    /// <returns>
    /// Whether the record was there. Past the end is not an error: the record is blanked, the cursor
    /// is left on nothing, and the answer says so.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The number is zero or negative. The C library accepts zero and reads the bytes before the
    /// first record, which are the tail of the header; that is a bug to refuse rather than a
    /// behaviour to reproduce. See Decision 5.
    /// </exception>
    /// <exception cref="CodeBaseException">The file is shorter than its header says.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public GoResult Go(int recordNumber)
    {
        using Hold hold = Enter();
        selected?.ForgetSearch();
        ArgumentOutOfRangeException.ThrowIfLessThan(recordNumber, 1);

        if (recordNumber > RecordCount)
        {
            record.Blank(blankRecord);
            position.Invalidate();
            return GoResult.NoRecord;
        }

        Fetch(recordNumber);
        return GoResult.Ok;
    }

    /// <summary>
    /// Moves the cursor to the first record.
    ///
    /// With a tag selected this is the first record in that tag's order, which is not record one.
    /// </summary>
    /// <returns>Whether there was one. An empty table has none, and ends up at both of its ends.</returns>
    /// <exception cref="CodeBaseException">The file is shorter than its header says.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public GoResult Top()
    {
        using Hold hold = Enter();
        selected?.ForgetSearch();

        if (selected is not null)
            return Reached(selected.First(RecordCount, out int first), first);

        if (RecordCount < 1)
        {
            MovePastEnd();
            return GoResult.NoRecord;
        }

        Fetch(1);
        return GoResult.Ok;
    }

    /// <summary>
    /// Moves the cursor to the last record.
    ///
    /// With a tag selected this is the last record in that tag's order.
    /// </summary>
    /// <returns>Whether there was one.</returns>
    /// <exception cref="CodeBaseException">The file is shorter than its header says.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public GoResult Bottom()
    {
        using Hold hold = Enter();
        selected?.ForgetSearch();

        if (selected is not null)
            return Reached(selected.Last(RecordCount, out int last), last);

        if (RecordCount < 1)
        {
            MovePastEnd();
            return GoResult.NoRecord;
        }

        Fetch(RecordCount);
        return GoResult.Ok;
    }

    /// <summary>
    /// Moves the cursor forwards or backwards by a number of records.
    ///
    /// With a tag selected the step is a step in that tag's order, taken from wherever the record cursor
    /// is — so a caller may move by record number and carry on stepping in the tag.
    /// </summary>
    /// <param name="count">
    /// How far to move. Negative moves backwards; zero re-reads the current record, which is what
    /// the C library does.
    /// </param>
    /// <returns>Whether the cursor moved, and which end it stopped at if it did not.</returns>
    /// <exception cref="CodeBaseException">
    /// The cursor is on no record, so there is nothing to skip from. The C library reports the same
    /// condition as an error rather than as a silent no-op (d4skip.c:1115-1122). Also raised when
    /// the file is shorter than its header says.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public SkipResult Skip(int count)
    {
        using Hold hold = Enter();

        if (position.Number < 1)
        {
            throw new CodeBaseException(
                ErrorCode.Info,
                "Skipping needs a position to skip from, and the cursor is on no record. Call Go, " +
                "Top or Bottom first.");
        }

        // Cleared before anything else, exactly as d4skip does it, so a skip that lands on a record
        // always leaves the flag clear.
        position.ClearBof();

        if (selected is not null)
            return SkipInTagOrder(selected, count);

        long target = (long)position.Number + count;

        if (target >= 1 && target <= RecordCount)
        {
            Fetch((int)target);
            return SkipResult.Moved;
        }

        if (RecordCount < 1 || target > RecordCount)
        {
            // An empty table ends up at both of its ends whichever way the skip was headed, and only
            // the answer differs. The C raises the beginning flag explicitly here and again below;
            // both are redundant, because the end-of-file position of an empty table is record one
            // and moving there raises the flag already. A negative record count, the one input that
            // would make them differ, is refused when the table is opened.
            MovePastEnd();

            return count < 0 ? SkipResult.Bof : SkipResult.Eof;
        }

        // Ran off the front. The cursor stops on record one, which stays readable, and the
        // end-of-file flag is put back as it was found.
        bool endOfFileBefore = position.Eof;
        Fetch(1);
        position.MovedBeforeStart(endOfFileBefore);
        return SkipResult.Bof;
    }

    /// <summary>
    /// Makes the cursor follow a tag's order instead of record order.
    ///
    /// Selecting a tag does not move the cursor: the next [c]Top[/c], [c]Bottom[/c] or [c]Skip[/c] is what
    /// re-positions, exactly as in the C library. A caller that selects a tag and then reads a field gets
    /// the record it already had.
    /// </summary>
    /// <param name="tag">The tag to follow, or null to go back to record order.</param>
    /// <exception cref="CodeBaseException">
    /// The tag belongs to another table, or its key expression cannot be read or keyed by this library.
    /// That includes an expression reading DATE(), TIME() or RECCOUNT(), whose value is not the same
    /// twice, so a key built from it could never be found again; the message names the function. The C
    /// library opens such a tag; this one refuses it (ADR-73). RECNO() is accepted. So is an expression
    /// reading DTOC or CTOD, whose keys depend on the date picture the index was built with, until
    /// [clink=CodeBase.Net.CodeBaseEngine.ExpressionOptions]CodeBaseEngine.ExpressionOptions[/clink] is
    /// set to say which picture that was (ADR-74). The table's other tags are unaffected (ADR-28).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public void SelectTag(Tag? tag)
    {
        using Hold hold = Enter();
        selected?.ForgetSearch();

        selected = tag is null ? null : CursorFor(tag);
    }

    /// <summary>
    /// Moves to the first record in a tag's order, without changing the selection.
    ///
    /// The same navigation the selected-tag form performs, said at the call site instead. Neither is a
    /// wrapper around the other: both drive one cursor per tag, so a walk started here can be continued
    /// with [c]GoNextIndexed[/c] and the selection is left alone. A move that cannot be made reports no
    /// record and leaves the cursor past the end, which a selected-tag [c]Skip[/c] does not (ADR-29).
    /// </summary>
    /// <param name="tag">The tag whose order to follow for this call.</param>
    /// <returns>Whether the tag reached a record.</returns>
    /// <exception cref="CodeBaseException">The tag is not usable on this table.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public GoResult GoFirstIndexed(Tag tag)
    {
        using Hold hold = Enter();
        return Reached(CursorFor(tag).First(RecordCount, out int record), record);
    }

    /// <summary>
    /// Moves to the last record in a tag's order, without changing the selection.
    /// </summary>
    /// <param name="tag">The tag whose order to follow for this call.</param>
    /// <returns>Whether the tag reached a record.</returns>
    /// <exception cref="CodeBaseException">The tag is not usable on this table.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public GoResult GoLastIndexed(Tag tag)
    {
        using Hold hold = Enter();
        return Reached(CursorFor(tag).Last(RecordCount, out int record), record);
    }

    /// <summary>
    /// Moves to the next record in a tag's order, whatever its key.
    ///
    /// Steps unconditionally, stopping only at the end of the tag. Stepping that stops where a key stops
    /// matching a value is a different operation and belongs with seeking.
    /// </summary>
    /// <param name="tag">The tag whose order to follow for this call.</param>
    /// <returns>Whether there was one.</returns>
    /// <exception cref="CodeBaseException">The tag is not usable on this table.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public GoResult GoNextIndexed(Tag tag) => StepIndexed(tag, 1);

    /// <summary>
    /// Moves to the previous record in a tag's order, whatever its key.
    /// </summary>
    /// <param name="tag">The tag whose order to follow for this call.</param>
    /// <returns>Whether there was one.</returns>
    /// <exception cref="CodeBaseException">The tag is not usable on this table.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public GoResult GoPreviousIndexed(Tag tag) => StepIndexed(tag, -1);

    /// <summary>
    /// Skips in a selected tag's order, following d4skip's tag path step for step.
    /// </summary>
    private SkipResult SkipInTagOrder(TableTagCursor cursor, int count)
    {
        // Past the end of the table, a forward skip stays there and a backward one comes back in through
        // the tag's last record, which then counts as one of the steps (d4skip.c:1208-1225).
        if (position.Eof)
        {
            if (count >= 0)
            {
                MovePastEnd();
                return SkipResult.Eof;
            }

            if (Bottom() != GoResult.Ok)
                return SkipResult.Bof;

            count++;
        }

        // A skip of zero stays where it is without consulting the tag at all (d4skip.c:1240). Unlike the
        // record path it does not even re-read the record, which is the C library's own asymmetry.
        if (count == 0)
            return SkipResult.Moved;

        if (!cursor.Synchronize((uint)position.Number, this.record))
            return AwayFromTheTag(count);

        count = Adjusted(count, cursor);

        bool endOfFileBefore = position.Eof;

        switch (cursor.Step(count, RecordCount, out int record))
        {
            case TagLanding.Moved:
                Fetch(record);
                return SkipResult.Moved;

            case TagLanding.Stopped:
                // Ran off the front of the tag. The record it stopped on stays readable and only the flag
                // says what happened, exactly as a backwards skip in record order does.
                Fetch(record);
                position.MovedBeforeStart(endOfFileBefore);
                return SkipResult.Bof;

            case TagLanding.AtEnd:
                // Ran out of entries going forward, which is the end of the table and nothing more
                // (d4skip.c:1277-1279).
                MovePastEnd();
                return SkipResult.Eof;

            default:
                // The tag got where it was going and every entry there names a record the table does not
                // have. The C library reports that as the end of the file whichever way the skip was
                // headed, and raises the beginning flag as well (d4skip.c:1303-1307).
                MovePastEnd();
                position.MovedBeforeStart(endOfFileBefore: true);
                return SkipResult.Eof;
        }
    }

    /// <summary>
    /// Moves one step in a tag's order, synchronizing the tag with the record cursor first.
    /// </summary>
    private GoResult StepIndexed(Tag tag, int count)
    {
        using Hold hold = Enter();

        TableTagCursor cursor = CursorFor(tag);

        if (position.Number < 1)
        {
            throw new CodeBaseException(
                ErrorCode.Info,
                $"Stepping in tag '{tag.Name}' needs a position to step from, and the cursor is on no " +
                "record. Call GoFirstIndexed, GoLastIndexed or Go first.");
        }

        // Past the end of the table there is nothing to step forward from, and stepping back re-enters
        // through the tag's last record — the same asymmetry the selected-tag path has.
        if (position.Eof)
            return count < 0 ? Reached(cursor.Last(RecordCount, out int last), last) : Reached(false, 0);

        // A caller may have moved by record number since the last indexed move, which would leave the tag
        // pointing somewhere else. Stepping from where the *record* cursor is, rather than from where the
        // tag was left, is what makes the two surfaces interchangeable.
        if (!cursor.Synchronize((uint)position.Number, this.record))
            return Reached(false, 0);

        count = Adjusted(count, cursor);

        // Unlike the selected-tag Skip, these four are positioning calls: a move that could not be made
        // reports no record and leaves the cursor past the end, the way Top and Bottom do on an empty
        // table. The records they visit are the same ones; only the shape of the failure differs.
        return Reached(cursor.Step(count, RecordCount, out int record) == TagLanding.Moved, record);
    }

    /// <summary>
    /// Moves to the record whose key is exactly a value, in the selected tag.
    /// </summary>
    /// <param name="value">The value to look for, as text.</param>
    /// <returns>Ok with the cursor on it, or NoRecord with the cursor on no record.</returns>
    /// <exception cref="CodeBaseException">
    /// No tag is selected, or the selected tag's keys are not character. Text is never converted: a
    /// numeric, integer, date, currency or datetime tag is sought through the overload of that type,
    /// and the cursor does not move when the seek is refused.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <value>
    /// A whole-key match: the value is padded to the tag's key width, so seeking SMITH finds SMITH
    /// and not SMITHSON. Use [clink=CodeBase.Net.Table.SeekPrefix]SeekPrefix[/clink] for that.
    ///
    /// A tag whose whole expression is [c]ASCEND[/c] or [c]DESCEND[/c] of a string is sought by the
    /// string itself: the value goes through the same conversion the keys did, so seeking SMITH in a
    /// [c]DESCEND(NAME)[/c] tag finds SMITH. The same holds for every overload that takes text.
    ///
    /// A tag over a W or O field holds UTF-16 keys and is sought by the text as UTF-16; a whole-key
    /// seek pads it with U+2000, as CodeBase pads an assignment, so a record is found by the text
    /// that was assigned to it (ADR-76).
    ///
    /// The value is sought as given, so a tag over [c]UPPER(NAME)[/c] is sought in capitals. Such a
    /// tag built by another engine over non-ASCII letters, under a case mapping other than the
    /// table's code page, holds keys this library does not compute; reindex it (ADR-65).
    ///
    /// A miss leaves the cursor on no record rather than on a neighbour, which is what
    /// [clink=CodeBase.Net.Table.Go]Go[/clink] already does past the end of the table. A caller that
    /// wants the neighbour asks for it by name, with
    /// [clink=CodeBase.Net.Table.SeekAtOrAfter]SeekAtOrAfter[/clink].
    /// </value>
    public GoResult Seek(string value) => Exact(Search(value, prefix: false));

    /// <summary>
    /// Moves to the first record whose key begins with a value, in the selected tag.
    /// </summary>
    /// <param name="value">The prefix to look for.</param>
    /// <returns>Ok with the cursor on the first match, or NoRecord when there is none.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not text.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <value>
    /// Seeking the prefix SMITH finds SMITH, SMITHSON and SMITHERS alike, and
    /// [clink=CodeBase.Net.Table.SeekNext]SeekNext[/clink] walks the rest of them.
    ///
    /// This is a separate method rather than a shorter argument to
    /// [clink=CodeBase.Net.Table.Seek]Seek[/clink] on purpose. The reference decides between the two
    /// meanings by whether the caller's value carried trailing blanks, which makes one call mean
    /// opposite things depending on invisible whitespace.
    /// </value>
    public GoResult SeekPrefix(string value) => Exact(Search(value, prefix: true));

    /// <summary>
    /// Moves to the first record at or after a value, in the selected tag.
    /// </summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>Found, After with the cursor on the next record up, or Eof when there is none.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not text.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <value>The start of a forward scan, and one end of a range.</value>
    public SeekResult SeekAtOrAfter(string value) => Position(Search(value, prefix: false), forwards: true);

    /// <summary>
    /// Moves to the last record at or before a value, in the selected tag.
    /// </summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>Found, Before with the cursor on the last record short of it, or Bof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not text.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <value>A range's other end, walked back to with Skip.</value>
    public SeekResult SeekAtOrBefore(string value) => Position(Search(value, prefix: false), forwards: false);

    /// <summary>Moves to the record whose key is exactly a number.</summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>Ok, or NoRecord with the cursor on no record.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not numbers.</exception>
    public GoResult Seek(double value) => Exact(Seeking().SearchForDouble(value));

    /// <summary>Moves to the record whose key is exactly an integer.</summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>Ok, or NoRecord with the cursor on no record.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not integers.</exception>
    public GoResult Seek(int value) => Exact(Seeking().SearchForInt32(value));

    /// <summary>Moves to the record whose key is exactly a date.</summary>
    /// <param name="value">The date to look for.</param>
    /// <returns>Ok, or NoRecord with the cursor on no record.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not dates.</exception>
    public GoResult Seek(DateOnly value) => Exact(Seeking().SearchForDate(value));

    /// <summary>Moves to the first record at or after a number.</summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>Found, After, or Eof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not numbers.</exception>
    public SeekResult SeekAtOrAfter(double value) =>
        Position(Seeking().SearchForDouble(value), forwards: true);

    /// <summary>Moves to the last record at or before a number.</summary>
    /// <param name="value">The value to look for.</param>
    /// <returns>Found, Before, or Bof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not numbers.</exception>
    public SeekResult SeekAtOrBefore(double value) =>
        Position(Seeking().SearchForDouble(value), forwards: false);

    /// <summary>Moves to the first record at or after a date.</summary>
    /// <param name="value">The date to look for.</param>
    /// <returns>Found, After, or Eof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not dates.</exception>
    public SeekResult SeekAtOrAfter(DateOnly value) =>
        Position(Seeking().SearchForDate(value), forwards: true);

    /// <summary>Moves to the last record at or before a date.</summary>
    /// <param name="value">The date to look for.</param>
    /// <returns>Found, Before, or Bof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, or its keys are not dates.</exception>
    public SeekResult SeekAtOrBefore(DateOnly value) =>
        Position(Seeking().SearchForDate(value), forwards: false);

    /// <summary>Moves to the record whose key is exactly a currency.</summary>
    /// <param name="value">The value to look for, in at most four decimals.</param>
    /// <returns>Ok, or NoRecord with the cursor on no record.</returns>
    /// <exception cref="CodeBaseException">
    /// No tag is selected, its keys are not currencies, or the value has a fifth decimal, which no
    /// currency can hold (ADR-80). A refusal leaves the cursor and a running search where they were.
    /// </exception>
    public GoResult Seek(decimal value) => Exact(Seeking().SearchForCurrency(value));

    /// <summary>Moves to the first record at or after a currency.</summary>
    /// <param name="value">The value to look for, in at most four decimals.</param>
    /// <returns>Found, After, or Eof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, its keys are not currencies, or the value has a fifth decimal.</exception>
    public SeekResult SeekAtOrAfter(decimal value) =>
        Position(Seeking().SearchForCurrency(value), forwards: true);

    /// <summary>Moves to the last record at or before a currency.</summary>
    /// <param name="value">The value to look for, in at most four decimals.</param>
    /// <returns>Found, Before, or Bof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, its keys are not currencies, or the value has a fifth decimal.</exception>
    public SeekResult SeekAtOrBefore(decimal value) =>
        Position(Seeking().SearchForCurrency(value), forwards: false);

    /// <summary>Moves to the record whose key is exactly a moment.</summary>
    /// <param name="value">The moment to look for, as wall-clock time: its kind is not looked at.</param>
    /// <returns>Ok, or NoRecord with the cursor on no record.</returns>
    /// <exception cref="CodeBaseException">
    /// No tag is selected, its keys are not datetimes, or a CodeBase type 7 tag is sought finer than a
    /// millisecond. A refusal leaves the cursor and a running search where they were.
    /// </exception>
    /// <value>
    /// A tag over a T field holds whole seconds, so the moment is rounded half up to one, as the
    /// field's key and its value are (ADR-79); its key is Visual FoxPro's, so a seek finds what Visual
    /// FoxPro finds on every day (ADR-78). A tag over a type 7 field is sought to the millisecond.
    /// </value>
    public GoResult Seek(DateTime value) => Exact(Seeking().SearchForDateTime(value));

    /// <summary>Moves to the first record at or after a moment.</summary>
    /// <param name="value">The moment to look for, as wall-clock time.</param>
    /// <returns>Found, After, or Eof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, its keys are not datetimes, or a type 7 tag is sought finer than a millisecond.</exception>
    public SeekResult SeekAtOrAfter(DateTime value) =>
        Position(Seeking().SearchForDateTime(value), forwards: true);

    /// <summary>Moves to the last record at or before a moment.</summary>
    /// <param name="value">The moment to look for, as wall-clock time.</param>
    /// <returns>Found, Before, or Bof.</returns>
    /// <exception cref="CodeBaseException">No tag is selected, its keys are not datetimes, or a type 7 tag is sought finer than a millisecond.</exception>
    public SeekResult SeekAtOrBefore(DateTime value) =>
        Position(Seeking().SearchForDateTime(value), forwards: false);

    /// <summary>
    /// Moves to the next record still matching the search that is running.
    /// </summary>
    /// <returns>Ok with the cursor on it, or NoRecord when the matches have run out.</returns>
    /// <exception cref="CodeBaseException">No search is running, or no tag is selected.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <value>
    /// Continues whichever seek last ran, so a run of equal keys or a prefix's matches are walked
    /// without repeating the value. Any move that is not a seek ends the search, so this cannot
    /// quietly continue one the caller has stepped away from.
    /// </value>
    public GoResult SeekNext() => Continue(forwards: true);

    /// <summary>
    /// Moves to the previous record still matching the search that is running.
    /// </summary>
    /// <returns>Ok with the cursor on it, or NoRecord when the matches have run out.</returns>
    /// <exception cref="CodeBaseException">No search is running, or no tag is selected.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public GoResult SeekPrevious() => Continue(forwards: false);

    private TableTagCursor Seeking()
    {
        using Hold hold = Enter();

        return selected ?? throw new CodeBaseException(
            ErrorCode.Info,
            "Seeking needs a tag to seek in, and none is selected. Call SelectTag first.");
    }

    private KeySearch Search(string value, bool prefix)
    {
        TableTagCursor cursor = Seeking();

        // A wide tag holds UTF-16 whatever the table's code page is (ADR-76).
        byte[] bytes = cursor.KeyKind is KeyKind.WideCharacter or KeyKind.CollatedWideCharacter
            ? Encoding.Unicode.GetBytes(value)
            : TextEncoding.GetBytes(value);

        return cursor.SearchFor(bytes, prefix);
    }

    private GoResult Exact(KeySearch search)
    {
        TableTagCursor cursor = Seeking();

        return cursor.SeekAtOrAfter(search, RecordCount, out int found) == SeekOutcome.Found
            ? Reached(true, found)
            : NoRecordFound();
    }

    private SeekResult Position(KeySearch search, bool forwards)
    {
        TableTagCursor cursor = Seeking();

        SeekOutcome outcome = forwards
            ? cursor.SeekAtOrAfter(search, RecordCount, out int found)
            : cursor.SeekAtOrBefore(search, RecordCount, out found);

        if (outcome is SeekOutcome.Eof or SeekOutcome.Bof or SeekOutcome.NoEntry)
        {
            MovePastEnd();
            return forwards ? SeekResult.Eof : SeekResult.Bof;
        }

        Fetch(found);

        return outcome == SeekOutcome.Found
            ? SeekResult.Found
            : forwards ? SeekResult.After : SeekResult.Before;
    }

    private GoResult Continue(bool forwards)
    {
        TableTagCursor cursor = Seeking();

        if (!cursor.HasSearch)
        {
            throw new CodeBaseException(
                ErrorCode.Info,
                "There is no search to continue. Call Seek, SeekPrefix or one of the positioning " +
                "seeks first.");
        }

        SeekOutcome outcome = forwards
            ? cursor.SeekNext(RecordCount, out int found)
            : cursor.SeekPrevious(RecordCount, out found);

        return outcome == SeekOutcome.Found ? Reached(true, found) : NoRecordFound();
    }

    private GoResult NoRecordFound()
    {
        record.Blank(blankRecord);
        position.Invalidate();

        return GoResult.NoRecord;
    }

    /// <summary>
    /// Takes one off a step that landing near an absent record has already covered.
    /// </summary>
    /// <param name="count">The steps the caller asked for.</param>
    /// <param name="cursor">The tag cursor, just synchronized.</param>
    /// <returns>The steps still to take.</returns>
    /// <remarks>
    /// When the tag does not list the record, the cursor is left on the nearest key **in byte
    /// order** — [c]tfile4go[/c] clears the descending flag before seeking (I4TAG.C:1285-1290), so
    /// the landing does not depend on the tag's direction. That entry is the one the caller would
    /// have reached by stepping forwards on an ascending tag and backwards on a descending one, so
    /// exactly that step has already been taken and the count owes one fewer.
    ///
    /// **A divergence from the reference, deliberately.** The C adjusts the same two cases but
    /// subtracts in both (d4skip.c:1262-1272), which on a descending tag makes a negative count
    /// larger. Read together with [c]tfile4dskip[/c], which negates the count for a descending tag
    /// (I4TAG.C:65-88), that steps further away from the entry it just landed on rather than
    /// stopping there. This port moves toward zero in both cases, which is what the ascending half
    /// of the C does and what the tag's own order demands.
    ///
    /// Settling it needs a reference run: a descending filtered tag in the corpus with the skips the
    /// C library itself takes recorded beside it. Until then the ascending half matches the
    /// reference exactly and the descending half matches the order the tag stores.
    /// </remarks>
    private static int Adjusted(int count, TableTagCursor cursor)
    {
        if (!cursor.AtNearest)
            return count;

        if (cursor.Tag.Descending)
            return count < 0 ? count + 1 : count;

        return count > 0 ? count - 1 : count;
    }

    /// <summary>
    /// Answers a skip taken from a record whose key sorts past everything the tag holds.
    /// </summary>
    /// <param name="count">The steps the caller asked for.</param>
    /// <returns>Which end the cursor ended at.</returns>
    /// <remarks>
    /// The record is not in the tag and there is no nearer key to carry on from, so the step runs
    /// out of tag the way it would have from the record's own entry.
    /// </remarks>
    private SkipResult AwayFromTheTag(int count)
    {
        MovePastEnd();

        return count < 0 ? SkipResult.Bof : SkipResult.Eof;
    }

    /// <summary>
    /// Projects the table's tags into what the query optimizer needs to know about them.
    /// </summary>
    /// <returns>One entry per tag, in the table's own tag order.</returns>
    /// <value>
    /// Taken once when a filter is planned, so that deciding which tag can answer a term needs no
    /// open index and no record -- which is what lets the whole planning half be tested without a
    /// file. The order is the table's own, because tags are considered in it and the first match
    /// wins.
    ///
    /// A tag whose expression this library cannot type is left out rather than allowed to fail the
    /// query: it is a tag the optimizer could not have used anyway, and refusing the whole filter
    /// because some unrelated tag is unreadable would turn a missing optimization into an error.
    /// </value>
    internal IReadOnlyList<QueryTag> QueryTags()
    {
        using Hold hold = Enter();
        List<QueryTag> projected = [];

        for (int ordinal = 0; ordinal < Tags.Count; ordinal++)
        {
            Tag tag = Tags[ordinal];
            TableTagCursor cursor;

            try
            {
                cursor = CursorFor(tag);
            }
            catch (CodeBaseException)
            {
                continue;
            }

            projected.Add(new QueryTag(
                ordinal,
                tag.Name,
                tag.KeyLength,
                cursor.KeyKind,
                tag.Inner.Header.Collation,
                tag.Filtered,
                tag.Unique,
                cursor.Compiled));
        }

        return projected;
    }

    /// <summary>
    /// Builds a query over the table.
    /// </summary>
    /// <param name="filter">A logical expression naming the records wanted.</param>
    /// <returns>The query, which is answered when it is first moved.</returns>
    /// <value>
    /// The filter is stored rather than parsed here, which is what the reference does: it is compiled
    /// and decomposed when the query is first moved, so building one costs nothing and a filter that
    /// will not compile is reported where a caller is looking.
    ///
    /// Records come out in the table's selected tag's order, or in record-number order when no tag is
    /// selected, and which one a caller wants is said by selecting a tag before moving the query.
    ///
    /// The records are always those a full scan of the same filter returns, in the same order. Two
    /// defects of the C library's optimizer are not reproduced: it inverts a range whose constant is
    /// written first when that comparison sits inside a larger expression, and it checks again some
    /// terms its tags already answered (ADR-53).
    ///
    /// A term no tag may answer is checked on each candidate record instead, which gives the same
    /// records more slowly. That is a term over a collated tag, whose keys are not in the byte order
    /// the filter compares in -- the C library uses such a tag and returns the wrong records (ADR-59);
    /// a filtered or a unique tag; a negation; an [c].OR.[/c] one of whose sides no tag answers; and,
    /// unless [clink=CodeBase.Net.CodeBaseEngine.QueryTagScope]QueryTagScope[/clink] is widened, an
    /// integer, currency or datetime tag. Widened, a constant such a tag cannot hold exactly, such as
    /// 2.5 against an integer tag, is checked per record too.
    ///
    /// The filter is written in the expression language CodeBase reads, together with the functions
    /// Visual FoxPro adds to it -- [c]ABS[/c], [c]MOD[/c], [c]LOWER[/c], [c]PROPER[/c] and the rest --
    /// because an index Visual FoxPro wrote can carry them (ADR-43). Where the two engines share an
    /// operator and answer differently, CodeBase's answer is kept: [c]=[/c] between strings compares as
    /// many characters as the shorter operand holds, so both [c]NAME = "SM"[/c] and [c]"SM" = NAME[/c]
    /// hold for SMITH, where Visual FoxPro under SET EXACT OFF compares to the end of the right operand
    /// and finds the second false; and a division by zero is zero (ADR-45, ADR-50).
    ///
    /// Each record is checked as though the filter had been compiled for it alone. The C library lets
    /// a null carry from one record to the next through a computed term, so that, for one, it answers
    /// [c].NOT.(QTY = 0)[/c] false on every record after the first whose QTY is null; this library
    /// does not (ADR-61).
    ///
    /// [c]UPPER[/c] and [c]LOWER[/c] change case by the table's own code page, and an unmarked
    /// table's by the ASCII letters alone unless [c]CodeBaseEngine.DefaultEncoding[/c] is set. A tag
    /// another engine built with either over non-ASCII letters, under another mapping, holds keys
    /// this library does not compute, and a query answered through it can be wrong; reindex such a
    /// tag. See ADR-65.
    ///
    /// The filter's string literals are encoded as the table's text is read, as a sought value is,
    /// so a filter can name any text the table's code page holds; a character it cannot hold
    /// refuses the filter rather than matching nothing (ADR-66).
    /// </value>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public Query Query(string filter)
    {
        using Hold hold = Enter();
        return new Query(this, filter, QueryTagScope);
    }

    /// <summary>
    /// Compiles a filter for a query over this table alone.
    /// </summary>
    /// <param name="filter">The expression.</param>
    /// <returns>The compiled filter.</returns>
    /// <exception cref="CodeBaseException">
    /// The expression cannot be compiled against this table, or names a field of another table
    /// ([c]ErrorCode.Relate[/c]).
    /// </exception>
    /// <value>
    /// Compiled as any expression over this table is, so a field may be qualified by the table's own
    /// name. A field of another open table resolves too, and is then refused: a query over one table
    /// has no relation to position the other, as the reference refuses a query naming a table outside
    /// its relation (-710, r4relate.c:4024-4052, ADR-89).
    /// </value>
    internal CompiledExpression CompileFilter(string filter)
    {
        CompiledExpression compiled = CompileExpression(filter);

        foreach (ExpressionNode node in compiled.Nodes)
        {
            if (node.Field?.Foreign is IFieldOwner other)
            {
                throw new CodeBaseException(
                    ErrorCode.Relate,
                    $"The filter '{filter}' names a field of '{other.Alias}', a table outside this query, which reads only its own table.");
            }
        }

        return compiled;
    }

    /// <summary>
    /// Compiles an expression over this table, in which a field may also be named through another open table's alias.
    /// </summary>
    /// <param name="text">The expression.</param>
    /// <returns>The compiled expression; a field of another table carries that table as its owner.</returns>
    /// <exception cref="CodeBaseException">
    /// The expression cannot be compiled, or names an alias two other open tables share.
    /// </exception>
    /// <value>
    /// What the reference parses a filter, a relation's parent expression and a relation's query with:
    /// no tag context, every open table reachable by its alias (r4relate.c:1334, e4parse.c:2357-2380).
    /// Nothing here evaluates another table's field; a caller that may not have one refuses it.
    ///
    /// Its string literals are the caller's text, so they are encoded as the table's text is read, the
    /// encoding a sought value uses too. Plain ASCII is the same in every code page a table can be
    /// marked with, so it does not ask for the encoding, and still works on a table whose encoding is
    /// unavailable.
    /// </value>
    internal CompiledExpression CompileExpression(string text)
    {
        using Hold hold = Enter();
        Encoding literals = text.Any(c => c > (char)0x7F) ? TextEncoding : Encoding.Latin1;
        OpenTablesFieldMetadata names = NamesAmongOpenTables(inTag: false);

        return TypeResolver.Resolve(
            ExpressionParser.Parse(text, names, names.Aliases, encoding: literals),
            options: ExpressionOptions);
    }

    /// <summary>
    /// Refuses a tag expression that names another open table, as the reference refuses one with -510.
    /// </summary>
    /// <param name="expression">The tag's expression.</param>
    /// <exception cref="CodeBaseException">
    /// The expression names another open table ([c]ErrorCode.TagExpression[/c]), or cannot be parsed.
    /// </exception>
    /// <value>
    /// The reference parses a tag's expression with every open table in reach and refuses one that
    /// names another (e4parse.c:2383-2387). The paths that compile a tag here see this table alone,
    /// and would refuse such a name as an unknown field instead; so a tag is checked once against the
    /// open tables before its first use. No file the reference writes can hold such a tag, because it
    /// refuses to write one, so this decides only which refusal a foreign file meets.
    /// </value>
    internal void CheckTagExpression(string expression)
    {
        OpenTablesFieldMetadata names = NamesAmongOpenTables(inTag: true);
        ExpressionParser.Parse(expression.Trim(), names, names.Aliases);
    }

    /// <summary>
    /// Builds what this table's expressions resolve their names against: its own fields, and every other table its engine has open.
    /// </summary>
    private OpenTablesFieldMetadata NamesAmongOpenTables(bool inTag) =>
        new(
            [.. Fields],
            Alias,
            System.IO.Path.GetFileNameWithoutExtension(Path),
            LongFieldNames,
            [.. engine.OpenTables
                .Where(t => !ReferenceEquals(t, this))
                .Select(t => new OpenTableFields(t.Owner, t.Alias, [.. t.Fields], t.LongFieldNames))],
            inTag);

    /// <summary>
    /// Gathers what evaluating an expression over the current record needs.
    /// </summary>
    /// <returns>The context.</returns>
    internal EvaluationContext EvaluationContext() => new()
    {
        Record = record,
        NullFlags = NullFlags,
        RecordNumber = position.Number,
        Deleted = record.Deleted,
        RecordCount = opened.Header.RecordCount,
        Options = ExpressionOptions,
        Memo = opened.Memo is null ? null : field => GetMemoBytes(field),
        CaseMap = CaseMap,
        Narrowing = Narrowing,
    };

    /// <summary>
    /// Seeks one of this table's tags for a relation, selecting that tag, and moves to what it finds.
    /// </summary>
    /// <param name="tag">The relation's tag on this table.</param>
    /// <param name="search">The key built from the parent's value.</param>
    /// <param name="approximate">Whether landing after the key, or past the last, counts as found.</param>
    /// <returns>True where the table moved; false on a miss, which leaves the record where it was.</returns>
    /// <value>
    /// [c]relate4lookupTag[/c] with [c]relate4tagSeek[/c] (r4relate.c:2680-2858). The tag is
    /// selected whatever happens (r4relate.c:2942, ADR-91), and no search is left running for
    /// [c]SeekNext[/c] to continue. Approximate past the last key is the end of the table and not a
    /// miss. An exact miss does not move the record.
    /// </value>
    internal bool SeekForRelation(Tag tag, KeySearch search, bool approximate)
    {
        using Hold hold = Enter();
        selected?.ForgetSearch();
        TableTagCursor cursor = CursorFor(tag);
        selected = cursor;

        SeekOutcome outcome = cursor.SeekAtOrAfter(search, RecordCount, out int found);
        cursor.ForgetSearch();

        if (outcome == SeekOutcome.Found || (approximate && outcome == SeekOutcome.After))
        {
            Fetch(found);
            return true;
        }

        if (approximate)
        {
            MovePastEnd();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Goes to a record number for a relation without a tag, selecting no tag.
    /// </summary>
    /// <param name="recordNumber">The record number the parent's value names.</param>
    /// <returns>True where there is such a record; false otherwise, which leaves a blank record and no position.</returns>
    /// <value>
    /// [c]d4go[/c] with its error off, as [c]relate4lookupRecno[/c] calls it (r4relate.c:2412-2460): a
    /// number outside the table blanks the record and leaves no position. A negative number is such a
    /// number, where the reference raises (ADR-94).
    /// </value>
    internal bool GoForRelation(long recordNumber)
    {
        using Hold hold = Enter();
        selected?.ForgetSearch();
        selected = null;

        if (recordNumber >= 1 && recordNumber <= RecordCount)
        {
            Fetch((int)recordNumber);
            return true;
        }

        record.Blank(blankRecord);
        position.Invalidate();
        return false;
    }

    /// <summary>
    /// Puts the table past its last record with a blank record, as a relation leaves a child it found nothing for.
    /// </summary>
    internal void MovePastEndForRelation()
    {
        using Hold hold = Enter();
        MovePastEnd();
    }

    /// <summary>
    /// Gets the converter that turns values into keys of one of this table's tags.
    /// </summary>
    /// <param name="tag">One of this table's tags.</param>
    /// <returns>The tag's converter.</returns>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <exception cref="CodeBaseException">The tag is not this table's, or its expression cannot be compiled.</exception>
    internal SeekConverter ConverterFor(Tag tag)
    {
        using Hold hold = Enter();
        return CursorFor(tag).Converter;
    }

    /// <summary>
    /// Gathers what reading one of this table's fields needs, for an expression compiled over another table.
    /// </summary>
    /// <returns>The context.</returns>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    internal EvaluationContext ClaimedEvaluationContext()
    {
        using Hold hold = Enter();
        return EvaluationContext();
    }

    /// <summary>
    /// Opens a probe over one of the table's tags, for the optimizer to seek with.
    /// </summary>
    /// <param name="tag">The tag, as the planner projected it.</param>
    /// <returns>The probe, which walks the tag's keys in the order they are stored.</returns>
    /// <value>
    /// The probe opens a cursor of its own rather than sharing the one a caller's seeks run on, so a
    /// query cannot move a cursor somebody else is part-way through using.
    /// </value>
    internal ITagProbe OpenProbe(in QueryTag tag)
    {
        using Hold hold = Enter();
        Tag mine = Tags[tag.Ordinal];

        return new TagProbe(
            mine.Inner,
            SeekConverter.For(
                mine.Inner.Header,
                [.. Fields],
                CodePageNumber ?? CodePageMap.UnmarkedCodePage,
                ExpressionOptions,
                System.IO.Path.GetFileNameWithoutExtension(Path),
                LongFieldNames));
    }

    private TableTagCursor CursorFor(Tag tag)
    {
        if (!ReferenceEquals(Tags.TryGet(tag.Name, out Tag? mine) ? mine : null, tag))
        {
            throw new CodeBaseException(
                ErrorCode.Info,
                $"Tag '{tag.Name}' does not belong to the table at '{Path}'.");
        }

        if (!tagCursors.TryGetValue(tag, out TableTagCursor? cursor))
        {
            CheckTagExpression(tag.Expression);

            // Constructing it is what asks for the pad byte, so a tag whose expression cannot be typed
            // fails here — at the first attempt to use it, and not when the table was opened.
            cursor = new TableTagCursor(
                tag,
                [.. Fields],
                CodePageNumber ?? CodePageMap.UnmarkedCodePage,
                new EvaluationContext
                {
                    NullFlags = NullFlags,
                    RecordCount = opened.Header.RecordCount,
                    Options = ExpressionOptions,
                    Memo = memoReader is null ? null : field => GetMemoBytes(field),
                    CaseMap = CaseMap,
                    Narrowing = Narrowing,
                },
                System.IO.Path.GetFileNameWithoutExtension(Path),
                LongFieldNames);
            tagCursors[tag] = cursor;
        }

        // The tag keeps what typing it produced. Reading the kind, the length and the pad byte off a
        // compiled expression and then discarding it would leave the query optimizer with nothing to
        // compare a subexpression against.
        tag.Remember(cursor.Compiled);

        return cursor;
    }

    /// <summary>
    /// Reads the record an indexed move reached, or reports that it reached none.
    /// </summary>
    private GoResult Reached(bool moved, int record)
    {
        if (!moved)
        {
            // Running out of entries puts the cursor at both ends, which is the shape d4skip's tag path
            // produces (d4skip.c:1281-1285) and the shape an empty table already has.
            MovePastEnd();
            position.MovedBeforeStart(endOfFileBefore: true);
            return GoResult.NoRecord;
        }

        Fetch(record);
        return GoResult.Ok;
    }

    /// <summary>
    /// Gets the bytes of a field in the current record, exactly as stored.
    /// </summary>
    /// <param name="field">The field to read.</param>
    /// <returns>A copy of that field's bytes.</returns>
    /// <exception cref="CodeBaseException">The field does not lie inside the record.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public byte[] GetRawBytes(FieldDefinition field)
    {
        using Hold hold = Enter();
        return FieldValueDecoder.Bytes(record, field).ToArray();
    }

    /// <summary>
    /// Gets a field of the current record as text.
    /// </summary>
    /// <param name="field">The field to read.</param>
    /// <returns>
    /// The field decoded through the table's code page, its trailing blanks kept. A character field
    /// is a fixed width and the padding is part of what the file holds, so a caller who wants it
    /// gone trims it. See ADR-21.
    ///
    /// A W or O field, CodeBase's UTF-16 strings, is decoded as UTF-16 whatever the code page, an O
    /// field less its two-byte count. Its unassigned tail is U+2000, which is what CodeBase fills
    /// it with, not a space; trim it with [c]TrimEnd((char)0x2000)[/c]. See ADR-76.
    ///
    /// Trim with [c]TrimEnd(' ')[/c] and not with [c]TrimEnd()[/c]. The padding is spaces, but the
    /// no-argument form removes every kind of trailing whitespace, and a tab or a newline at the end
    /// of a character field is data. See ADR-22.
    /// </returns>
    /// <exception cref="CodeBaseException">
    /// The encoding is unavailable because no provider for the legacy code pages is registered, or
    /// the field does not lie inside the record.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public string GetString(FieldDefinition field)
    {
        using Hold hold = Enter();

        // A wide string is UTF-16 whatever the table's code page says (ADR-76).
        if (FieldValueDecoder.IsWide(field))
            return FieldValueDecoder.WideText(record, field);

        FieldValueDecoder.RefuseIfBinary(field);

        // Decoding recovers as much as the code page allows and never throws: a character the field
        // boundary cut in half yields its complete characters and a replacement, and a byte the code
        // page leaves undefined yields whatever it maps to. GetRawBytes is how a caller tells data
        // from damage. See ADR-21.
        return TextEncoding.GetString(FieldValueDecoder.Bytes(record, field));
    }

    /// <summary>
    /// Gets a field of the current record as a truth value.
    /// </summary>
    /// <param name="field">The field to read.</param>
    /// <returns>True for the four letters the reference accepts as true, false for anything else.</returns>
    /// <exception cref="CodeBaseException">The field is not a logical one.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public bool GetBoolean(FieldDefinition field)
    {
        using Hold hold = Enter();
        return FieldValueDecoder.Boolean(record, field);
    }

    /// <summary>
    /// Gets a field of the current record as a whole number.
    /// </summary>
    /// <param name="field">The field to read.</param>
    /// <returns>The value, converted as the reference converts it for this type.</returns>
    /// <exception cref="CodeBaseException">The field's type refuses to be read as a number.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public int GetInt32(FieldDefinition field)
    {
        using Hold hold = Enter();
        return FieldValueDecoder.Int32(record, field);
    }

    /// <summary>
    /// Gets a field of the current record as a number.
    /// </summary>
    /// <param name="field">The field to read.</param>
    /// <returns>
    /// The value. A date answers with its Julian day number and a currency with its four-decimal
    /// value, both because the reference implementation converts them that way.
    /// </returns>
    /// <exception cref="CodeBaseException">The field's type refuses to be read as a number.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public double GetDouble(FieldDefinition field)
    {
        using Hold hold = Enter();
        return FieldValueDecoder.Double(record, field);
    }

    /// <summary>
    /// Gets a currency field of the current record without the rounding a double would introduce.
    /// </summary>
    /// <param name="field">The field to read.</param>
    /// <returns>The exact value.</returns>
    /// <exception cref="CodeBaseException">The field is not a currency one.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public decimal GetDecimal(FieldDefinition field)
    {
        using Hold hold = Enter();
        return FieldValueDecoder.Decimal(record, field);
    }

    /// <summary>
    /// Gets a date field of the current record.
    /// </summary>
    /// <param name="field">The field to read.</param>
    /// <returns>The date, or null where the field is blank or holds no date.</returns>
    /// <exception cref="CodeBaseException">The field is not a date one.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public DateOnly? GetDate(FieldDefinition field)
    {
        using Hold hold = Enter();
        return FieldValueDecoder.Date(record, field);
    }

    /// <summary>
    /// Gets a datetime field of the current record.
    /// </summary>
    /// <param name="field">The field to read.</param>
    /// <returns>
    /// The moment, or null where the field is blank. A [c]T[/c] field is read to the nearest second,
    /// as Visual FoxPro shows it: it stores [c]DTOT(d) + n[/c] one millisecond short about half the
    /// time (ADR-79). A CodeBase type 7 field keeps its milliseconds.
    /// </returns>
    /// <exception cref="CodeBaseException">The field is not a datetime one.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public DateTime? GetDateTime(FieldDefinition field)
    {
        using Hold hold = Enter();
        return FieldValueDecoder.DateTime(record, field);
    }

    /// <summary>
    /// Gets the memo block a field of the current record refers to.
    /// </summary>
    /// <param name="field">The memo field to read.</param>
    /// <returns>
    /// The block number, or zero where the record has no memo in this field. For diagnostics: the
    /// value accessors below take the field, not a block.
    /// </returns>
    /// <exception cref="CodeBaseException">The field does not hold a memo reference.</exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public int GetMemoBlock(FieldDefinition field)
    {
        using Hold hold = Enter();
        return FieldValueDecoder.MemoBlock(record, field);
    }

    /// <summary>
    /// Gets the number of bytes in the memo a field of the current record refers to.
    /// </summary>
    /// <param name="field">The memo field to read.</param>
    /// <returns>
    /// The payload length, or zero where the record has no memo in this field. For a compressed entry
    /// it is the length decompressed, not the length stored.
    /// </returns>
    /// <exception cref="CodeBaseException">
    /// The field does not hold a memo reference, or the entry it names is unreadable.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public int GetMemoLength(FieldDefinition field) => ReadMemo(field).Payload.Length;

    /// <summary>
    /// Gets the contents of the memo a field of the current record refers to.
    /// </summary>
    /// <param name="field">The memo field to read.</param>
    /// <returns>
    /// The payload, verbatim, or an empty array where the record has no memo in this field. An
    /// absent memo and an empty one are the same thing here because the format cannot tell them
    /// apart. A compressed entry is returned decompressed.
    /// </returns>
    /// <exception cref="CodeBaseException">
    /// The field does not hold a memo reference, or the entry it names is unreadable.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public byte[] GetMemoBytes(FieldDefinition field) => ReadMemo(field).Payload;

    /// <summary>
    /// Gets what the memo a field of the current record refers to declares itself to hold.
    /// </summary>
    /// <param name="field">The memo field to read.</param>
    /// <returns>
    /// The declared type. A record with no memo answers text, which is what an empty memo would also
    /// answer. A compressed entry answers compressed, although every other accessor gives its
    /// payload decompressed.
    /// </returns>
    /// <exception cref="CodeBaseException">
    /// The field does not hold a memo reference, or the entry it names is unreadable.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public MemoType GetMemoType(FieldDefinition field) => ReadMemo(field).Type;

    /// <summary>
    /// Gets the memo a field of the current record refers to, as text.
    /// </summary>
    /// <param name="field">The memo field to read.</param>
    /// <returns>
    /// The payload decoded through the table's code page. A memo has no declared width and so no
    /// padding, which is the one way it differs from a character field.
    /// </returns>
    /// <exception cref="CodeBaseException">
    /// The field is a binary memo or a general field, whose bytes are not text; or it holds no memo
    /// reference; or the entry it names is unreadable; or no encoding provider is registered.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public string GetMemoString(FieldDefinition field)
    {
        FieldValueDecoder.RefuseIfBinary(field);

        // Decoded by the same rules as any other text: as much recovered as the code page allows,
        // and never a throw for a byte it cannot map. See ADR-21.
        return TextEncoding.GetString(ReadMemo(field).Payload);
    }

    /// <summary>
    /// Gets the date picture and century policy this table's expressions are read under.
    /// </summary>
    /// <value>
    /// ADR-42's two settings, taken from the engine when the table was opened. They matter to a
    /// [i]key[/i]: the picture's length is a formatted date's key length, and a two-digit year with
    /// no century configured is refused rather than guessed, so a tag over one is refused rather
    /// than keyed differently on a different machine.
    /// </value>
    internal ExpressionOptions ExpressionOptions { get; }

    /// <summary>
    /// Gets which of the table's tags a query over it may be answered with.
    /// </summary>
    /// <value>
    /// Taken from the engine when the table was opened, like the expression options beside it, so
    /// that one table's behaviour cannot change under it while a query is being walked.
    /// </value>
    internal QueryTagScope QueryTagScope { get; }

    /// <summary>
    /// Gets the buffer the current record was read into.
    /// </summary>
    /// <value>
    /// Internal, and it is what the expression engine reads a field out of. Handing over the buffer
    /// rather than a copy is what lets one compiled expression be evaluated at every record of a
    /// scan without the record being rebuilt each time.
    /// </value>
    internal RecordBuffer CurrentRecord => record;

    /// <summary>
    /// Gets whether a field of the current record is marked null.
    /// </summary>
    /// <param name="field">The field to test.</param>
    /// <returns>
    /// Whether the record's bitmap has this field's bit set. Always false for a field the table did
    /// not declare nullable.
    /// </returns>
    /// <value>
    /// Marking a field null does not undo what was assigned to it, so the value accessors are
    /// unaffected by this and still report whatever bytes the field holds. See Decision 11.
    /// </value>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    public bool IsNull(FieldDefinition field)
    {
        using Hold hold = Enter();

        if (field.NullBit is not int bit || NullFlags is not FieldDefinition flags)
            return false;

        ReadOnlySpan<byte> bitmap = record.Field(flags);
        int byteIndex = bit / 8;

        return byteIndex < bitmap.Length && (bitmap[byteIndex] & (1 << (bit % 8))) != 0;
    }

    /// <summary>
    /// Forgets every block of this table's files that the cache is holding.
    /// </summary>
    /// <returns>How many blocks were given up, which is zero when nothing was being cached.</returns>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <value>
    /// [c]d4freeBlocks[/c] ([c]d4index.c:29[/c]), and it has **two halves** because this port holds
    /// blocks in two places. One is the engine's pool, shared by every file. The other is the block a
    /// parked tag cursor is sitting on, which is its own copy of those bytes and would otherwise keep
    /// answering from what it read before — so dropping only the pool would leave an indexed walk
    /// reading stale bytes while the record path read fresh ones, which is worse than doing neither.
    ///
    /// The engine's own [c]DropCachedBlocks[/c] drops every table's; this drops one table's.
    /// </value>
    public int DropCachedBlocks()
    {
        using Hold hold = Enter();

        int dropped = Dropped(opened.Data) + Dropped(opened.Memo) + (opened.Index?.Invalidate() ?? 0);

        foreach (TableTagCursor cursor in tagCursors.Values)
            cursor.ForgetBlocks();

        return dropped;
    }

    /// <summary>
    /// Reads this table's files again, from the record the cursor is on outwards.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <value>
    /// [c]d4refresh[/c] ([c]D4FRESH.C:130-175[/c]) without its lock branch. The reference can skip the
    /// work when a lock proves nothing may have changed; this library holds no locks, so it always does
    /// it, which is slower and honest. That branch arrives with the locking capability rather than being
    /// guessed at now.
    ///
    /// What it does: drops what is cached for this table, forgets the blocks its cursors hold, and
    /// **re-reads the current record in place** — the cursor stays on the same record number, and a
    /// [c]Skip[/c] from there re-finds its place in the tag by descending rather than walking.
    ///
    /// What it does *not* do is reset a memo cache, because there is none: [c]MemoReader[/c] keeps no
    /// state between calls, so [c]f4memoReset[/c] has no counterpart here. When a write path gives memo
    /// values somewhere to be held, this is where resetting them belongs.
    ///
    /// It is not a promise of currency and cannot be one until locking exists: it says "forget what you
    /// saw", and another process may write between this call and the next read.
    /// </value>
    public void Refresh()
    {
        using Hold hold = Enter();

        DropCachedBlocks();

        // Only when the cursor is on a record. Past either end there is nothing to re-read, and the
        // blank record behind the cursor is not something a file can refresh.
        if (position.Number >= 1 && position.Number <= RecordCount && !position.Eof && !position.Bof)
            Fetch(position.Number);
    }

    /// <summary>
    /// Closes the table and the files opened for it.
    /// </summary>
    public void Dispose()
    {
        if (closed)
            return;

        closed = true;
        opened.Index?.Dispose();
        opened.Memo?.Dispose();
        opened.Data.Dispose();
        onClosed(this);
    }

    /// <summary>
    /// Reads the entry a memo field of the current record points at.
    /// </summary>
    private MemoEntry ReadMemo(FieldDefinition field)
    {
        using Hold hold = Enter();

        int block = FieldValueDecoder.MemoBlock(record, field);
        if (block <= MemoReference.None)
            return MemoEntry.Absent;

        if (memoReader is null)
        {
            throw new CodeBaseException(
                ErrorCode.Data,
                $"Field '{field.Name}' of record {position.Number} refers to memo block {block}, " +
                "but the table declares no memo file. The header and the field descriptors " +
                "disagree with each other.");
        }

        return memoReader.Read(block, $"Field '{field.Name}' of record {position.Number}");
    }

    /// <summary>
    /// Reads a record into the buffer and puts the cursor on it.
    /// </summary>
    private static int Dropped(IRandomAccessSource? source) =>
        source is CachingRandomAccessSource caching ? caching.Invalidate() : 0;

    private void Fetch(int recordNumber)
    {
        reader.Read(recordNumber, record);
        position.MovedTo(recordNumber);
    }

    /// <summary>
    /// Puts the cursor past the last record, with a blank record behind it.
    /// </summary>
    private void MovePastEnd()
    {
        position.MovedPastEnd(RecordCount);
        record.Blank(blankRecord);
    }

    /// <summary>
    /// Claims this table for the current operation, refusing a second one already in flight.
    /// </summary>
    /// <returns>A hold to dispose when the operation ends.</returns>
    /// <exception cref="ObjectDisposedException">The table has been closed.</exception>
    /// <exception cref="CodeBaseException">Another thread is in the middle of an operation.</exception>
    /// <remarks>
    /// **A detector and not a lock.** It cannot make concurrent use safe — the cursor is a protocol
    /// spanning several calls, so nothing inside one call could — and it does not try. What it does is
    /// turn the failure from a plausible-looking wrong record into an exception, which is the trade the
    /// ground rule about wrong record sets asks for.
    ///
    /// Re-entrant for the thread that holds it, because operations here legitimately call one another —
    /// [c]Refresh[/c] calls [c]DropCachedBlocks[/c] — while a *different* thread arriving is exactly
    /// what is being reported. And being a detector rather than a mutex, it may miss a racer that
    /// arrives in the same instant; it is a smoke alarm, not a fire door.
    /// </remarks>
    private Hold Enter()
    {
        ObjectDisposedException.ThrowIf(closed, this);

        int me = Environment.CurrentManagedThreadId;
        int holder = Interlocked.CompareExchange(ref owner, me, 0);

        if (holder != 0 && holder != me)
        {
            throw new CodeBaseException(
                ErrorCode.Info,
                $"This table is already in the middle of an operation on thread {holder}, and a table " +
                "is not safe to use from two threads at once. What has to be serialised is a sequence " +
                "of calls and not a single one, because the cursor carries between them, so the lock " +
                "belongs around your own unit of work. Moving a table between threads is fine; being " +
                "in two of them at once is not.");
        }

        depth++;
        return new Hold(this);
    }


    /// <summary>
    /// Releases the claim <see cref="Enter"/> took.
    /// </summary>
    private readonly struct Hold(Table table) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose()
        {
            if (--table.depth == 0)
                Volatile.Write(ref table.owner, 0);
        }
    }
}
