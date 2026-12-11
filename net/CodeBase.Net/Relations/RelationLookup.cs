using CodeBase.Net.Cdx;
using CodeBase.Net.Expressions;

namespace CodeBase.Net.Relations;

/// <summary>
/// Positions one child from its parent's current record, and acts on a miss.
///
/// CodeBase's [c]relate4lookup[/c] (r4relate.c:2911-2960), with [c]relate4lookupTag[/c],
/// [c]relate4lookupRecno[/c] and [c]relate4lookupError[/c]. The parent expression is evaluated over
/// the parent's current record; with a tag its value becomes a key the child's tag is sought with
/// (RelationKey), without one a record number (RelationRecordNumber). Approximate never misses: it
/// lands on the next key, or past the end. On a miss the child's action decides: blank past its end,
/// or a failure.
/// </summary>
internal static class RelationLookup
{
    /// <summary>
    /// Positions a child.
    /// </summary>
    /// <param name="child">The child.</param>
    /// <param name="inTree">
    /// Whether this is part of positioning a whole tree, where a miss under [c]Skip[/c] is a lookup
    /// error (−720) rather than a relation error (−710), as the reference reports the two calls
    /// differently (r4relate.c:1620-1627, 1697-1704).
    /// </param>
    /// <returns>True where the child is on a record; false where it was left blank past its end.</returns>
    /// <exception cref="CodeBaseException">A miss under [c]Skip[/c] or [c]Terminate[/c].</exception>
    public static bool Position(RelatedTable child, bool inTree)
    {
        Table table = child.Table;
        ExpressionValue value = new ExpressionEvaluator(child.Compiled)
            .Evaluate(child.Parent.Table.ClaimedEvaluationContext());

        bool found = child.ChildTag is Tag tag
            ? table.SeekForRelation(
                tag,
                RelationKey.Search(value, child.Compiled, table.ConverterFor(tag), child.MatchLength),
                child.Type == RelationType.Approximate)
            : ByRecordNumber(child, table, RelationRecordNumber.Of(value));

        if (found)
            return !table.Eof;

        switch (child.MissingRecord)
        {
            case MissingRecordAction.Blank:
                table.MovePastEndForRelation();
                return false;

            case MissingRecordAction.Skip when !inTree:
                throw new CodeBaseException(
                    ErrorCode.Relate,
                    $"The table '{table.Alias}' has no record matching its parent's, and its relation skips such a row.");

            default:
                throw new CodeBaseException(
                    ErrorCode.LookupError,
                    $"The table '{table.Alias}' has no record matching its parent's.");
        }
    }

    private static bool ByRecordNumber(RelatedTable child, Table table, long recordNumber)
    {
        if (table.GoForRelation(recordNumber))
            return true;

        if (child.Type != RelationType.Approximate)
            return false;

        table.MovePastEndForRelation();
        return true;
    }
}
