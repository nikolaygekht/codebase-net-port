using AwesomeAssertions;
using CodeBase.Net.Dbf;
using CodeBase.Net.Expressions;
using CodeBase.Net.Relations;
using Xunit;

namespace CodeBase.Net.Tests.Relations;

/// <summary>
/// The match length: how many bytes of the parent expression's key a child's seek compares, at most.
/// </summary>
/// <value>
/// specs/RELATIONS.md section 2.4. The base is the parent expression's key length, one byte longer
/// where the parent cannot be null and the tag's keys can (the seek key gains the 0x80 marker), cut to
/// the tag's key length; without a tag it is the expression's key length. A length asked for is cut to
/// the base, refused on a tag whose keys are not character, and 0 or less asks for the base again.
/// The corpus's [c]RELTREE[/c] rows witness the same arithmetic on real tags.
/// </value>
[Trait("Layer", "Unit")]
public sealed class RelationRulesTests
{
    private static readonly Fields Metadata = new();

    [Fact]
    public void WithoutATagTheBaseIsTheExpressionsKeyLength()
    {
        RelationRules.BaseMatchLength(Compile("TEXT10"), tag: null).Should().Be(10);
        RelationRules.BaseMatchLength(Compile("INT"), tag: null).Should().Be(4);
    }

    [Fact]
    public void AnExpressionLongerThanTheKeyIsCutToTheKey() =>
        RelationRules.BaseMatchLength(Compile("TEXT14"), Tag("TEXT10", keyLength: 10)).Should().Be(10);

    [Fact]
    public void AnExpressionShorterThanTheKeyKeepsItsOwnLength() =>
        RelationRules.BaseMatchLength(Compile("TEXT4"), Tag("TEXT10", keyLength: 10)).Should().Be(4);

    [Fact]
    public void ANonNullParentAgainstANullableTagGainsTheMarkerByte() =>
        RelationRules.BaseMatchLength(Compile("TEXT10"), Tag("NTEXT8", keyLength: 9, canBeAbsent: true)).Should().Be(9);

    [Fact]
    public void ANonNullParentAgainstALongerNullableTagGainsTheMarkerByteUncut() =>
        RelationRules.BaseMatchLength(Compile("TEXT4"), Tag("NTEXT8", keyLength: 9, canBeAbsent: true)).Should().Be(5);

    [Fact]
    public void ANullableParentAlreadyCarriesTheMarkerAndGainsNothing() =>
        RelationRules.BaseMatchLength(Compile("NTEXT8"), Tag("NTEXT8", keyLength: 9, canBeAbsent: true)).Should().Be(9);

    [Fact]
    public void ANullableParentAgainstANonNullTagKeepsItsMarker() =>
        RelationRules.BaseMatchLength(Compile("NTEXT8"), Tag("TEXT10", keyLength: 10)).Should().Be(9);

    /// <summary>
    /// A candidate tag over a nullable field reserves no null byte, so it is a tag whose keys cannot
    /// be absent, and the parent gains nothing (E4EXPR.C:894-899).
    /// </summary>
    [Fact]
    public void ATagWhoseKeysCannotBeAbsentAddsNoMarker() =>
        RelationRules.BaseMatchLength(Compile("TEXT4"), Tag("NTEXT8", keyLength: 8, canBeAbsent: false)).Should().Be(4);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ZeroOrLessAsksForTheBase(int requested) =>
        RelationRules.MatchLength(requested, baseLength: 9, Tag("TEXT10", keyLength: 10)).Should().Be(9);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(9, 9)]
    [InlineData(10, 9)]
    [InlineData(50, 9)]
    public void ALengthAskedForIsCutToTheBase(int requested, int stored) =>
        RelationRules.MatchLength(requested, baseLength: 9, Tag("TEXT10", keyLength: 10)).Should().Be(stored);

    [Fact]
    public void WithoutATagALengthAskedForIsCutToTheBaseToo() =>
        RelationRules.MatchLength(50, baseLength: 4, tag: null).Should().Be(4);

    [Theory]
    [InlineData("NUM")]
    [InlineData("INT")]
    public void ALengthAskedForOnATagWhoseKeysAreNotCharacterIsRefused(string field)
    {
        Action act = () => RelationRules.MatchLength(3, baseLength: 8, Tag(field, keyLength: 8));

        act.Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
    }

    [Fact]
    public void TheBaseIsAvailableOnATagWhoseKeysAreNotCharacter() =>
        RelationRules.MatchLength(0, baseLength: 8, Tag("NUM", keyLength: 8)).Should().Be(8);

    private static CompiledExpression Compile(string text) =>
        TypeResolver.Resolve(ExpressionParser.Parse(text, Metadata));

    private static TagKeyShape Tag(string expression, int keyLength, bool canBeAbsent = false) =>
        new(Compile(expression), keyLength, canBeAbsent);

    private sealed class Fields : IFieldMetadata
    {
        private static readonly FieldDefinition[] All =
        [
            new("TEXT4", 'C', 'C', 4, 0, 1, false, false, false, false, null),
            new("TEXT10", 'C', 'C', 10, 0, 5, false, false, false, false, null),
            new("TEXT14", 'C', 'C', 14, 0, 15, false, false, false, false, null),
            new("NTEXT8", 'C', 'C', 8, 0, 29, false, false, false, false, 0),
            new("NUM", 'N', 'N', 6, 2, 37, false, false, false, false, null),
            new("INT", 'I', 'I', 4, 0, 43, false, false, false, false, null),
        ];

        public bool LongFieldNames => false;

        public FieldReference? Find(string? alias, string name)
        {
            for (int index = 0; index < All.Length; index++)
            {
                if (string.Equals(All[index].Name, name, StringComparison.OrdinalIgnoreCase))
                    return new FieldReference(index + 1, All[index]);
            }

            return null;
        }
    }
}
