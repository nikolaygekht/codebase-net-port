namespace CodeBase.Net;

/// <summary>
/// A tree of related tables: a parent table at its root, and child tables positioned from it.
///
/// CodeBase's [c]relate4init[/c] and the [c]RELATION4[/c] it returns. Build the tree with
/// [clink=CodeBase.Net.RelationNode.AddChild]AddChild[/clink], on the relation for the root's children
/// and on a child for its own.
/// </summary>
/// <example>
/// <code>
/// var relation = new Relation(orders);
/// RelatedTable customer = relation.AddChild(customers, "CUST_ID", customers.Tags["CUST_ID"]);
/// RelatedTable items = relation.AddChild(lines, "ORDER_ID", lines.Tags["ORDER_ID"]);
/// </code>
/// </example>
public sealed class Relation : RelationNode
{
    /// <summary>
    /// Starts a relation whose root is a table.
    /// </summary>
    /// <param name="parent">The table at the root.</param>
    /// <exception cref="ArgumentNullException">The table is null.</exception>
    public Relation(Table parent)
        : base(parent)
    {
    }

    /// <inheritdoc/>
    internal override Relation Root => this;
}
