using CodeBase.Net.Expressions;

namespace CodeBase.Net.Relations;

/// <summary>
/// The rules a child table must pass to join a relation tree.
///
/// Those of CodeBase's [c]relate4createSlave[/c] (specs/RELATIONS.md section 2.2): a table is in a
/// tree once, the parent expression compiles over the parent's table, and with a tag the two result
/// types are equal. And three CodeBase cannot meet, because it has one [c]CODE4[/c] and takes a tag
/// as a pointer: the child is open in the parent's engine, the tag is the child's, and both are open.
/// </summary>
internal static class RelationRules
{
    /// <summary>
    /// Checks a child against the tree and compiles its parent expression.
    /// </summary>
    /// <param name="parent">The node the child is added under.</param>
    /// <param name="child">The child table.</param>
    /// <param name="parentExpression">The expression over the parent's table.</param>
    /// <param name="childTag">The child's tag, or null.</param>
    /// <returns>The compiled parent expression, the tag's shape, and the base match length.</returns>
    /// <exception cref="ArgumentException">The child is in the tree already, is open in another engine, or the tag is not its own.</exception>
    /// <exception cref="CodeBaseException">The expression does not compile, or its type differs from the tag's.</exception>
    /// <exception cref="ObjectDisposedException">The parent's table or the child has been closed.</exception>
    public static Admission Admit(RelationNode parent, Table child, string parentExpression, Tag? childTag)
    {
        if (parent.Root.Holds(child))
        {
            throw new ArgumentException(
                $"The table '{child.Alias}' is already in this relation; a self-join relates a second handle on its file.",
                nameof(child));
        }

        if (!ReferenceEquals(child.Engine, parent.Table.Engine))
        {
            throw new ArgumentException(
                $"The table '{child.Alias}' is open in another engine than the relation's tables.",
                nameof(child));
        }

        if (childTag is not null && !(child.Tags.TryGet(childTag.Name, out Tag? mine) && ReferenceEquals(mine, childTag)))
        {
            throw new ArgumentException(
                $"The tag '{childTag.Name}' is not one of the table '{child.Alias}''s tags.",
                nameof(childTag));
        }

        child.EnsureOpen();
        CompiledExpression compiled = parent.Table.CompileExpression(parentExpression);

        if (childTag is null)
            RequireANumber(compiled);

        TagKeyShape? shape = childTag is null ? null : child.DescribeTag(childTag);
        if (shape is TagKeyShape known && childTag is not null)
            RequireSameType(compiled, known.Expression, childTag.Name);

        return new Admission(compiled, shape, BaseMatchLength(compiled, shape));
    }

    /// <summary>
    /// Works out the longest match length a child allows (r4relate.c:3013-3038).
    /// </summary>
    /// <param name="parent">The compiled parent expression.</param>
    /// <param name="tag">The child's tag, or null for a relation by record number.</param>
    /// <returns>The base match length.</returns>
    /// <value>
    /// The parent expression's key length, worked out without a tag's context, so a collated tag's
    /// doubled keys do not lengthen it: under GENERAL a ten-character expression matches ten bytes of a
    /// twenty-byte key, which is the reference's arithmetic (corpus row c10). One byte more where the
    /// expression cannot be null and the tag's keys can, because the sought key will gain the null
    /// marker; then no longer than the tag's key.
    /// </value>
    public static int BaseMatchLength(CompiledExpression parent, TagKeyShape? tag)
    {
        int length = ExpressionKey.Length(parent);

        if (tag is not TagKeyShape known)
            return length;

        if (known.CanBeAbsent && !ExpressionKey.CanBeAbsent(parent))
            length++;

        return Math.Min(length, known.KeyLength);
    }

    /// <summary>
    /// Works out the match length a request stores (r4relate.c:3042-3079).
    /// </summary>
    /// <param name="requested">The length asked for; 0 or less asks for the base.</param>
    /// <param name="baseLength">The child's base match length.</param>
    /// <param name="tag">The child's tag, or null for a relation by record number.</param>
    /// <returns>The length to store.</returns>
    /// <exception cref="CodeBaseException">
    /// A length above 0 was asked for on a tag whose keys are not character ([c]ErrorCode.Relate[/c]).
    /// </exception>
    /// <value>
    /// The reference cuts a request to the tag expression's key length as well. The base is never
    /// longer than that, because an open tag's expression keys to its header's length (step 012's
    /// E84901 rule), so that second cut cannot change the answer and is not made.
    /// </value>
    public static int MatchLength(int requested, int baseLength, TagKeyShape? tag)
    {
        if (requested <= 0)
            return baseLength;

        if (tag is TagKeyShape known && known.Expression.ResultType != ExpressionType.Character)
        {
            throw new CodeBaseException(
                ErrorCode.Relate,
                $"A match length can be set only where the tag's keys are characters; these are {known.Expression.ResultType}.");
        }

        return Math.Min(requested, baseLength);
    }

    /// <summary>
    /// Refuses a parent expression that is not a number, for a relation by record number (ADR-96).
    /// </summary>
    /// <param name="parent">The compiled parent expression.</param>
    /// <exception cref="CodeBaseException">The expression's result is not a number ([c]ErrorCode.Relate[/c]).</exception>
    /// <value>
    /// Visual FoxPro refuses a character expression into a table with no index (error 26), and a
    /// record number is a number. CodeBase accepts anything and reads text through a conversion whose
    /// rules are not in its source; refusing it is what keeps a relation from guessing.
    /// </value>
    public static void RequireANumber(CompiledExpression parent)
    {
        if (!RelationRecordNumber.Reads(parent.ResultType))
        {
            throw new CodeBaseException(
                ErrorCode.Relate,
                $"A relation without a tag goes to a record number, and '{parent.Source}' produces {parent.ResultType}, not a number; write VAL() around text that holds one.");
        }
    }

    /// <summary>
    /// Refuses a parent expression whose result type is not the type of the tag's own expression (r4relate.c:1356-1368).
    /// </summary>
    /// <param name="parent">The compiled parent expression.</param>
    /// <param name="tag">The tag's compiled expression.</param>
    /// <param name="tagName">The tag's name, for the message.</param>
    /// <exception cref="CodeBaseException">The two types differ ([c]ErrorCode.Relate[/c]).</exception>
    /// <value>
    /// Result types and not key types: a computed number ([c]VAL[/c], a double) against a tag over a
    /// numeric field (the field's text form) is refused, though both key as eight-byte doubles. That is
    /// the reference's rule, and the corpus witnesses it.
    /// </value>
    public static void RequireSameType(CompiledExpression parent, CompiledExpression tag, string tagName)
    {
        if (parent.ResultType != tag.ResultType)
        {
            throw new CodeBaseException(
                ErrorCode.Relate,
                $"The expression '{parent.Source}' produces {parent.ResultType}, and the keys of tag '{tagName}' are {tag.ResultType}; a relation needs the two to be of one type.");
        }
    }
}

/// <summary>
/// What admitting a child produced: its compiled parent expression, its tag's shape, and its longest match length.
/// </summary>
/// <param name="Compiled">The parent expression, compiled over the parent's table.</param>
/// <param name="Tag">The child's tag, or null for a relation by record number.</param>
/// <param name="BaseMatchLength">The longest match length the expression and the tag allow.</param>
internal readonly record struct Admission(CompiledExpression Compiled, TagKeyShape? Tag, int BaseMatchLength);
