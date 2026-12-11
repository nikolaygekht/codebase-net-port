using AwesomeAssertions;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Tests.Relations;

/// <summary>
/// A child's three settings: how it is related, what happens when its record is missing, and how much of the key is compared.
/// </summary>
/// <value>
/// The defaults are CodeBase's: exact, a missing record leaves the child blank, and the longest match
/// length the expression and the tag allow (specs/RELATIONS.md section 2.3). Scanning needs a tag, which
/// CodeBase does not check and crashes without (ADR-92).
/// </value>
[Trait("Layer", "Component")]
public sealed class RelatedTableSettingsTests
{
    [Fact]
    public void AChildStartsExactBlankAndAtTheLongestMatch()
    {
        using var tables = new Tables();

        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        child.Type.Should().Be(RelationType.Exact);
        child.MissingRecord.Should().Be(MissingRecordAction.Blank);
        child.MatchLength.Should().Be(10);
    }

    [Fact]
    public void EachTypeAndActionCanBeSetAndReadBack()
    {
        using var tables = new Tables();
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        foreach (RelationType type in Enum.GetValues<RelationType>())
        {
            child.Type = type;
            child.Type.Should().Be(type);
        }

        foreach (MissingRecordAction action in Enum.GetValues<MissingRecordAction>())
        {
            child.MissingRecord = action;
            child.MissingRecord.Should().Be(action);
        }
    }

    [Fact]
    public void ScanningWithoutATagIsRefusedAndTheTypeIsLeftAlone()
    {
        using var tables = new Tables();
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_INT", childTag: null);

        child.Invoking(c => c.Type = RelationType.Scan)
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
        child.Type.Should().Be(RelationType.Exact);
    }

    [Fact]
    public void WithoutATagApproximateIsAllowed()
    {
        using var tables = new Tables();
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_INT", childTag: null);

        child.Type = RelationType.Approximate;

        child.Type.Should().Be(RelationType.Approximate);
    }

    [Fact]
    public void AValueOutsideTheEnumIsRefused()
    {
        using var tables = new Tables();
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        child.Invoking(c => c.Type = (RelationType)99).Should().Throw<ArgumentOutOfRangeException>();
        child.Invoking(c => c.MissingRecord = (MissingRecordAction)99).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AMatchLengthIsStoredCutToTheLongestAndZeroRestoresTheLongest()
    {
        using var tables = new Tables();
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_TEXT", tables.Child.Tags["C_TEXT"]);

        child.MatchLength = 3;
        child.MatchLength.Should().Be(3);

        child.MatchLength = 50;
        child.MatchLength.Should().Be(10);

        child.MatchLength = 3;
        child.MatchLength = 0;
        child.MatchLength.Should().Be(10);
    }

    [Fact]
    public void AMatchLengthOnANumericTagIsRefusedAndTheOldOneKept()
    {
        using var tables = new Tables();
        RelatedTable child = tables.Relation.AddChild(tables.Child, "P_NUM", tables.Child.Tags["C_NUM"]);

        child.Invoking(c => c.MatchLength = 3)
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
        child.MatchLength.Should().Be(8);
    }

    /// <summary>
    /// A candidate tag over a nullable field reserves no null byte (its key length is 8, not 9), so a
    /// short parent gains no marker against it. The corpus's c7 row cannot show this, because there
    /// the key's length cuts the result either way; a four-character parent can.
    /// </summary>
    [Fact]
    public void ACandidateTagOverANullableFieldAddsNoMarkerByte()
    {
        using var tables = new Tables();
        tables.Child.Tags["C_CAND"].KeyLength.Should().Be(8, "a candidate tag reserves no null byte");

        RelatedTable candidate = tables.Relation.AddChild(tables.Child, "P_SHORT", tables.Child.Tags["C_CAND"]);

        candidate.MatchLength.Should().Be(4);
    }

    /// <summary>The same parent against the plain tag over the same nullable field does gain it.</summary>
    [Fact]
    public void APlainTagOverANullableFieldAddsTheMarkerByte()
    {
        using var tables = new Tables();

        RelatedTable plain = tables.Relation.AddChild(tables.Child, "P_SHORT", tables.Child.Tags["C_NTEXT"]);

        plain.MatchLength.Should().Be(5);
    }

    private sealed class Tables : IDisposable
    {
        public Tables()
        {
            Engine = new CodeBaseEngine();
            Parent = Engine.OpenTable(Corpus.PathOf("RTPARENT.DBF"));
            Child = Engine.OpenTable(Corpus.PathOf("RTCHILD.DBF"));
            Relation = new Relation(Parent);
        }

        public CodeBaseEngine Engine { get; }

        public Table Parent { get; }

        public Table Child { get; }

        public Relation Relation { get; }

        public void Dispose() => Engine.Dispose();
    }
}
