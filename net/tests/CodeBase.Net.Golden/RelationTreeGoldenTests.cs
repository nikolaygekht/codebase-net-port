using AwesomeAssertions;
using CodeBase.Net.Expressions;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Golden;

/// <summary>
/// The relation tree and naming another table's field, against what the reference returned for the same calls.
///
/// The oracle is RELTREE.relate.dump.txt (case [c]RELTREE[/c], step 015). Each section is asserted line
/// by line; a line where the port answers differently by decision has its own divergence test rather
/// than a skip.
/// </summary>
[Trait("Layer", "Golden")]
public sealed class RelationTreeGoldenTests
{
    private static readonly Lazy<CorpusRelateDump> Dump = new(CorpusRelateDump.Load);

    /// <summary>The [alias] rows asserted line by line; a8 is the ambiguity, which diverges.</summary>
    public static TheoryData<string> AliasRows() =>
        [.. Dump.Value.Section("alias").Select(l => l.Id).Where(id => id != "a8")];

    /// <summary>The [create] rows built on a fresh relation each, under its root.</summary>
    public static TheoryData<string> CreateRows() =>
        [.. Dump.Value.Section("create").Where(l => l["parent"] == "root" && l.Id is not ("c23.base" or "c25" or "c21")).Select(l => l.Id)];

    /// <summary>The nodes [matchlen] exercises, each by the [create] row that built it.</summary>
    public static TheoryData<string> MatchLengthNodes() =>
        [.. Dump.Value.Section("matchlen").Select(l => l.Id).Where(id => id != "root").Distinct()];

    [Fact]
    public void TheGateCoversEveryRowOfTheDump()
    {
        MatchLengthNodes().Should().HaveCount(9);
        Dump.Value.Section("defaults").Should().HaveCount(7);
        Dump.Value.Section("create").Should().HaveCount(30);
        CreateRows().Should().HaveCount(25, "c23.base, c23, c24 and c25 build one tree together, and c21 diverges by ADR-96");
        Dump.Value.Section("alias").Should().HaveCount(8);
        Dump.Value.Section("tagexpr").Should().HaveCount(2);
        Dump.Value.Section("query").Should().HaveCount(2);
        Dump.Value.Sections.Values.SelectMany(l => l).Should()
            .NotContain(l => l.ToString().Contains("PENDING"), "no row may carry an error left over from another");
    }

    /// <summary>
    /// A child is accepted or refused under the root as the reference's [c]relate4createSlave[/c]
    /// accepted or refused it: the result types of tag and parent expression must be equal, a table may
    /// be in the tree once, and a parent expression that does not parse fails with the parser's code.
    /// </summary>
    [Theory]
    [MemberData(nameof(CreateRows))]
    public void AChildIsAcceptedOrRefusedAsTheReferenceDid(string id)
    {
        RelateDumpLine row = Dump.Value.Section("create").Single(l => l.Id == id);
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);
        Table child = tables.Named(row["child"]);
        Tag? tag = row["tag"] == "none" ? null : child.Tags[row["tag"]];

        Action add = () => relation.AddChild(child, row.Expression, tag);

        ExpectAsTheReference(add, row);

        if (row.Accepted)
            ShouldMatch(relation.Children.Single(), row);
    }

    /// <summary>
    /// Asserts a child starts with the match length, type and action the reference read back for the same row.
    /// </summary>
    private static void ShouldMatch(RelatedTable added, RelateDumpLine row)
    {
        added.MatchLength.Should().Be(row.Number("matchLen"), $"{row.Id}: the longest match the reference worked out");
        added.Type.Should().Be(TypeOf(row.Number("type")));
        added.MissingRecord.Should().Be(ActionOf(row.Number("action")));
    }

    /// <summary>
    /// Divergence by decision (ADR-96): a relation by record number needs a numeric parent expression,
    /// as Visual FoxPro's does. CodeBase accepts a character one (c21); here it is refused.
    /// </summary>
    [Fact]
    public void ACharacterExpressionWithoutATagIsRefusedWhereTheReferenceAcceptedIt()
    {
        RelateDumpLine row = Dump.Value.Section("create").Single(l => l.Id == "c21");
        row.Accepted.Should().BeTrue("the reference accepted it");
        using var tables = new Tables();

        new Relation(tables.Parent).Invoking(r => r.AddChild(tables.Child, row.Expression, null))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
    }

    /// <summary>
    /// The rows that build one tree: a grandchild under a child, the child's table refused again two
    /// levels down, and a second handle on the child's file accepted beside the first.
    /// </summary>
    [Fact]
    public void ADeeperTreeIsBuiltAndRefusedAsTheReferenceDid()
    {
        IReadOnlyList<RelateDumpLine> rows = Dump.Value.Section("create");
        RelateDumpLine Row(string id) => rows.Single(l => l.Id == id);
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        Row("c23.base").Accepted.Should().BeTrue();
        RelatedTable child = relation.AddChild(tables.Child, Row("c23.base").Expression, tables.Child.Tags["C_TEXT"]);
        ShouldMatch(child, Row("c23.base"));

        Row("c23").Accepted.Should().BeTrue();
        RelatedTable grand = child.AddChild(tables.Grand, Row("c23").Expression, tables.Grand.Tags["G_TEXT"]);
        ShouldMatch(grand, Row("c23"));

        ExpectAsTheReference(() => grand.AddChild(tables.Child, Row("c24").Expression, tables.Child.Tags["C_TEXT"]), Row("c24"));

        Table second = tables.Engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        ExpectAsTheReference(() => relation.AddChild(second, Row("c25").Expression, second.Tags["C_TEXT"]), Row("c25"));
        ShouldMatch(relation.Children[^1], Row("c25"));
    }

    /// <summary>
    /// Every [c]relate4matchLen[/c] call on one node, in order, against the same calls here: the length
    /// a child starts with, what each request stores, and the refusal on a tag whose keys are not
    /// character. The setter here reads back what CodeBase's call returned.
    /// </summary>
    [Theory]
    [MemberData(nameof(MatchLengthNodes))]
    public void AMatchLengthIsStoredAsTheReferenceStoredIt(string id)
    {
        RelateDumpLine created = Dump.Value.Section("create").Single(l => l.Id == id);
        using var tables = new Tables();
        Table child = tables.Named(created["child"]);
        RelatedTable node = new Relation(tables.Parent).AddChild(
            child, created.Expression, created["tag"] == "none" ? null : child.Tags[created["tag"]]);

        node.MatchLength.Should().Be(created.Number("matchLen"), "the length a child starts with");

        foreach (RelateDumpLine call in Dump.Value.Section("matchlen").Where(l => l.Id == id))
        {
            int requested = call.Number("n");

            if (call["result"] == "refused")
            {
                int kept = node.MatchLength;
                node.Invoking(n => n.MatchLength = requested)
                    .Should().Throw<CodeBaseException>().Which.Code.Should().Be((ErrorCode)call.ErrorCode);
                node.MatchLength.Should().Be(kept, "a refused length changes nothing");
                continue;
            }

            node.MatchLength = requested;
            node.MatchLength.Should().Be(call.Number("result"), $"{id} n={requested}");
        }
    }

    /// <summary>
    /// The reference refuses a match length on the root (-930). Here the root is a
    /// [c]Relation[/c], which has no match length to set, so the call cannot be written.
    /// </summary>
    [Fact]
    public void TheRootHasNoMatchLengthWhereTheReferenceRefusedOne()
    {
        Dump.Value.Section("matchlen").Single(l => l.Id == "root").ErrorCode.Should().Be(-930);

        typeof(Relation).GetProperty("MatchLength").Should().BeNull();
        typeof(RelatedTable).GetProperty("MatchLength").Should().NotBeNull();
    }

    /// <summary>
    /// A child starts exact, blank on a miss, at its longest match, and each setting reads back what was
    /// set: the old value the reference's setter returned is what this getter answered before the set.
    /// </summary>
    [Fact]
    public void AChildsDefaultsAndSettingsAreTheReferences()
    {
        IReadOnlyList<RelateDumpLine> lines = Dump.Value.Section("defaults");
        using var tables = new Tables();
        RelatedTable node = new Relation(tables.Parent).AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        RelateDumpLine start = lines[0];
        node.Type.Should().Be(TypeOf(start.Number("type")));
        node.MissingRecord.Should().Be(ActionOf(start.Number("action")));
        node.MatchLength.Should().Be(start.Number("matchLen"));

        foreach (RelateDumpLine line in lines.Skip(1))
        {
            line.ErrorCode.Should().Be(0);

            if (line.Has("setType"))
            {
                node.Type.Should().Be(TypeOf(line.Number("old")));
                node.Type = TypeOf(line.Number("setType"));
            }
            else
            {
                node.MissingRecord.Should().Be(ActionOf(line.Number("old")));
                node.MissingRecord = ActionOf(line.Number("setAction"));
            }
        }
    }

    /// <summary>The reference's relation type constants (R4RELATE.H:22-35).</summary>
    private static RelationType TypeOf(int code) => code switch
    {
        108 => RelationType.Exact,
        109 => RelationType.Scan,
        110 => RelationType.Approximate,
        _ => throw new InvalidDataException($"{code} is no relation type."),
    };

    /// <summary>The reference's missing-record action constants (R4RELATE.H:22-35).</summary>
    private static MissingRecordAction ActionOf(int code) => code switch
    {
        105 => MissingRecordAction.Blank,
        106 => MissingRecordAction.Skip,
        107 => MissingRecordAction.Terminate,
        _ => throw new InvalidDataException($"{code} is no missing-record action."),
    };

    /// <summary>
    /// Asserts a call succeeds where the reference accepted it and fails as it failed where it did not.
    /// The reference's -930 is a caller's mistake about which table goes where, which this library
    /// raises as an [c]ArgumentException[/c]; every other code is raised as itself.
    /// </summary>
    private static void ExpectAsTheReference(Action call, RelateDumpLine row)
    {
        if (row.Accepted)
        {
            call.Should().NotThrow(row.ToString());
            return;
        }

        if (row.ErrorCode == -930)
            call.Should().Throw<ArgumentException>(row.ToString());
        else
            call.Should().Throw<CodeBaseException>(row.ToString()).Which.Code.Should().Be((ErrorCode)row.ErrorCode);
    }

    /// <summary>
    /// A name qualified by an alias resolves among every table the engine has open, as the reference's
    /// does among every open table of its [c]CODE4[/c], and an unknown or misplaced qualifier fails the
    /// way the reference's does.
    /// </summary>
    [Theory]
    [MemberData(nameof(AliasRows))]
    public void AnAliasResolvesAsTheReferenceResolvedIt(string id)
    {
        RelateDumpLine row = Dump.Value.Section("alias").Single(l => l.Id == id);
        using var tables = new Tables();

        if (!row.Accepted)
        {
            tables.Parent.Invoking(t => t.CompileExpression(row.Expression))
                .Should().Throw<CodeBaseException>().Which.Code.Should().Be((ErrorCode)row.ErrorCode);
            return;
        }

        CompiledExpression compiled = tables.Parent.CompileExpression(row.Expression);

        ((int)compiled.ResultType).Should().Be(row.Number("type"));
        compiled.Length.Should().Be(row.Number("len"));
        string.Join(",", compiled.Nodes.Select(n => n.Field).Where(f => f is not null).Select(f => tables.NameOf(f.GetValueOrDefault())))
            .Should().Be(row["fields"]);
    }

    /// <summary>
    /// Divergence by decision (ADR-89): with two handles answering to one alias the reference takes the
    /// first opened, so the answer depends on the order of opening. The port refuses the name instead.
    /// </summary>
    [Fact]
    public void AnAliasTwoOtherTablesShareIsRefusedWhereTheReferenceTookTheFirst()
    {
        RelateDumpLine row = Dump.Value.Section("alias").Single(l => l.Id == "a8");
        row["fields"].Should().Be("RTCHILD#1.CH_TEXT", "the reference took the first handle opened");

        using var tables = new Tables();
        tables.Engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        tables.Parent.Invoking(t => t.CompileExpression(row.Expression))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Info);
    }

    /// <summary>
    /// A tag's expression may not name another open table (-510), though it may qualify a field with
    /// its own table's name. The reference's rows were taken on a scratch table, which the corpus does
    /// not keep; here the table is [c]RTCHILD[/c], with [c]RTPARENT[/c] open beside it, and t2's own
    /// alias is [c]RTCHILD[/c]'s.
    /// </summary>
    [Fact]
    public void ATagExpressionNamingAnotherOpenTableIsRefusedAndOneNamingItsOwnTableIsNot()
    {
        RelateDumpLine other = Dump.Value.Section("tagexpr").Single(l => l.Id == "t1");
        RelateDumpLine own = Dump.Value.Section("tagexpr").Single(l => l.Id == "t2");
        using var tables = new Tables();

        tables.Child.Invoking(t => t.CheckTagExpression(other.Expression))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be((ErrorCode)other.ErrorCode);

        own.Accepted.Should().BeTrue();
        tables.Child.Invoking(t => t.CheckTagExpression("RTCHILD->CH_TEXT")).Should().NotThrow();
    }

    /// <summary>
    /// A query over one table refuses a filter that names another table's field (-710), as the
    /// reference's refuses one naming a table outside its relation, and accepts the table's own name.
    /// </summary>
    [Fact]
    public void AQueryNamingATableOutsideItIsRefusedAndOneNamingItsOwnTableIsNot()
    {
        RelateDumpLine outside = Dump.Value.Section("query").Single(l => l.Id == "q1");
        RelateDumpLine own = Dump.Value.Section("query").Single(l => l.Id == "q2");
        using var tables = new Tables();

        tables.Parent.Invoking(t => t.Query(outside.Expression).Count)
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be((ErrorCode)outside.ErrorCode);

        own.Accepted.Should().BeTrue();
        tables.Parent.Invoking(t => t.Query(own.Expression).Count).Should().NotThrow();
    }

    /// <summary>
    /// The three tables the dump was taken with, open in one engine as the generator had them.
    /// </summary>
    private sealed class Tables : IDisposable
    {
        public Tables()
        {
            Engine = new CodeBaseEngine();
            Parent = Engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));
            Child = Engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
            Grand = Engine.OpenTable(Corpus.PathOf("RTGRAND.DBF"));
        }

        public CodeBaseEngine Engine { get; }

        public Table Parent { get; }

        public Table Child { get; }

        public Table Grand { get; }

        /// <summary>The table a dump row names.</summary>
        public Table Named(string name) => name switch
        {
            "RTPARENT" => Parent,
            "RTCHILD#1" => Child,
            "RTGRAND" => Grand,
            _ => throw new InvalidDataException($"No table is called '{name}' in the relation dump."),
        };

        /// <summary>Names a resolved field the way the dump does, by the handle it belongs to.</summary>
        public string NameOf(FieldReference field)
        {
            string table = field.Foreign switch
            {
                null => "RTPARENT",
                IFieldOwner o when ReferenceEquals(o, Child.Owner) => "RTCHILD#1",
                IFieldOwner o when ReferenceEquals(o, Grand.Owner) => "RTGRAND",
                _ => "?",
            };

            return table + "." + field.Definition.Name;
        }

        public void Dispose() => Engine.Dispose();
    }
}
