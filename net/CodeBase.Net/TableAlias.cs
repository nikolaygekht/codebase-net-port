namespace CodeBase.Net;

/// <summary>
/// The name a table answers to in an expression: its default, and which names may replace it.
/// </summary>
internal static class TableAlias
{
    /// <summary>
    /// The longest alias, which is the reference's buffer less its terminator (d4data.h:3461, d4defs.h:1694).
    /// </summary>
    public const int MaximumLength = 32;

    /// <summary>
    /// Derives a table's default alias from the name it was opened by.
    /// </summary>
    /// <param name="path">The path the table was opened by.</param>
    /// <returns>The alias.</returns>
    /// <value>
    /// The name without its folder or extension, cut at 32 characters, with blanks turned into
    /// underscores (D4OPEN.C:785-787, u4name.c:1013-1080, d4data.c:127-142). Case is kept as given;
    /// matching an alias ignores it.
    /// </value>
    public static string Default(string path)
    {
        string stem = Path.GetFileNameWithoutExtension(path);
        if (stem.Length > MaximumLength)
            stem = stem[..MaximumLength];

        return stem.Replace(' ', '_');
    }

    /// <summary>
    /// Refuses a name no expression could ever qualify a field with.
    /// </summary>
    /// <param name="alias">The name a caller wants to give a table.</param>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="ArgumentException">The name is not 1 to 32 letters, digits and underscores.</exception>
    /// <value>
    /// The scanner reads a qualifier as a run of letters, digits and underscores (e4parse.c:2498-2513),
    /// so a name with anything else in it, or none at all, could never be matched. The reference
    /// accepts any name; refusing one here tells the caller at once rather than at every expression.
    /// </value>
    public static void Check(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);

        if (alias.Length is 0 or > MaximumLength || !alias.All(IsNameCharacter))
        {
            throw new ArgumentException(
                $"A table alias is 1 to {MaximumLength} letters, digits and underscores, which '{alias}' is not.",
                nameof(alias));
        }
    }

    private static bool IsNameCharacter(char ch) =>
        ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_';
}
