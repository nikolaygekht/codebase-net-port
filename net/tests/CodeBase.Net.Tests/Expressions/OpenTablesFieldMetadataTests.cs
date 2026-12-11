using AwesomeAssertions;
using CodeBase.Net.Dbf;
using CodeBase.Net.Expressions;
using Xunit;

namespace CodeBase.Net.Tests.Expressions;

/// <summary>
/// How a qualified name resolves among the tables an engine has open.
/// </summary>
/// <value>
/// The order is the design's (015 DESIGN.md, Decisions 2): the compiling table's own alias, then the
/// other tables' aliases, then the compiling table's file name, last. Two other tables answering to
/// one alias are refused (ADR-89), and in a tag's expression another table is refused outright (-510).
/// </value>
[Trait("Layer", "Unit")]
public sealed class OpenTablesFieldMetadataTests
{
    private static readonly FieldDefinition Name = new("NAME", 'C', 'C', 10, 0, 1, false, false, false, false, null);
    private static readonly FieldDefinition City = new("CITY", 'C', 'C', 12, 0, 11, false, false, false, false, null);
    private static readonly FieldDefinition LongName =
        new("CUSTOMER_NAME", 'C', 'C', 10, 0, 1, false, false, false, false, null);

    [Fact]
    public void AnUnqualifiedNameIsAFieldOfTheCompilingTable()
    {
        FieldReference field = Resolve(Own(), "NAME");

        field.Foreign.Should().BeNull();
    }

    [Fact]
    public void AnotherTablesAliasReachesItsFieldAndSaysWhoseItIs()
    {
        var other = new Owner("ORD");

        FieldReference field = Resolve(Own(others: [Other(other, "ORD", City)]), "ORD->CITY");

        field.Foreign.Should().BeSameAs(other);
        field.Definition.Should().BeSameAs(City);
    }

    /// <summary>
    /// A foreign field's number is its position in its own table, which is what a field reference
    /// promises, not its position in the compiling table.
    /// </summary>
    [Fact]
    public void AnotherTablesFieldIsNumberedByItsPlaceInThatTable()
    {
        var other = new Owner("ORD");

        FieldReference field = Resolve(Own(others: [new OpenTableFields(other, "ORD", [LongName, City], false)]), "ORD->CITY");

        field.Number.Should().Be(2);
    }

    [Fact]
    public void TheDottedQualifierWorksAsTheArrowDoesInAnyCase()
    {
        var other = new Owner("ORD");

        Resolve(Own(others: [Other(other, "ORD", City)]), "ord.city").Foreign.Should().BeSameAs(other);
    }

    [Fact]
    public void TheOwnAliasMeansTheCompilingTableEvenWhenAnotherTableAnswersToItToo()
    {
        // Two handles of one file: both default to the file's name (ADR-92).
        Resolve(Own(others: [Other(new Owner("EMP"), "EMP", Name)]), "EMP->NAME").Foreign.Should().BeNull();
    }

    [Fact]
    public void AnAliasTwoOtherTablesShareIsRefusedAsAmbiguous()
    {
        IFieldMetadata metadata = Own(others: [Other(new Owner("C"), "C", City), Other(new Owner("C"), "c", City)]);

        FluentActions.Invoking(() => Resolve(metadata, "C->CITY"))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Info);
    }

    [Fact]
    public void ARenamedTableStillAnswersToItsFileName()
    {
        Resolve(Own(alias: "E", stem: "EMP"), "EMP->NAME").Foreign.Should().BeNull();
    }

    /// <summary>
    /// The self-join case the design was corrected for: with the parent handle renamed, the file's
    /// name belongs to the child, whose alias it is, and must not reach the parent by its file name.
    /// </summary>
    [Fact]
    public void TheFileNameAnswersOnlyWhereNoAliasMatched()
    {
        var child = new Owner("EMP");

        Resolve(Own(alias: "E", stem: "EMP", others: [Other(child, "EMP", Name)]), "EMP->NAME")
            .Foreign.Should().BeSameAs(child);
    }

    [Fact]
    public void AnUnknownAliasFindsNothing()
    {
        FluentActions.Invoking(() => Resolve(Own(), "NOSUCH->NAME"))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.FieldName);
    }

    [Fact]
    public void AFieldTheOtherTableDoesNotHaveIsNotFound()
    {
        FluentActions.Invoking(() => Resolve(Own(others: [Other(new Owner("ORD"), "ORD", City)]), "ORD->NAME"))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.FieldName);
    }

    [Fact]
    public void InATagAnotherOpenTableIsRefused()
    {
        IFieldMetadata metadata = Own(others: [Other(new Owner("ORD"), "ORD", City)], inTag: true);

        FluentActions.Invoking(() => Resolve(metadata, "ORD->CITY"))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.TagExpression);
    }

    [Fact]
    public void InATagTheOwnAliasIsAllowed()
    {
        IFieldMetadata metadata = Own(others: [Other(new Owner("ORD"), "ORD", City)], inTag: true);

        Resolve(metadata, "EMP->NAME").Foreign.Should().BeNull();
    }

    /// <summary>
    /// A tag belongs to its file, so in a tag's expression the file's own name means the table even
    /// where another handle on the same file answers to it as its alias: a self-join whose child was
    /// renamed must still be able to use the tags its file carries.
    /// </summary>
    [Fact]
    public void InATagTheOwnFileNameMeansTheTableEvenWhereAnotherHandleHasItAsItsAlias()
    {
        IFieldMetadata metadata = Own(alias: "E2", stem: "EMP", others: [Other(new Owner("EMP"), "EMP", Name)], inTag: true);

        Resolve(metadata, "EMP->NAME").Foreign.Should().BeNull();
    }

    /// <summary>
    /// The long-name rule belongs to the table the name is looked up in (e4parse.c:2404-2417): a table
    /// that stores long names lets another table's expression reach one of them.
    /// </summary>
    [Fact]
    public void ALongFieldNameIsAllowedAfterTheAliasOfATableThatStoresThem()
    {
        var other = new Owner("LNG");

        Resolve(Own(others: [Other(other, "LNG", LongName, longFieldNames: true)]), "LNG->CUSTOMER_NAME")
            .Foreign.Should().BeSameAs(other);
    }

    [Fact]
    public void ALongFieldNameIsRefusedAfterTheAliasOfATableThatDoesNot()
    {
        FluentActions.Invoking(() => Resolve(Own(others: [Other(new Owner("ORD"), "ORD", LongName)]), "ORD->CUSTOMER_NAME"))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.UnrecognizedValue);
    }

    private static OpenTablesFieldMetadata Own(
        string alias = "EMP",
        string stem = "EMP",
        IReadOnlyList<OpenTableFields>? others = null,
        bool inTag = false) =>
        new([Name, City], alias, stem, longFieldNames: false, others ?? [], inTag);

    private static OpenTableFields Other(IFieldOwner owner, string alias, FieldDefinition field, bool longFieldNames = false) =>
        new(owner, alias, [field], longFieldNames);

    private static FieldReference Resolve(IFieldMetadata metadata, string text)
    {
        OpenTablesFieldMetadata open = (OpenTablesFieldMetadata)metadata;
        ParsedExpression parsed = ExpressionParser.Parse(text, metadata, open.Aliases);

        return parsed.Nodes.Select(n => n.Field).Single(f => f is not null).GetValueOrDefault();
    }

    private sealed class Owner(string alias) : IFieldOwner
    {
        public string Alias => alias;

        public EvaluationContext ReadingContext() => throw new NotSupportedException("Resolving a name reads no record.");
    }
}
