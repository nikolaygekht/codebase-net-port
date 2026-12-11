using System.Text;
using CodeBase.Net.TestUtils;

namespace CodeBase.Net.Golden;

/// <summary>
/// The relation-tree dump, RELTREE.relate.dump.txt: one line per call the reference was asked, grouped by section.
///
/// Format: net/corpus/README.md, "The relation-tree dump". Each line is a row id followed by
/// [c]key=value[/c] tokens; [c]expr[/c] is quoted and escaped as in the table dumps.
/// </summary>
internal sealed class CorpusRelateDump
{
    private CorpusRelateDump(IReadOnlyDictionary<string, IReadOnlyList<RelateDumpLine>> sections)
    {
        Sections = sections;
    }

    /// <summary>Gets each section's lines, in file order, by section name without brackets.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<RelateDumpLine>> Sections { get; }

    /// <summary>Gets one section's lines.</summary>
    /// <param name="name">The section's name without brackets.</param>
    /// <returns>The lines.</returns>
    public IReadOnlyList<RelateDumpLine> Section(string name) =>
        Sections.TryGetValue(name, out IReadOnlyList<RelateDumpLine>? lines)
            ? lines
            : throw new InvalidDataException($"The relation dump has no [{name}] section.");

    /// <summary>Loads the dump from the corpus.</summary>
    /// <returns>The dump.</returns>
    public static CorpusRelateDump Load()
    {
        Dictionary<string, List<RelateDumpLine>> sections = [];
        List<RelateDumpLine>? current = null;

        foreach (string raw in File.ReadAllLines(Corpus.PathOf("RELTREE.relate.dump.txt"), Encoding.Latin1))
        {
            if (raw.Length == 0 || raw[0] == '#')
                continue;

            if (raw[0] == '[')
            {
                current = [];
                sections[raw.Trim('[', ']')] = current;
                continue;
            }

            if (current is null)
                throw new InvalidDataException($"A line comes before any section: {raw}");

            current.Add(RelateDumpLine.Parse(raw));
        }

        return new CorpusRelateDump(sections.ToDictionary(p => p.Key, p => (IReadOnlyList<RelateDumpLine>)p.Value));
    }
}

/// <summary>
/// One line of the relation-tree dump: a row id, an optional expression, and its other tokens.
/// </summary>
internal sealed class RelateDumpLine
{
    private readonly Dictionary<string, string> values;
    private readonly string? expression;

    private RelateDumpLine(string id, string? expression, Dictionary<string, string> values)
    {
        Id = id;
        this.expression = expression;
        this.values = values;
    }

    /// <summary>Gets the row id.</summary>
    public string Id { get; }

    /// <summary>Gets the expression the row was about.</summary>
    public string Expression => expression ?? throw new InvalidDataException($"Row {Id} has no expression.");

    /// <summary>Gets a value indicating whether the reference accepted the call.</summary>
    public bool Accepted => this["result"] == "ok";

    /// <summary>Gets the error code the reference raised, or zero where it raised none.</summary>
    public int ErrorCode => values.TryGetValue("errorCode", out string? code) ? int.Parse(code, System.Globalization.CultureInfo.InvariantCulture) : 0;

    /// <summary>Gets a token's value.</summary>
    /// <param name="key">The token's key.</param>
    /// <returns>Its value.</returns>
    public string this[string key] =>
        values.TryGetValue(key, out string? value)
            ? value
            : throw new InvalidDataException($"Row {Id} has no '{key}'.");

    /// <summary>Gets a value indicating whether the line carries a token.</summary>
    /// <param name="key">The token's key.</param>
    /// <returns>True where it does.</returns>
    public bool Has(string key) => values.ContainsKey(key);

    /// <summary>Gets a token's value as a number.</summary>
    /// <param name="key">The token's key.</param>
    /// <returns>Its value.</returns>
    public int Number(string key) => int.Parse(this[key], System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Reads one line.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The parsed line.</returns>
    public static RelateDumpLine Parse(string line)
    {
        int index = 0;
        string id = DumpEscape.ReadWord(line, ref index);
        string? expression = null;
        Dictionary<string, string> values = [];

        while (true)
        {
            DumpEscape.SkipSpaces(line, ref index);
            if (index >= line.Length)
                break;

            int end = line.IndexOf(' ', index);
            int equals = line.IndexOf('=', index, (end < 0 ? line.Length : end) - index);
            if (equals < 0)
            {
                // A flag with no value, such as PENDING-ERROR: kept so a test can refuse it.
                values[DumpEscape.ReadWord(line, ref index)] = string.Empty;
                continue;
            }

            string key = line[index..equals];
            index = equals + 1;

            if (index < line.Length && line[index] == '"')
            {
                string text = Encoding.Latin1.GetString(DumpEscape.ReadQuoted(line, ref index));
                if (key == "expr")
                    expression = text;
                else
                    values[key] = text;
            }
            else
            {
                values[key] = DumpEscape.ReadWord(line, ref index);
            }
        }

        return new RelateDumpLine(id, expression, values);
    }

    /// <inheritdoc/>
    public override string ToString() => Id + (expression is null ? string.Empty : $" \"{expression}\"");
}
