using AwesomeAssertions;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Tests.Relations;

/// <summary>
/// Building a relation tree: what a child is added under, in what order, and every refusal of a child.
/// </summary>
/// <value>
/// The tree's shape and refusals follow the reference's [c]relate4createSlave[/c]
/// (specs/RELATIONS.md section 2.2): a table may be in a tree once, the root included, and a child's
/// tag must produce keys of the type its parent expression produces. Three refusals have no
/// counterpart there, because the reference cannot be asked: a tag of another table, a child of
/// another engine, and a null.
/// </value>
[Trait("Layer", "Component")]
public sealed class RelationTreeTests
{
    [Fact]
    public void ANewRelationIsItsParentTableWithNoChildren()
    {
        using var tables = new Tables();

        var relation = new Relation(tables.Parent);

        relation.Table.Should().BeSameAs(tables.Parent);
        relation.Children.Should().BeEmpty();
    }

    [Fact]
    public void ChildrenKeepTheOrderTheyWereAddedIn()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        RelatedTable first = relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        RelatedTable second = relation.AddChild(tables.Grand, "P_TEXT", tables.Grand.Tags["G_TEXT"]);

        relation.Children.Should().Equal(first, second);
    }

    [Fact]
    public void AChildKnowsItsTableItsParentItsRelationItsExpressionAndItsTag()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);
        Tag tag = tables.Child.Tags["C_TEXT"];

        RelatedTable child = relation.AddChild(tables.Child, "P_TEXT", tag);

        child.Table.Should().BeSameAs(tables.Child);
        child.Parent.Should().BeSameAs(relation);
        child.Relation.Should().BeSameAs(relation);
        child.ParentExpression.Should().Be("P_TEXT");
        child.ChildTag.Should().BeSameAs(tag);
        child.Children.Should().BeEmpty();
    }

    [Fact]
    public void AGrandchildHangsUnderItsChildAndBelongsToTheSameRelation()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);
        RelatedTable child = relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        RelatedTable grand = child.AddChild(tables.Grand, "CH_TEXT", tables.Grand.Tags["G_TEXT"]);

        grand.Parent.Should().BeSameAs(child);
        grand.Relation.Should().BeSameAs(relation);
        child.Children.Should().Equal(grand);
        relation.Children.Should().Equal(child);
    }

    [Theory]
    [InlineData("P_INT")]
    [InlineData("P_NUM")]
    [InlineData("P_NUM * 2")]
    public void AChildWithoutATagIsRelatedByRecordNumberThroughANumber(string expression)
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        RelatedTable child = relation.AddChild(tables.Child, expression, childTag: null);

        child.ChildTag.Should().BeNull();
    }

    /// <summary>
    /// A record number is a number. Visual FoxPro refuses a character expression into a table with no
    /// index (error 26), and so does this library, whatever the text holds (ADR-96).
    /// </summary>
    [Theory]
    [InlineData("P_TEXT")]
    [InlineData("P_DATE")]
    [InlineData("P_INT = 1")]
    public void AChildWithoutATagRefusesAParentExpressionThatIsNotANumber(string expression)
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        relation.Invoking(r => r.AddChild(tables.Child, expression, childTag: null))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
        relation.Children.Should().BeEmpty();
    }

    [Fact]
    public void TheRootCannotBeItsOwnChild()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        relation.Invoking(r => r.AddChild(tables.Parent, "P_TEXT", null)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ATableAlreadyDeeperInTheTreeIsRefusedAndTheTreeIsLeftAsItWas()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);
        RelatedTable child = relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        RelatedTable grand = child.AddChild(tables.Grand, "CH_TEXT", tables.Grand.Tags["G_TEXT"]);

        grand.Invoking(g => g.AddChild(tables.Child, "GR_TEXT", tables.Child.Tags["C_TEXT"]))
            .Should().Throw<ArgumentException>();
        grand.Children.Should().BeEmpty();
    }

    /// <summary>
    /// The whole tree is searched, not the level the child is added at: a grandchild's table is refused
    /// as a child of the root too.
    /// </summary>
    [Fact]
    public void ATableTwoLevelsDownIsRefusedUnderTheRoot()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);
        RelatedTable child = relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);
        child.AddChild(tables.Grand, "CH_TEXT", tables.Grand.Tags["G_TEXT"]);

        relation.Invoking(r => r.AddChild(tables.Grand, "P_TEXT", tables.Grand.Tags["G_TEXT"]))
            .Should().Throw<ArgumentException>();
        relation.Children.Should().Equal(child);
    }

    /// <summary>
    /// A self-join: a second handle on the same file is another table, so it may join the tree.
    /// </summary>
    [Fact]
    public void ASecondHandleOnAFileInTheTreeIsAnotherTable()
    {
        using var tables = new Tables();
        Table again = tables.Engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        var relation = new Relation(tables.Parent);
        relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        RelatedTable second = relation.AddChild(again, "P_TEXT", again.Tags["C_TEXT"]);

        second.Table.Should().BeSameAs(again);
    }

    [Fact]
    public void ATagOfAnotherTableIsRefused()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        relation.Invoking(r => r.AddChild(tables.Child, "P_TEXT", tables.Grand.Tags["G_TEXT"]))
            .Should().Throw<ArgumentException>();
        relation.Children.Should().BeEmpty();
    }

    /// <summary>
    /// A tag is a handle's, not a file's: the same tag of a second handle on the child's file has the
    /// child's tag's name, and is still not the child's.
    /// </summary>
    [Fact]
    public void TheSameNamedTagOfAnotherHandleOnTheChildsFileIsRefused()
    {
        using var tables = new Tables();
        Table again = tables.Engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        var relation = new Relation(tables.Parent);

        relation.Invoking(r => r.AddChild(tables.Child, "P_TEXT", again.Tags["C_TEXT"]))
            .Should().Throw<ArgumentException>();
        relation.Children.Should().BeEmpty();
    }

    [Fact]
    public void AChildOpenInAnotherEngineIsRefused()
    {
        using var tables = new Tables();
        using var elsewhere = new CodeBaseEngine();
        Table stranger = elsewhere.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        var relation = new Relation(tables.Parent);

        relation.Invoking(r => r.AddChild(stranger, "P_TEXT", stranger.Tags["C_TEXT"]))
            .Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AParentExpressionThatDoesNotParseIsRefusedWithTheParsersCode()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        relation.Invoking(r => r.AddChild(tables.Child, "NOSUCH", tables.Child.Tags["C_TEXT"]))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.FieldName);
        relation.Children.Should().BeEmpty();
    }

    [Fact]
    public void ATagWhoseKeysAreOfAnotherTypeIsRefused()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        relation.Invoking(r => r.AddChild(tables.Child, "VAL(P_TEXT)", tables.Child.Tags["C_NUM"]))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
        relation.Children.Should().BeEmpty();
    }

    /// <summary>
    /// The parent expression is the parent's, so it is the parent's fields it names, and a grandchild's
    /// expression is over the child.
    /// </summary>
    [Fact]
    public void AParentExpressionIsCompiledOverTheParentNotTheChild()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);

        relation.Invoking(r => r.AddChild(tables.Child, "CH_TEXT", tables.Child.Tags["C_TEXT"]))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.FieldName);
    }

    [Fact]
    public void AClosedChildIsRefused()
    {
        using var tables = new Tables();
        var relation = new Relation(tables.Parent);
        Tag tag = tables.Child.Tags["C_TEXT"];
        tables.Child.Dispose();

        relation.Invoking(r => r.AddChild(tables.Child, "P_TEXT", tag)).Should().Throw<ObjectDisposedException>();
    }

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

        public void Dispose() => Engine.Dispose();
    }
}
