using CodeBase.Net.Relations;

namespace CodeBase.Net;

/// <summary>
/// A table in a relation tree, with the child tables related to it.
///
/// The root of a tree is a [clink=CodeBase.Net.Relation]Relation[/clink]; every table below it is a
/// [clink=CodeBase.Net.RelatedTable]RelatedTable[/clink]. Both add children the same way, which is
/// all they share. A tree is not for use by two threads at once, as a table is not.
/// </summary>
public abstract class RelationNode
{
    private readonly List<RelatedTable> children = [];

    /// <summary>
    /// Initializes a node over a table.
    /// </summary>
    /// <param name="table">The table.</param>
    private protected RelationNode(Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        Table = table;
    }

    /// <summary>
    /// Gets the table this node positions.
    /// </summary>
    public Table Table { get; }

    /// <summary>
    /// Gets the tables related to this one, in the order they were added.
    /// </summary>
    public IReadOnlyList<RelatedTable> Children => children;

    /// <summary>
    /// Gets the relation at the root of this node's tree.
    /// </summary>
    internal abstract Relation Root { get; }

    /// <summary>
    /// Relates a child table to this one.
    /// </summary>
    /// <param name="child">The child table, open in the same engine as this one and not yet anywhere in the tree.</param>
    /// <param name="parentExpression">
    /// The expression, over this table, whose value finds the child's record: a key sought in the
    /// child's tag, or a record number where there is no tag.
    /// </param>
    /// <param name="childTag">The child's tag the value is sought in, or null to relate by record number.</param>
    /// <returns>The child, which further tables can be related to in turn.</returns>
    /// <exception cref="ArgumentNullException">The child or the expression is null.</exception>
    /// <exception cref="ArgumentException">
    /// The child is already in the tree, the root included; it is open in another engine; or the tag
    /// is not one of the child's.
    /// </exception>
    /// <exception cref="CodeBaseException">
    /// The expression cannot be compiled over this table, with the parser's code; or its result type
    /// differs from the type of the tag's keys ([c]ErrorCode.Relate[/c]).
    /// </exception>
    /// <exception cref="ObjectDisposedException">This table or the child has been closed.</exception>
    /// <value>
    /// CodeBase's [c]relate4createSlave[/c]. The expression is compiled once, here, over this table;
    /// it may name another open table's field through that table's alias. With a tag, its result type
    /// must equal the type of the tag's own expression: [c]VAL(X)[/c], a computed number, does not
    /// match a tag over a numeric field, whose keys are the field's. Without a tag nothing is checked,
    /// as CodeBase checks nothing.
    ///
    /// A table may be in a tree once. A self-join relates a second handle on the same file, which is
    /// another table; giving it an alias of its own is how an expression tells the two apart.
    /// </value>
    public RelatedTable AddChild(Table child, string parentExpression, Tag? childTag)
    {
        ArgumentNullException.ThrowIfNull(child);
        ArgumentNullException.ThrowIfNull(parentExpression);

        Admission admitted = RelationRules.Admit(this, child, parentExpression, childTag);
        var added = new RelatedTable(child, this, parentExpression, childTag, admitted);
        children.Add(added);

        return added;
    }

    /// <summary>
    /// Answers whether a table is this node's or any node's below it.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>True where the table is already in this part of the tree.</returns>
    internal bool Holds(Table table) =>
        ReferenceEquals(Table, table) || children.Any(c => c.Holds(table));
}
