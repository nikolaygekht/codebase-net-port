namespace CodeBase.Net.Expressions;

/// <summary>
/// The two settings the reference implementation calls a language, made explicit.
///
/// They are not localisation. No locale interface appears anywhere in the reference: the date picture
/// comes from a compile-time switch and the century, when the picture carries no century digits,
/// comes from a read of the system clock. So it is two constants and a clock read, and this makes
/// both a caller's choice.
///
/// The default has no century inference at all, which makes the clock-dependent path unreachable
/// unless a caller asks for it. A two-digit year with no century configured is refused rather than
/// guessed, because guessing means a stored key whose meaning changes with the calendar.
///
/// Governing decision: ADR-42. Governing specification: EXPRESSIONS.md section 7.3.
/// </summary>
public sealed class ExpressionOptions
{
    /// <summary>
    /// The picture the reference's default build carries.
    /// </summary>
    private const string ReferencePicture = "MM/DD/YY";

    /// <summary>
    /// The settings that infer nothing, which is what this engine does unless asked otherwise.
    /// </summary>
    /// <value>
    /// A four-digit picture, so no century has to be inferred and the clock is never read. Text that
    /// does not carry a full year is refused by the picture rather than completed by a guess.
    /// </value>
    public static ExpressionOptions Invariant { get; } = new("CCYYMMDD", null);

    /// <summary>
    /// The settings that reproduce the reference implementation's default build.
    /// </summary>
    /// <value>
    /// Its picture, and no century, which leaves a two-digit year refused. A caller who wants the
    /// reference's own answer for a two-digit year has to say which century, because the reference's
    /// answer was whatever century the machine was in when it ran.
    /// </value>
    public static ExpressionOptions CodeBase { get; } = new(ReferencePicture, null);

    /// <summary>
    /// Gets the settings an engine has before a caller sets any: the invariant ones, marked as unchosen.
    /// </summary>
    /// <value>
    /// They read and write dates exactly as [c]Invariant[/c] does. The mark matters only to a tag whose
    /// key passes through the date picture, which is refused under them (ADR-74).
    /// </value>
    internal static ExpressionOptions Unchosen { get; } = new("CCYYMMDD", null, isChosen: false);

    private ExpressionOptions(string datePicture, int? century, bool isChosen = true)
    {
        DatePicture = datePicture;
        Century = century;
        IsChosen = isChosen;
    }

    /// <summary>
    /// Gets the picture a date is read and written with.
    /// </summary>
    /// <value>
    /// Its length is byte-affecting: a formatted date's result length is the picture's length, so a
    /// stored key built with one picture cannot be rebuilt with a picture of a different length. Two
    /// pictures of equal length are indistinguishable from the file, which is why this is a setting
    /// and not an inference.
    ///
    /// With no century letter C in the picture, one or two Y letters are the year within its century,
    /// and four are the whole year, as [c]CCYY[/c] is: under [c]YYYY-MM-DD[/c], 15 June 1987 is written
    /// [c]1987-06-15[/c] and read back as the same day. The C library's Swedish and Finnish builds,
    /// which ship that picture, write [c]87YY-06-15[/c] (ADR-71).
    /// </value>
    public string DatePicture { get; }

    /// <summary>
    /// Gets the century a two-digit year belongs to, or null to refuse one.
    /// </summary>
    /// <value>
    /// Twenty means the twenty-first century, matching the reference's own division of the clock's
    /// year by one hundred. Null refuses, which is the default.
    /// </value>
    public int? Century { get; }

    /// <summary>
    /// Gets a value indicating whether a caller chose these settings rather than leaving the engine's default.
    /// </summary>
    /// <value>
    /// An index records a key's length and not the picture the key was built with, and two pictures of
    /// one length give different keys for the same date. So a tag keyed through the picture can only be
    /// read under a picture somebody vouched for. Every public instance, and every one derived from any
    /// instance, is chosen; only an engine's untouched default is not (ADR-42, ADR-74).
    /// </value>
    internal bool IsChosen { get; }

    /// <summary>
    /// Returns these settings with a century to complete a two-digit year with.
    /// </summary>
    /// <param name="century">The century, as the reference computes it: the year divided by a hundred.</param>
    /// <returns>The settings.</returns>
    public ExpressionOptions WithCentury(int century) => new(DatePicture, century);

    /// <summary>
    /// Returns these settings with a different date picture.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The settings.</returns>
    public ExpressionOptions WithDatePicture(string picture) => new(picture, Century);
}
