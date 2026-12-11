using AwesomeAssertions;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Tests.Relations;

/// <summary>
/// [c]RelatedTable.Position[/c]: what it leaves on the child after a hit and after each kind of miss.
/// </summary>
/// <value>
/// The positions themselves are the golden layer's, against the reference. What is pinned here is the
/// state a call leaves that no dump line records: no running search, the tag selected even on a miss,
/// the child's own children untouched, and the failures a caller meets.
/// </value>
[Trait("Layer", "Component")]
public sealed class PositionTests
{
    [Fact]
    public void AHitPutsTheChildOnTheRecordAndSelectsTheRelationsTag()
    {
        using var tables = new Tables(parentRecord: 1);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        child.Position();

        tables.Child.RecordNumber.Should().Be(2);
        tables.Child.SelectedTag.Should().BeSameAs(tables.Child.Tags["C_TEXT"]);
    }

    [Fact]
    public void APositionLeavesNoSearchForSeekNextToContinue()
    {
        using var tables = new Tables(parentRecord: 1);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        child.Position();

        tables.Child.Invoking(t => t.SeekNext()).Should().Throw<CodeBaseException>();
    }

    [Fact]
    public void AMissUnderBlankLeavesTheChildBlankPastItsEnd()
    {
        using var tables = new Tables(parentRecord: 2);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        child.Position();

        tables.Child.Eof.Should().BeTrue();
        tables.Child.RecordNumber.Should().Be(tables.Child.RecordCount + 1);
        tables.Child.GetString(tables.Child.Fields["CH_TEXT"]).Should().Be("        ");
    }

    [Fact]
    public void AMissUnderSkipIsRelateAndLeavesTheChildWhereItWasWithTheTagSelected()
    {
        using var tables = new Tables(parentRecord: 2);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        child.MissingRecord = MissingRecordAction.Skip;
        tables.Child.Go(4);

        child.Invoking(c => c.Position()).Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);

        tables.Child.RecordNumber.Should().Be(4);
        tables.Child.SelectedTag.Should().BeSameAs(tables.Child.Tags["C_TEXT"]);
    }

    [Fact]
    public void AMissUnderTerminateIsALookupError()
    {
        using var tables = new Tables(parentRecord: 2);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        child.MissingRecord = MissingRecordAction.Terminate;

        child.Invoking(c => c.Position()).Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.LookupError);
    }

    [Fact]
    public void ARelationByRecordNumberSelectsNoTag()
    {
        using var tables = new Tables(parentRecord: 1);
        tables.Child.SelectTag(tables.Child.Tags["C_TEXT"]);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_RECNO", childTag: null);

        child.Position();

        tables.Child.RecordNumber.Should().Be(2);
        tables.Child.SelectedTag.Should().BeNull();
    }

    [Fact]
    public void AnExactRelationByRecordNumberPastTheEndIsAMiss()
    {
        using var tables = new Tables(parentRecord: 3);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_RECNO", childTag: null);
        child.MissingRecord = MissingRecordAction.Terminate;

        child.Invoking(c => c.Position()).Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.LookupError);
    }

    [Fact]
    public void AnApproximateRelationByRecordNumberPastTheEndIsNotAMiss()
    {
        using var tables = new Tables(parentRecord: 3);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_RECNO", childTag: null);
        child.Type = RelationType.Approximate;
        child.MissingRecord = MissingRecordAction.Terminate;

        child.Position();

        tables.Child.Eof.Should().BeTrue();
    }

    [Fact]
    public void PositioningAChildLeavesItsOwnChildrenAlone()
    {
        using var tables = new Tables(parentRecord: 1);
        Table grand = tables.Engine.OpenTable(Corpus.PathOf("PGRAND.DBF"));
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        child.AddChild(grand, "CH_LINK", grand.Tags["G_TEXT"]);
        grand.Go(4);

        child.Position();

        grand.RecordNumber.Should().Be(4);
        grand.SelectedTag.Should().BeNull();
    }

    [Fact]
    public void AClosedChildIsRefused()
    {
        using var tables = new Tables(parentRecord: 1);
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        tables.Child.Dispose();

        child.Invoking(c => c.Position()).Should().Throw<ObjectDisposedException>();
    }

    private sealed class Tables : IDisposable
    {
        public Tables(int parentRecord)
        {
            Engine = new CodeBaseEngine();
            Parent = Engine.OpenTable(Corpus.PathOf("PPARENT.DBF"));
            Child = Engine.OpenTable(Corpus.PathOf("PCHILD.DBF"));
            Relation = new Relation(Parent);
            Parent.Go(parentRecord);
        }

        public CodeBaseEngine Engine { get; }

        public Table Parent { get; }

        public Table Child { get; }

        public Relation Relation { get; }

        public void Dispose() => Engine.Dispose();
    }
}
