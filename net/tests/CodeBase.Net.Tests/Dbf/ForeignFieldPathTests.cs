using System.Text;
using AwesomeAssertions;
using CodeBase.Net.Expressions;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Tests.Dbf;

/// <summary>
/// Every public path that compiles an expression, with a second table open whose fields it could now name.
/// </summary>
/// <value>
/// Until a relation positions the other table (step 016), nothing may evaluate another table's field:
/// it would be read at its offset out of this table's record, a wrong value with no exception. So a
/// query refuses one (-710), and a tag never compiles one. What must not change is everything a single
/// table did before a second was opened beside it.
/// </value>
[Trait("Layer", "Component")]
public sealed class ForeignFieldPathTests
{
    [Fact]
    public void AQueryNamingAnotherOpenTablesFieldIsRefused()
    {
        using var engine = new CodeBaseEngine();
        Table parent = engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));
        engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        parent.Invoking(t => t.Query("RTCHILD->CH_TEXT = \"alpha\"").Count)
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
    }

    [Fact]
    public void AQueryQualifyingItsOwnFieldsStillAnswersWithASecondHandleOfItsFileOpen()
    {
        using var engine = new CodeBaseEngine();
        Table first = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        first.Query("RTCHILD->CH_TEXT = \"alpha\"").Count.Should().Be(2);
    }

    /// <summary>
    /// With one handle renamed, the file's name is the other handle's alias, so it names the other
    /// handle's field, which a query over one table refuses. It does not fall back to the renamed
    /// handle by its file name.
    /// </summary>
    [Fact]
    public void AfterARenameTheFileNameNamesTheOtherHandle()
    {
        using var engine = new CodeBaseEngine();
        Table first = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        first.Alias = "C1";

        first.Invoking(t => t.Query("RTCHILD->CH_TEXT = \"alpha\"").Count)
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
        first.Query("C1->CH_TEXT = \"alpha\"").Count.Should().Be(2);
    }

    [Fact]
    public void ARenamedTableAloneStillAnswersToItsFileName()
    {
        using var engine = new CodeBaseEngine();
        Table child = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
        child.Alias = "C1";

        child.Query("RTCHILD->CH_TEXT = \"alpha\"").Count.Should().Be(2);
    }

    /// <summary>
    /// Through real tables: a field of another table is read where that table stands at each
    /// evaluation, and blank once it is past its end.
    /// </summary>
    [Fact]
    public void AnotherTablesFieldIsReadWhereThatTableStands()
    {
        using var engine = new CodeBaseEngine();
        Table parent = engine.OpenTable(Corpus.PathOf("PPARENT.DBF"));
        Table third = engine.OpenTable(Corpus.PathOf("PTHIRD.DBF"));
        var evaluator = new ExpressionEvaluator(parent.CompileExpression("PTHIRD->T_TEXT"));
        parent.Go(1);

        third.Go(2);
        Encoding.ASCII.GetString(evaluator.Evaluate(parent.EvaluationContext()).Bytes).Should().Be("delta   ");

        third.Go(3);
        Encoding.ASCII.GetString(evaluator.Evaluate(parent.EvaluationContext()).Bytes).Should().Be("beta    ");

        third.Bottom();
        third.Skip(1);
        Encoding.ASCII.GetString(evaluator.Evaluate(parent.EvaluationContext()).Bytes).Should().Be("        ");
    }

    [Fact]
    public void ReadingAClosedTablesFieldIsRefused()
    {
        using var engine = new CodeBaseEngine();
        Table parent = engine.OpenTable(Corpus.PathOf("PPARENT.DBF"));
        Table third = engine.OpenTable(Corpus.PathOf("PTHIRD.DBF"));
        var evaluator = new ExpressionEvaluator(parent.CompileExpression("PTHIRD->T_TEXT"));
        third.Dispose();

        evaluator.Invoking(e => e.Evaluate(parent.EvaluationContext())).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void TagsAreSelectedAndSoughtAsBeforeWithAnotherTableOpen()
    {
        using var engine = new CodeBaseEngine();
        engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));
        Table child = engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));

        foreach (Tag tag in child.Tags)
        {
            child.SelectTag(tag);
            child.Top().Should().Be(GoResult.Ok, tag.Name);
        }

        child.SelectTag(child.Tags["C_TEXT"]);
        child.Seek("delta").Should().Be(GoResult.Ok);
    }
}
