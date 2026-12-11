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

    /// <summary>
    /// Gets what a field of this table is read from now: its current record, its null flags and its memo file.
    /// </summary>
    /// <returns>The table's reading context, as it stands at the call.</returns>
    /// <value>
    /// Taken under the table's claim, so a use of the table on another thread at the same moment is
    /// caught as any other is (ADR-41). It is asked for at every read, because a table moves between
    /// two evaluations of the same expression and the reference reads the buffer as it stands
    /// (e4functi.c:597-620).
    /// </value>
    EvaluationContext ReadingContext();
}
