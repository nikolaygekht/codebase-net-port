using CodeBase.Net.Dbf;

namespace CodeBase.Net.Expressions;

/// <summary>
/// Resolves a name in one table's expression among every table its engine has open.
///
/// An unqualified name is always a field of the compiling table. A qualified one is resolved in this
/// order, which is the reference's alias-first search narrowed by two decisions (ADR-89, ADR-92):
///
/// 1. the compiling table's own alias, which always means that table, whatever else is open;
/// 2. another open table's alias: one such table resolves the name and stamps the field with its
///    owner; two or more are refused as ambiguous (the reference takes the first opened, which
///    makes the answer depend on the order of opening);
/// 3. the compiling table's file name, last, so a renamed table still answers to the name its tags
///    were written with, but never in place of a table whose alias it is (C4CODE.C:2721-2779).
///
/// In a tag's expression another open table is refused (-510): a tag's keys come from its own
/// table's records alone (e4parse.c:2383-2387). There the file's name comes second, before the other
/// tables, since a tag is its file's: with a file open twice and one handle renamed, the file's name in
/// that handle's tag means the handle itself, where the reference, searching aliases first, would
/// find the other handle and refuse its own file's tag.
/// </summary>
internal sealed class OpenTablesFieldMetadata : IFieldMetadata
{
    private readonly TableFieldMetadata own;
    private readonly string alias;
    private readonly string stem;
    private readonly IReadOnlyList<OpenTableFields> others;
    private readonly bool inTag;

    /// <summary>
    /// Builds the answer set for one table's expression.
    /// </summary>
    /// <param name="fields">The compiling table's fields, in table order.</param>
    /// <param name="alias">The compiling table's alias.</param>
    /// <param name="stem">The compiling table's file name without folder or extension.</param>
    /// <param name="longFieldNames">Whether the compiling table stores long field names.</param>
    /// <param name="others">The other tables the engine has open, the compiling table not among them.</param>
    /// <param name="inTag">Whether the expression is a tag's, where another table may not be named.</param>
    public OpenTablesFieldMetadata(
        IReadOnlyList<FieldDefinition> fields,
        string alias,
        string stem,
        bool longFieldNames,
        IReadOnlyList<OpenTableFields> others,
        bool inTag)
    {
        own = new TableFieldMetadata(fields, alias, longFieldNames);
        this.alias = alias;
        this.stem = stem;
        this.others = others;
        this.inTag = inTag;
        Aliases = [alias, stem, .. others.Select(o => o.Alias)];
    }

    /// <summary>
    /// Gets every name a field may be qualified by, for the scanner.
    /// </summary>
    public IReadOnlyCollection<string> Aliases { get; }

    /// <inheritdoc/>
    public bool LongFieldNames => own.LongFieldNames;

    /// <inheritdoc/>
    public bool LongFieldNamesFor(string qualifier) =>
        Resolve(qualifier) is OpenTableFields other ? other.LongFieldNames : own.LongFieldNames;

    /// <inheritdoc/>
    public FieldReference? Find(string? qualifier, string name)
    {
        if (qualifier is null || Resolve(qualifier) is not OpenTableFields other)
        {
            return qualifier is null || IsOwn(qualifier) ? own.Find(null, name) : null;
        }

        if (inTag)
        {
            throw new CodeBaseException(
                ErrorCode.TagExpression,
                $"A tag's expression names '{qualifier}', another open table; a tag may name only its own table's fields.");
        }

        for (int i = 0; i < other.Fields.Count; i++)
        {
            if (string.Equals(other.Fields[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return new FieldReference(i + 1, other.Fields[i], other.Owner);
        }

        return null;
    }

    /// <summary>
    /// Finds the other open table a qualifier names, or null where it names the compiling table or none.
    /// </summary>
    private OpenTableFields? Resolve(string qualifier)
    {
        // In a tag the file's own name is the table's before anyone else's: a tag belongs to its
        // file, and a self-join's renamed child must still use the tags its file carries.
        if (Same(qualifier, alias) || (inTag && Same(qualifier, stem)))
            return null;

        OpenTableFields? found = null;
        foreach (OpenTableFields other in others)
        {
            if (!Same(qualifier, other.Alias))
                continue;

            if (found is not null)
            {
                throw new CodeBaseException(
                    ErrorCode.Info,
                    $"The alias '{qualifier}' is ambiguous: more than one open table answers to it. Give one of them another alias.");
            }

            found = other;
        }

        return found;
    }

    private bool IsOwn(string qualifier) => Same(qualifier, alias) || Same(qualifier, stem);

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
