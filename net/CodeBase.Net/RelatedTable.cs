using CodeBase.Net.Expressions;
using CodeBase.Net.Relations;

namespace CodeBase.Net;

/// <summary>
/// A child table in a relation tree, with the expression and tag that relate it to its parent.
///
/// CodeBase's [c]RELATE4[/c] below the root. Made by
/// [clink=CodeBase.Net.RelationNode.AddChild]AddChild[/clink].
/// </summary>
public sealed class RelatedTable : RelationNode
{
    private readonly Admission admitted;
    private RelationType type = RelationType.Exact;
    private MissingRecordAction missingRecord = MissingRecordAction.Blank;
    private int matchLength;

    internal RelatedTable(Table table, RelationNode parent, string parentExpression, Tag? childTag, Admission admitted)
        : base(table)
    {
        Parent = parent;
        ParentExpression = parentExpression;
        ChildTag = childTag;
        this.admitted = admitted;
        matchLength = admitted.BaseMatchLength;
    }

    /// <summary>
    /// Gets the node this table is related to.
    /// </summary>
    public RelationNode Parent { get; }

    /// <summary>
    /// Gets the relation this table belongs to.
    /// </summary>
    public Relation Relation => Parent.Root;

    /// <inheritdoc/>
    internal override Relation Root => Parent.Root;

    /// <summary>
    /// Gets the expression, over the parent table, whose value finds this table's record.
    /// </summary>
    public string ParentExpression { get; }

    /// <summary>
    /// Gets the tag the parent expression's value is sought in, or null where this table is related by record number.
    /// </summary>
    public Tag? ChildTag { get; }

    /// <summary>
    /// Puts this table on the record its parent's current record names.
    /// </summary>
    /// <exception cref="CodeBaseException">
    /// No record matches and the missing-record action is [c]Skip[/c] ([c]ErrorCode.Relate[/c]) or
    /// [c]Terminate[/c] ([c]ErrorCode.LookupError[/c]); or the parent expression cannot be evaluated.
    /// </exception>
    /// <exception cref="ObjectDisposedException">This table or its parent has been closed.</exception>
    /// <value>
    /// CodeBase's [c]relate4doOne[/c]. The parent expression is evaluated over the parent's current
    /// record, reading any other table's field where that table stands now.
    ///
    /// With a tag, the value is sought in it over [c]MatchLength[/c] bytes, and the tag is left
    /// selected on this table (ADR-91). An exact or scan relation goes to the first matching record. An
    /// approximate one goes to the first record not below the value, or past the end, which is not a
    /// miss. Without a tag, the value is a record number and no tag is left selected.
    ///
    /// When nothing matches: under [c]Blank[/c] this table is left on a blank record past its end;
    /// under [c]Skip[/c] or [c]Terminate[/c] the call fails and the record stays where it was. This
    /// table's own children are not touched; [c]PositionChildren[/c] positions them.
    ///
    /// Where this differs from CodeBase: a tag over [c]ASCEND()[/c] or [c]DESCEND()[/c] of a string is
    /// sought through that transform and finds its record, which CodeBase's never does; and a negative
    /// record number is a miss like zero, where CodeBase raises (ADR-94).
    /// </value>
    public void Position() => RelationLookup.Position(this, inTree: false);

    /// <summary>
    /// Gets the parent expression as it was compiled over the parent table.
    /// </summary>
    internal CompiledExpression Compiled => admitted.Compiled;

    /// <summary>
    /// Gets or sets how this table's record is found from its parent's.
    /// </summary>
    /// <value>
    /// [c]RelationType.Exact[/c] until set, as in CodeBase. Scanning needs a
    /// tag; CodeBase accepts a tagless scan and then fails on a null pointer when it moves, so here the
    /// setting is refused instead (ADR-92).
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of the enumeration's members.</exception>
    /// <exception cref="CodeBaseException">
    /// Scanning was asked for on a table related by record number ([c]ErrorCode.Relate[/c]).
    /// </exception>
    public RelationType Type
    {
        get => type;
        set
        {
            if (!Enum.IsDefined(value))
                throw new ArgumentOutOfRangeException(nameof(value), value, "Not a relation type.");

            if (value == RelationType.Scan && ChildTag is null)
            {
                throw new CodeBaseException(
                    ErrorCode.Relate,
                    $"The table '{Table.Alias}' is related by record number, and only a table related through a tag can be scanned.");
            }

            type = value;
        }
    }

    /// <summary>
    /// Gets or sets what happens when this table has no record matching its parent's.
    /// </summary>
    /// <value>
    /// [c]MissingRecordAction.Blank[/c] until set, as in CodeBase.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of the enumeration's members.</exception>
    public MissingRecordAction MissingRecord
    {
        get => missingRecord;
        set
        {
            if (!Enum.IsDefined(value))
                throw new ArgumentOutOfRangeException(nameof(value), value, "Not a missing-record action.");

            missingRecord = value;
        }
    }

    /// <summary>
    /// Gets or sets how many bytes of the parent expression's key are compared when this table's record is sought.
    /// </summary>
    /// <value>
    /// CodeBase's [c]relate4matchLen[/c]. It starts at the longest the expression and the tag allow: the
    /// expression's key length, one byte more where the expression cannot be null and the tag's keys can
    /// (the sought key gains the null marker), but no longer than the tag's key. Without a tag it is the
    /// expression's key length.
    ///
    /// Setting it stores at most that longest length, so reading it back says what was stored, which
    /// may be less than what was set. Setting 0 or less restores the longest. A shorter length makes
    /// the seek match on a prefix, which only character keys have.
    /// </value>
    /// <exception cref="CodeBaseException">
    /// A length above 0 was set on a tag whose keys are not character ([c]ErrorCode.Relate[/c]).
    /// </exception>
    public int MatchLength
    {
        get => matchLength;
        set => matchLength = RelationRules.MatchLength(value, admitted.BaseMatchLength, admitted.Tag);
    }
}
