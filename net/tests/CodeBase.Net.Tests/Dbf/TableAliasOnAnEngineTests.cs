using AwesomeAssertions;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Tests.Dbf;

/// <summary>
/// A table's alias on an engine with other tables open: the default, renaming, and the one rule
/// renaming has to keep, that no two open tables are given the same name (ADR-92).
/// </summary>
/// <value>
/// The default may collide, because two handles of one file are both named after it. That is allowed,
/// and renaming one of them is how a self-join names the other's fields.
/// </value>
[Trait("Layer", "Component")]
public sealed class TableAliasOnAnEngineTests
{
    [Fact]
    public void ATableIsNamedAfterItsFileUntilItIsRenamed()
    {
        using var engine = new CodeBaseEngine();
        Table table = engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));

        table.Alias.Should().Be("RTPARENT");

        table.Alias = "P";

        table.Alias.Should().Be("P");
    }

    [Fact]
    public void TwoHandlesOfOneFileOpenUnderTheSameDefault()
    {
        using var engine = new CodeBaseEngine();
        Table first = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        Table second = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        second.Alias.Should().Be(first.Alias);
    }

    [Fact]
    public void RenamingOneOfTwoHandlesSeparatesThem()
    {
        using var engine = new CodeBaseEngine();
        Table first = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        Table second = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        second.Alias = "C2";

        first.Alias.Should().Be("RTCHILD");
        second.Alias.Should().Be("C2");
    }

    [Fact]
    public void ANameAnotherOpenTableHasIsRefusedWhateverItsCase()
    {
        using var engine = new CodeBaseEngine();
        Table parent = engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));
        engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        parent.Invoking(t => t.Alias = "rtchild").Should().Throw<ArgumentException>();
        parent.Alias.Should().Be("RTPARENT", "a refused name leaves the old one in place");
    }

    [Fact]
    public void ATableMayTakeItsOwnNameInAnotherCase()
    {
        using var engine = new CodeBaseEngine();
        Table parent = engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));

        parent.Alias = "rtparent";

        parent.Alias.Should().Be("rtparent");
    }

    [Fact]
    public void ANameIsFreeAgainOnceTheTableHoldingItIsClosed()
    {
        using var engine = new CodeBaseEngine();
        Table parent = engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));
        Table child = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        child.Dispose();
        parent.Alias = "RTCHILD";

        parent.Alias.Should().Be("RTCHILD");
    }

    [Fact]
    public void ANameOnlyAnotherEngineUsesIsNotTaken()
    {
        using var engine = new CodeBaseEngine();
        using var elsewhere = new CodeBaseEngine();
        Table parent = engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));
        elsewhere.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        parent.Alias = "RTCHILD";

        parent.Alias.Should().Be("RTCHILD");
    }

    [Fact]
    public void AClosedTableCannotBeRenamed()
    {
        using var engine = new CodeBaseEngine();
        Table parent = engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));
        parent.Dispose();

        parent.Invoking(t => t.Alias = "P").Should().Throw<ObjectDisposedException>();
    }
}
