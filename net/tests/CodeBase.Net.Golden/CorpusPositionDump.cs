using System.Text;
using CodeBase.Net.TestUtils;

namespace CodeBase.Net.Golden;

/// <summary>
/// The child-positioning dump, RELPOS.relate.dump.txt: the relations it was taken with, and its key, doOne and doAll lines.
///
/// Format: net/corpus/README.md, "The child-positioning dump". A relation's line starts with its id
/// ([c]r1[/c]); every other line starts with its section ([c][key][/c], [c][doone][/c],
/// [c][doall][/c]) and then a row id.
/// </summary>
internal sealed class CorpusPositionDump
{
    private CorpusPositionDump(
        IReadOnlyList<RelateDumpLine> relations,
        IReadOnlyList<RelateDumpLine> keys,
        IReadOnlyList<RelateDumpLine> doOne,
        IReadOnlyList<RelateDumpLine> doAll)
    {
        Relations = relations;
        Keys = keys;
        DoOne = doOne;
        DoAll = doAll;
    }

    /// <summary>Gets the relations, one line each: expression, tag, type, action, and how creating it went.</summary>
    public IReadOnlyList<RelateDumpLine> Relations { get; }

    /// <summary>Gets the [key] lines.</summary>
    public IReadOnlyList<RelateDumpLine> Keys { get; }

    /// <summary>Gets the [doone] lines.</summary>
    public IReadOnlyList<RelateDumpLine> DoOne { get; }

    /// <summary>Gets the [doall] lines.</summary>
    public IReadOnlyList<RelateDumpLine> DoAll { get; }

    /// <summary>Gets the relation a row id belongs to: [c]r20[/c] for [c]r20.p1.third2[/c].</summary>
    /// <param name="rowId">The row id.</param>
    /// <returns>The relation's line.</returns>
    public RelateDumpLine RelationOf(string rowId) => Relations.Single(r => r.Id == rowId.Split('.')[0]);

    /// <summary>Loads the dump from the corpus.</summary>
    /// <returns>The dump.</returns>
    public static CorpusPositionDump Load()
    {
        List<RelateDumpLine> relations = [], keys = [], doOne = [], doAll = [];

        foreach (string line in File.ReadAllLines(Corpus.PathOf("RELPOS.relate.dump.txt"), Encoding.Latin1))
        {
            if (line.Length == 0 || line[0] == '#')
                continue;

            if (line.StartsWith("[key] ", StringComparison.Ordinal))
                keys.Add(RelateDumpLine.Parse(line["[key] ".Length..]));
            else if (line.StartsWith("[doone] ", StringComparison.Ordinal))
                doOne.Add(RelateDumpLine.Parse(line["[doone] ".Length..]));
            else if (line.StartsWith("[doall] ", StringComparison.Ordinal))
                doAll.Add(RelateDumpLine.Parse(line["[doall] ".Length..]));
            else
                relations.Add(RelateDumpLine.Parse(line));
        }

        return new CorpusPositionDump(relations, keys, doOne, doAll);
    }
}
