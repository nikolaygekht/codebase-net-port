using CodeBase.Net.Expressions;

namespace CodeBase.Net;

/// <summary>
/// One open table, as the owner of the fields another table's expression names in it.
/// </summary>
/// <param name="table">The table.</param>
/// <value>
/// A separate object rather than the table itself, so the public [c]Table[/c] does not show an
/// internal interface among the ones it implements. There is exactly one per table, made when the
/// table is opened, so comparing owners by reference compares table handles.
/// </value>
internal sealed class TableFieldOwner(Table table) : IFieldOwner
{
    /// <inheritdoc/>
    public string Alias => table.Alias;

    /// <inheritdoc/>
    public EvaluationContext ReadingContext() => table.ClaimedEvaluationContext();
}
