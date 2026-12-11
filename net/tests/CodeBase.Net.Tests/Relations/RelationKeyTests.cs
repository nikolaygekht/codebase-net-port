using AwesomeAssertions;
using CodeBase.Net.Cdx;
using CodeBase.Net.Expressions;
using CodeBase.Net.Relations;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Tests.Relations;

/// <summary>
/// The search a child is sought with, built from the key of the parent's value: the null-marker reconcile, then the cut.
/// </summary>
/// <value>
/// specs/RELATIONS.md section 3.1. Each expectation is stated against the key before the reconcile,
/// so these hold the reconcile and the cut to their rules; the golden layer holds that key to
/// [c]expr4key[/c]'s own bytes. Real tags of [c]PCHILD[/c], real expressions over [c]PPARENT[/c].
/// </value>
[Trait("Layer", "Component")]
public sealed class RelationKeyTests
{
    [Fact]
    public void AParentThatCannotBeNullGainsTheMarkerAgainstANullableTag()
    {
        using var tables = new Tables(parentRecord: 1);
        (byte[] keyed, KeySearch search) = tables.Build("P_TEXT", "C_NTEXT", matchLength: 9);

        search.Matches([0x80, .. keyed]).Should().BeTrue("the marker is put ahead of the key");
        search.Matches(keyed).Should().BeFalse();
    }

    [Fact]
    public void ANullableParentWithAValueLosesItsMarkerAgainstATagThatCannotBeNull()
    {
        using var tables = new Tables(parentRecord: 1);
        (byte[] keyed, KeySearch search) = tables.Build("P_NTEXT", "C_TEXT", matchLength: 8);

        keyed[0].Should().Be(0x80);
        search.Matches(keyed[1..]).Should().BeTrue("the value without its marker is sought");
        search.Matches(keyed[..8]).Should().BeFalse("the marker is not");
    }

    [Fact]
    public void ANullParentAgainstATagThatCannotBeNullSeeksZerosOneByteShort()
    {
        using var tables = new Tables(parentRecord: 6);
        (byte[] keyed, KeySearch search) = tables.Build("P_NTEXT", "C_TEXT", matchLength: 8);

        keyed.Should().HaveCount(9).And.OnlyContain(b => b == 0, "a null value keys as zeros, marker included");
        search.Matches(new byte[8]).Should().BeTrue("the eight bytes left after the marker's are zeros");
        search.Matches([0, 0, 0, 0, 0, 0, 0, 1]).Should().BeFalse("all eight are compared");
    }

    [Fact]
    public void BothNullableKeepsTheKeyAsItIs()
    {
        using var tables = new Tables(parentRecord: 1);
        (byte[] keyed, KeySearch search) = tables.Build("P_NTEXT", "C_NTEXT", matchLength: 9);

        search.Matches(keyed).Should().BeTrue();
        search.Matches([0x80, .. "betamax "u8.ToArray()]).Should().BeFalse();
    }

    [Fact]
    public void TheMatchLengthCutsTheKey()
    {
        using var tables = new Tables(parentRecord: 5);
        (_, KeySearch search) = tables.Build("P_TEXT", "C_TEXT", matchLength: 3);

        search.Matches("beta    "u8).Should().BeTrue("betty cut to three bytes is bet");
    }

    /// <summary>
    /// The cut comes after the reconcile: a marker added ahead of the key is one of the bytes the
    /// match length counts, so three bytes are the marker and two of the value.
    /// </summary>
    [Fact]
    public void TheMatchLengthCountsAMarkerTheReconcileAdded()
    {
        using var tables = new Tables(parentRecord: 1);
        (_, KeySearch search) = tables.Build("P_TEXT", "C_NTEXT", matchLength: 3);

        search.Matches([0x80, .. "bexxxxxx"u8.ToArray()]).Should().BeTrue("the marker and be are compared");
        search.Matches([0x80, .. "bxxxxxxx"u8.ToArray()]).Should().BeFalse();
    }

    /// <summary>
    /// Under a collation, the NULs a trim leaves at the end become blanks before the value is weighed
    /// (E4EXPR.C:695-700), so a trimmed value keys as the untrimmed one does.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ATrimmedValueKeysUnderACollationAsTheUntrimmedOne(int parentRecord)
    {
        // Record 4's value is blank, so its trim leaves nothing but NULs, the first byte included.
        using var tables = new Tables(parentRecord);

        (byte[] trimmed, _) = tables.Build("TRIM(P_GEN)", "C_GEN", matchLength: 8);
        (byte[] plain, _) = tables.Build("P_GEN", "C_GEN", matchLength: 8);

        trimmed.Should().Equal(plain);
    }

    [Fact]
    public void AShortParentStaysShort()
    {
        using var tables = new Tables(parentRecord: 1);
        (byte[] keyed, KeySearch search) = tables.Build("P_SHORT", "C_TEXT", matchLength: 3);

        keyed.Should().HaveCount(3);
        search.Matches("betamax "u8).Should().BeTrue("a three-byte key is a prefix");
    }

    /// <summary>
    /// A tag over [c]DESCEND()[/c] is sought through the transform its keys went through (ADR-94), so
    /// the search matches the stored key of the same text.
    /// </summary>
    [Fact]
    public void ADescendTagIsSoughtThroughItsTransform()
    {
        using var tables = new Tables(parentRecord: 1);
        (byte[] keyed, KeySearch search) = tables.Build("P_TEXT", "C_DEXP", matchLength: 8);

        keyed.Should().Equal("beta    "u8.ToArray().Select(b => (byte)~b));
        search.Matches(keyed).Should().BeTrue();
    }

    private sealed class Tables : IDisposable
    {
        private readonly CodeBaseEngine engine = new();

        public Tables(int parentRecord)
        {
            Parent = engine.OpenTable(Corpus.PathOf("PPARENT.DBF"));
            Child = engine.OpenTable(Corpus.PathOf("PCHILD.DBF"));
            Parent.Go(parentRecord);
        }

        public Table Parent { get; }

        public Table Child { get; }

        public (byte[] Keyed, KeySearch Search) Build(string expression, string tag, int matchLength)
        {
            CompiledExpression compiled = Parent.CompileExpression(expression);
            ExpressionValue value = new ExpressionEvaluator(compiled).Evaluate(Parent.EvaluationContext());
            SeekConverter converter = Child.ConverterFor(Child.Tags[tag]);

            return (RelationKey.Keyed(value, compiled, converter), RelationKey.Search(value, compiled, converter, matchLength));
        }

        public void Dispose() => engine.Dispose();
    }
}

