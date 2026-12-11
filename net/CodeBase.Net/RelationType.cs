namespace CodeBase.Net;

/// <summary>
/// How a child table's record is found from its parent's.
/// </summary>
public enum RelationType
{
    /// <summary>
    /// The child is on the record whose key equals the parent expression's value, or on none.
    /// </summary>
    /// <value>CodeBase's [c]relate4exact[/c], the default.</value>
    Exact,

    /// <summary>
    /// The child yields one row for every record whose key equals the parent expression's value, so the relation is a join.
    /// </summary>
    /// <value>CodeBase's [c]relate4scan[/c]. It needs a tag to scan.</value>
    Scan,

    /// <summary>
    /// The child is on the first record whose key is not below the parent expression's value, so a missing exact match is never a miss.
    /// </summary>
    /// <value>CodeBase's [c]relate4approx[/c].</value>
    Approximate,
}
