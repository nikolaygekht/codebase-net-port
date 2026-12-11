namespace CodeBase.Net.Expressions;

/// <summary>
/// The open table a field of another table belongs to.
///
/// An expression compiled over one table may name a field of another open table by its alias. Such a
/// field carries the table it came from, so that two fields of identical shape from two tables -- a
/// self-join's two handles on one file among them -- are never taken for one another. The reference
/// compares the owning handle for the same reason (r4log.c:176-190, ADR-89).
///
/// Identity is the reference: one owner per open table handle, compared with
/// [c]ReferenceEquals[/c], never by alias, file or shape.
/// </summary>
internal interface IFieldOwner
{
    /// <summary>
    /// Gets the name the table answers to in an expression, for messages.
    /// </summary>
    string Alias { get; }
}
