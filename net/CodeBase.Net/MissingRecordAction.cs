namespace CodeBase.Net;

/// <summary>
/// What a relation does when a child has no record matching its parent's.
/// </summary>
public enum MissingRecordAction
{
    /// <summary>
    /// The child is left on a blank record past its end, and the row is kept.
    /// </summary>
    /// <value>CodeBase's [c]relate4blank[/c], the default: an outer join.</value>
    Blank,

    /// <summary>
    /// The row is dropped.
    /// </summary>
    /// <value>CodeBase's [c]relate4skipRec[/c]: an inner join.</value>
    Skip,

    /// <summary>
    /// The movement stops with an error.
    /// </summary>
    /// <value>CodeBase's [c]relate4terminate[/c].</value>
    Terminate,
}
