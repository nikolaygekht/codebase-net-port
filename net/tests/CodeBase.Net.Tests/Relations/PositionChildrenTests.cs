using AwesomeAssertions;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Tests.Relations;

/// <summary>
/// [c]RelationNode.PositionChildren[/c]: which tables it moves, in what order, and where it stops.
/// </summary>
/// <value>
/// Every table below the node, each from its parent once that parent is positioned, children in the
/// order they were added; a child left blank leaves its children blank, unsearched (ADR-93). The
/// positions themselves are the golden layer's.
/// </value>
[Trait("Layer", "Component")]
public sealed class PositionChildrenTests
{
    [Fact]
    public void FromAChildOnlyTheTablesBelowItMove()
    {
        using var tables = new Tables(parentRecord: 1);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        child.AddChild(tables.Grand, "CH_LINK", tables.Grand.Tags["G_TEXT"]);
        tables.Relation.AddChild(tables.Sibling, "P_TEXT", tables.Sibling.Tags["S_TEXT"]);
        tables.Child.Go(4);
        tables.Sibling.Go(3);

        child.PositionChildren();

        tables.Child.RecordNumber.Should().Be(4, "the node itself is not positioned");
        tables.Grand.GetString(tables.Grand.Fields["GR_TEXT"]).Should().Be("        ", "betamax's link g3 is not in PGRAND");
        tables.Sibling.RecordNumber.Should().Be(3, "a sibling of the node is not below it");
    }

    [Fact]
    public void AFailureStopsTheWalkAndLeavesWhatItHadReached()
    {
        using var tables = new Tables(parentRecord: 2);
        tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]).MissingRecord = MissingRecordAction.Blank;
        tables.Relation.AddChild(tables.Sibling, "P_TEXT", tables.Sibling.Tags["S_TEXT"]).MissingRecord = MissingRecordAction.Terminate;
        tables.Relation.AddChild(tables.Third, "P_RECNO", childTag: null);
        tables.Third.Go(3);

        tables.Relation.Invoking(r => r.PositionChildren())
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.LookupError);

        tables.Child.Eof.Should().BeTrue("the first child was positioned, blank");
        tables.Third.RecordNumber.Should().Be(3, "the walk stopped before the third");
    }

    [Fact]
    public void ASkipMissInATreeIsALookupError()
    {
        using var tables = new Tables(parentRecord: 2);
        tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]).MissingRecord = MissingRecordAction.Skip;

        tables.Relation.Invoking(r => r.PositionChildren())
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.LookupError);
    }

    /// <summary>
    /// A child put past its end by an approximate relation is blank too, so its children are blank
    /// rather than sought by a blank key.
    /// </summary>
    [Fact]
    public void AChildApproximatelyPastItsEndLeavesItsChildrenBlank()
    {
        using var tables = new Tables(parentRecord: 3);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        child.Type = RelationType.Approximate;
        child.AddChild(tables.Grand, "CH_LINK", tables.Grand.Tags["G_TEXT"]).MissingRecord = MissingRecordAction.Terminate;

        tables.Relation.PositionChildren();

        tables.Child.Eof.Should().BeTrue();
        tables.Grand.Eof.Should().BeTrue("blank, and not looked up, so its terminate never fires");
    }

    [Fact]
    public void ABlankChildsSubtreeIsBlankAllTheWayDown()
    {
        using var tables = new Tables(parentRecord: 2);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        RelatedTable grand = child.AddChild(tables.Grand, "CH_LINK", tables.Grand.Tags["G_TEXT"]);
        grand.AddChild(tables.Sibling, "GR_TEXT", tables.Sibling.Tags["S_TEXT"]);

        tables.Relation.PositionChildren();

        tables.Child.Eof.Should().BeTrue();
        tables.Grand.Eof.Should().BeTrue();
        tables.Sibling.Eof.Should().BeTrue();
    }

    private sealed class Tables : IDisposable
    {
        public Tables(int parentRecord)
        {
            Engine = new CodeBaseEngine();
            Parent = Engine.OpenTable(Corpus.PathOf("PPARENT.DBF"));
            Child = Engine.OpenTable(Corpus.PathOf("PCHILD.DBF"));
            Grand = Engine.OpenTable(Corpus.PathOf("PGRAND.DBF"));
            Sibling = Engine.OpenTable(Corpus.PathOf("PSIB.DBF"));
            Third = Engine.OpenTable(Corpus.PathOf("PTHIRD.DBF"));
            Relation = new Relation(Parent);
            Parent.Go(parentRecord);
        }

        public CodeBaseEngine Engine { get; }

        public Table Parent { get; }

        public Table Child { get; }

        public Table Grand { get; }

        public Table Sibling { get; }

        public Table Third { get; }

        public Relation Relation { get; }

        public void Dispose() => Engine.Dispose();
    }
}
