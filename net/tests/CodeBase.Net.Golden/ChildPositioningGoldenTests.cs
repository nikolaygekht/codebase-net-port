using System.Text;
using AwesomeAssertions;
using CodeBase.Net.Cdx;
using CodeBase.Net.Expressions;
using CodeBase.Net.Relations;
using CodeBase.Net.TestUtils;
using Xunit;

namespace CodeBase.Net.Golden;

/// <summary>
/// Positioning a child from its parent's record, against where the reference put it and the key it sought with.
///
/// The oracle is RELPOS.relate.dump.txt (case [c]RELPOS[/c], step 016). Every line is asserted, and each
/// line where the port answers differently by decision (ADR-93, ADR-94) has its own divergence test.
/// </summary>
[Trait("Layer", "Golden")]
public sealed class ChildPositioningGoldenTests
{
    private static readonly Lazy<CorpusPositionDump> Dump = new(CorpusPositionDump.Load);

    /// <summary>The [key] lines the port's key must equal; r15's and r27's differ by ADR-94.</summary>
    public static TheoryData<string> KeyRows() =>
        [.. Dump.Value.Keys.Where(l => !ThroughADescendTag(l.Id)).Select(l => l.Id)];

    /// <summary>
    /// The [doone] lines the port must reproduce; r15's and a negative record number's differ by ADR-94.
    /// </summary>
    public static TheoryData<string> DoOneRows() =>
        [.. Dump.Value.DoOne.Where(l => !DivergesByAdr94(l.Id)).Select(l => l.Id)];

    /// <summary>
    /// The [doall] lines ADR-93 leaves alone: every t3 line, and the t1 and t4 lines whose child found
    /// its record. The rest are the blank cascade and the sibling order, each a divergence test.
    /// </summary>
    public static TheoryData<string> DoAllRows() =>
        [.. Dump.Value.DoAll.Where(l => !DivergesByAdr93(l)).Select(l => l.Id)];

    [Fact]
    public void TheGateCoversEveryLineOfTheDump()
    {
        Dump.Value.DoAll.Should().HaveCount(28);
        DoAllRows().Should().HaveCount(15, "t2's seven and the six blank-child lines of t1 and t4 diverge by ADR-93");
        Dump.Value.DoOne.Should().HaveCount(196);
        DoOneRows().Should().HaveCount(166, "r15's, r18's, r19's and r27's seven each and r16.p5, r17.p5 are divergence tests");
        Dump.Value.Relations.Should().HaveCount(28);
        Dump.Value.Keys.Should().HaveCount(168);
        KeyRows().Should().HaveCount(154, "r15's and r27's seven keys each are a divergence test");
        Dump.Value.Relations.Concat(Dump.Value.Keys).Concat(Dump.Value.DoOne).Concat(Dump.Value.DoAll)
            .Should().NotContain(l => l.ToString().Contains("PENDING"));
    }

    /// <summary>
    /// The key built from the parent's value is [c]expr4key[/c]'s, byte for byte, before the null-marker
    /// reconcile and the cut: keyed by the parent expression's type, with the child tag's collation.
    /// </summary>
    [Theory]
    [MemberData(nameof(KeyRows))]
    public void TheKeyIsTheReferences(string id)
    {
        RelateDumpLine line = Dump.Value.Keys.Single(l => l.Id == id);
        using var tables = new Tables();

        byte[] keyed = tables.Keyed(id);

        keyed.Should().HaveCount(line.Number("len"));
        keyed.Should().Equal(Encoding.Latin1.GetBytes(line["key"]), id);
    }

    /// <summary>
    /// Divergence by decision (ADR-94): for a tag over [c]DESCEND()[/c] the reference keys the parent's
    /// value unconverted, so the relation never finds anything (r15). Here the value goes through the
    /// tag's transform, and its key is the complement of the reference's.
    /// </summary>
    [Fact]
    public void ADescendTagsKeyIsTransformedWhereTheReferenceCopiedTheValue()
    {
        using var tables = new Tables();

        foreach (RelateDumpLine line in Dump.Value.Keys.Where(l => ThroughADescendTag(l.Id)))
        {
            byte[] reference = Encoding.Latin1.GetBytes(line["key"]);
            byte[] keyed = tables.Keyed(line.Id);

            keyed.Should().Equal(reference.Select(b => (byte)~b), line.Id);
        }
    }

    /// <summary>
    /// [c]relate4doOne[/c]: the child lands where the reference's did, with the same flags and the same
    /// tag selected, or the call fails as the reference's did and leaves the child as it left it.
    /// </summary>
    [Theory]
    [MemberData(nameof(DoOneRows))]
    public void AChildIsPositionedWhereTheReferencePutIt(string id)
    {
        RelateDumpLine line = Dump.Value.DoOne.Single(l => l.Id == id);
        using var tables = new Tables();
        RelatedTable child = tables.Relate(id);

        Action position = child.Position;

        if (line.Number("rc") == 0)
            position.Should().NotThrow(id);
        else
            position.Should().Throw<CodeBaseException>(id).Which.Code.Should().Be((ErrorCode)line.ErrorCode);

        tables.ShouldStandAs(tables.Child, line["child"], id);
    }

    /// <summary>
    /// Divergence by decision (ADR-94): through a [c]DESCEND()[/c] tag the reference finds nothing, on
    /// every parent record. Here the parent's value goes through the tag's transform, so the child lands
    /// on the record [c]C_TEXT[/c] finds for the same parent (r1), wherever that has a match.
    /// </summary>
    [Fact]
    public void ADescendTagFindsWhatTheReferenceNeverFound()
    {
        foreach (RelateDumpLine line in Dump.Value.DoOne.Where(l => l.Id.StartsWith("r15.", StringComparison.Ordinal)))
        {
            line["child"].Should().StartWith("9,eof=1", "the reference found nothing");

            using var tables = new Tables();
            tables.Relate(line.Id).Position();

            RelateDumpLine plain = Dump.Value.DoOne.Single(l => l.Id == "r1." + line.Id.Split('.')[1]);
            tables.Child.RecordNumber.Should().Be(int.Parse(plain["child"].Split(',')[0], System.Globalization.CultureInfo.InvariantCulture), line.Id);
        }
    }

    /// <summary>
    /// Divergence by decision (ADR-94): a negative record number is a miss like zero, where the
    /// reference raises -930. Under the blank action the child is left blank past its end.
    /// </summary>
    [Fact]
    public void ANegativeRecordNumberIsAMissWhereTheReferenceRaised()
    {
        foreach (string id in new[] { "r16.p5", "r17.p5" })
        {
            Dump.Value.DoOne.Single(l => l.Id == id).ErrorCode.Should().Be(-930);

            using var tables = new Tables();
            tables.Relate(id).Position();

            tables.Child.Eof.Should().BeTrue(id);
            tables.Child.RecordNumber.Should().Be(tables.Child.RecordCount + 1, id);
        }
    }

    /// <summary>
    /// [c]relate4doAll[/c] from the root: every table lands where the reference's did, or the call fails
    /// as the reference's did, leaving the tables it had reached where it left them.
    /// </summary>
    [Theory]
    [MemberData(nameof(DoAllRows))]
    public void ATreeIsPositionedWhereTheReferencePutIt(string id)
    {
        RelateDumpLine line = Dump.Value.DoAll.Single(l => l.Id == id);
        using var tables = new Tables();
        Relation relation = tables.Tree(id);

        Action position = relation.PositionChildren;

        if (line.Number("rc") == 0)
            position.Should().NotThrow(id);
        else
            position.Should().Throw<CodeBaseException>(id).Which.Code.Should().Be((ErrorCode)line.ErrorCode);

        tables.ShouldStandAs(tables.Child, line["child"], id + " child");
        tables.ShouldStandAs(tables.Grand, line["grand"], id + " grandchild");
    }

    /// <summary>
    /// Divergence by decision (ADR-93): a child left blank leaves its children blank. The reference
    /// looks the grandchild up from the blank record and finds [c]PGRAND[/c]'s blank key (record 3);
    /// in t4 a grandchild on terminate is never looked up, so nothing fails.
    /// </summary>
    [Fact]
    public void ABlankChildsChildrenAreBlankWhereTheReferenceLookedThemUp()
    {
        foreach (RelateDumpLine line in Dump.Value.DoAll.Where(l => l.Id[1] is '1' or '4' && DivergesByAdr93(l)))
        {
            line["grand"].Should().StartWith("3,eof=0", "the reference found the blank key");

            using var tables = new Tables();
            tables.Tree(line.Id).PositionChildren();

            tables.ShouldStandAs(tables.Child, line["child"], line.Id + " child");
            tables.Grand.Eof.Should().BeTrue(line.Id);
            tables.Grand.RecordNumber.Should().Be(tables.Grand.RecordCount + 1, line.Id);
        }
    }

    /// <summary>
    /// Divergence by decision (ADR-93): children are positioned in the order they were added. The
    /// sibling's parent expression reads the child's [c]CH_LINK[/c], and the reference, walking them in
    /// reverse, positioned it from the child's old record 1 (link [c]g1[/c]) on every row. Here it is
    /// positioned from where the child now stands: on the record whose key is the child's link, or
    /// blank past its end where there is none.
    /// </summary>
    [Fact]
    public void ASiblingIsPositionedFromTheChildsNewRecordWhereTheReferenceUsedItsOld()
    {
        foreach (RelateDumpLine line in Dump.Value.DoAll.Where(l => l.Id.StartsWith("t2.", StringComparison.Ordinal)))
        {
            line["sib"].Should().StartWith("1,eof=0", "the reference used the child's old record");

            using var tables = new Tables();
            tables.Tree(line.Id).PositionChildren();

            tables.ShouldStandAs(tables.Child, line["child"], line.Id + " child");
            string link = tables.Child.GetString(tables.Child.Fields["CH_LINK"]);
            if (tables.Sibling.Eof)
            {
                Enumerable.Range(1, tables.Sibling.RecordCount).Should().NotContain(
                    r => tables.Sibling.Go(r) == GoResult.Ok && tables.Sibling.GetString(tables.Sibling.Fields["SB_TEXT"]) == link,
                    line.Id + ": blank only where no record carries the link");
            }
            else
            {
                tables.Sibling.GetString(tables.Sibling.Fields["SB_TEXT"]).Should().Be(link, line.Id);
            }
        }
    }

    private static bool DivergesByAdr93(RelateDumpLine line) =>
        line.Id.StartsWith("t2.", StringComparison.Ordinal)
        || (line.Id[1] is '1' or '4' && line["child"].Contains("eof=1", StringComparison.Ordinal));

    private static bool DivergesByAdr94(string id) =>
        ThroughADescendTag(id) || id is "r16.p5" or "r17.p5"
        || id.StartsWith("r18.", StringComparison.Ordinal) || id.StartsWith("r19.", StringComparison.Ordinal);

    /// <summary>
    /// Divergence by decision (ADR-96): an integer parent expression is a record number, as in Visual
    /// FoxPro, where CodeBase's [c]expr4double[/c] reads it as zero and never finds a record (r18).
    /// The child lands on the record [c]P_INT[/c] names, or past its end where there is none.
    /// </summary>
    [Fact]
    public void AnIntegerIsARecordNumberWhereTheReferenceFoundNothing()
    {
        foreach (RelateDumpLine line in Dump.Value.DoOne.Where(l => l.Id.StartsWith("r18.", StringComparison.Ordinal)))
        {
            line["child"].Should().StartWith("9,eof=1", "the reference read the integer as zero");

            using var tables = new Tables();
            tables.Relate(line.Id).Position();
            int named = tables.Parent.GetInt32(tables.Parent.Fields["P_INT"]);

            if (named >= 1 && named <= tables.Child.RecordCount)
                tables.Child.RecordNumber.Should().Be(named, line.Id);
            else
                tables.Child.Eof.Should().BeTrue(line.Id);
        }
    }

    /// <summary>
    /// Divergence by decision (ADR-96): a character parent expression without a tag is refused when the
    /// relation is built, as Visual FoxPro refuses it; CodeBase accepted it and missed every record (r19).
    /// </summary>
    [Fact]
    public void ACharacterRecordNumberIsRefusedWhereTheReferenceMissed()
    {
        RelateDumpLine relation = Dump.Value.Relations.Single(r => r.Id == "r19");
        Dump.Value.DoOne.Where(l => l.Id.StartsWith("r19.", StringComparison.Ordinal))
            .Should().OnlyContain(l => l["child"].StartsWith("9,eof=1", StringComparison.Ordinal));

        using var tables = new Tables();

        new Relation(tables.Parent).Invoking(r => r.AddChild(tables.Child, relation.Expression, null))
            .Should().Throw<CodeBaseException>().Which.Code.Should().Be(ErrorCode.Relate);
    }

    private static bool ThroughADescendTag(string id) =>
        id.StartsWith("r15.", StringComparison.Ordinal) || id.StartsWith("r27.", StringComparison.Ordinal);

    /// <summary>
    /// Divergence by decision (ADR-95): a three-character parent through a [c]DESCEND()[/c] tag is a
    /// prefix, as it is through a plain tag (r5). The reference finds nothing. Here the child lands on a
    /// record whose text begins with the parent's, the first in the tag's descending order, or is blank
    /// past its end where no record does.
    /// </summary>
    [Fact]
    public void AShortParentThroughADescendTagIsAPrefixWhereTheReferenceFoundNothing()
    {
        foreach (RelateDumpLine line in Dump.Value.DoOne.Where(l => l.Id.StartsWith("r27.", StringComparison.Ordinal)))
        {
            line["child"].Should().StartWith("9,eof=1", "the reference found nothing");

            using var tables = new Tables();
            tables.Relate(line.Id).Position();

            string prefix = tables.Parent.GetString(tables.Parent.Fields["P_SHORT"]);
            List<string> matching = [];
            Table child = tables.Child;
            int landed = child.RecordNumber;
            bool blank = child.Eof;

            for (int r = 1; r <= child.RecordCount; r++)
            {
                child.Go(r);
                string text = child.GetString(child.Fields["CH_TEXT"]);
                if (text.StartsWith(prefix, StringComparison.Ordinal))
                    matching.Add(text);
            }

            if (matching.Count == 0)
            {
                blank.Should().BeTrue(line.Id);
                continue;
            }

            blank.Should().BeFalse(line.Id);
            child.Go(landed);
            string found = child.GetString(child.Fields["CH_TEXT"]);
            found.Should().StartWith(prefix, line.Id);
            matching.Should().OnlyContain(t => string.CompareOrdinal(t, found) <= 0, line.Id + ": the first in descending order");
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
    /// The tables the dump was taken with, positioned as a row id says: the parent on record [c]p[/c],
    /// and [c]PTHIRD[/c] on record 2 or past its end for r20.
    /// </summary>
    private sealed class Tables : IDisposable
    {
        private readonly CodeBaseEngine engine = new();

        public Tables()
        {
            Parent = engine.OpenTable(Corpus.PathOf("PPARENT.DBF"));
            Child = engine.OpenTable(Corpus.PathOf("PCHILD.DBF"));
            Third = engine.OpenTable(Corpus.PathOf("PTHIRD.DBF"));
            Grand = engine.OpenTable(Corpus.PathOf("PGRAND.DBF"));
            Sibling = engine.OpenTable(Corpus.PathOf("PSIB.DBF"));
        }

        /// <summary>
        /// Builds a row's tree as the generator did (t1 to t4), and puts every table where it stood:
        /// the parent on the row's record, every other table on its record 1 with no tag selected.
        /// </summary>
        public Relation Tree(string id)
        {
            var relation = new Relation(Parent);
            RelatedTable child = relation.AddChild(Child, "P_TEXT", Child.Tags["C_TEXT"]);

            if (id.StartsWith("t2.", StringComparison.Ordinal))
            {
                relation.AddChild(Sibling, "PCHILD->CH_LINK", Sibling.Tags["S_TEXT"]);
            }
            else
            {
                RelatedTable grand = child.AddChild(Grand, "CH_LINK", Grand.Tags["G_TEXT"]);
                if (id.StartsWith("t3.", StringComparison.Ordinal))
                    child.MissingRecord = MissingRecordAction.Skip;
                if (id.StartsWith("t4.", StringComparison.Ordinal))
                    grand.MissingRecord = MissingRecordAction.Terminate;
            }

            Place(id);
            foreach (Table other in new[] { Child, Grand, Sibling })
            {
                other.SelectTag(null);
                other.Go(1);
            }

            return relation;
        }

        public Table Parent { get; }

        public Table Child { get; }

        public Table Third { get; }

        public Table Grand { get; }

        public Table Sibling { get; }

        /// <summary>
        /// Builds a row's relation, as the generator did, and puts every table where it stood: the
        /// parent on the row's record, the child on its record 1 with no tag selected.
        /// </summary>
        public RelatedTable Relate(string id)
        {
            RelateDumpLine relation = Dump.Value.RelationOf(id);
            Tag? tag = relation["tag"] == "none" ? null : Child.Tags[relation["tag"]];
            RelatedTable child = new Relation(Parent).AddChild(Child, relation.Expression, tag);

            child.Type = TypeOf(relation.Number("type"));
            child.MissingRecord = ActionOf(relation.Number("action"));
            if (child.MatchLength != relation.Number("matchLen"))
                child.MatchLength = relation.Number("matchLen");

            Place(id);
            Child.SelectTag(null);
            Child.Go(1);

            return child;
        }

        /// <summary>
        /// Asserts a table stands as a dump's [c]record,eof=,bof=,tag=[/c] says.
        /// </summary>
        public void ShouldStandAs(Table table, string state, string because)
        {
            string[] parts = state.Split(',');

            table.RecordNumber.Should().Be(int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), because);
            table.Eof.Should().Be(parts[1] == "eof=1", because);
            table.Bof.Should().Be(parts[2] == "bof=1", because);
            (table.SelectedTag?.Name ?? "none").Should().Be(parts[3]["tag=".Length..], because);
        }

        /// <summary>The port's key for a [key] row, before the reconcile and the cut.</summary>
        public byte[] Keyed(string id)
        {
            RelateDumpLine relation = Dump.Value.RelationOf(id);
            Place(id);

            CompiledExpression compiled = Parent.CompileExpression(relation.Expression);
            ExpressionValue value = new ExpressionEvaluator(compiled).Evaluate(Parent.EvaluationContext());
            SeekConverter converter = Child.ConverterFor(Child.Tags[relation["tag"]]);

            return RelationKey.Keyed(value, compiled, converter);
        }

        private void Place(string id)
        {
            string[] parts = id.Split('.');
            Parent.Go(int.Parse(parts[1][1..], System.Globalization.CultureInfo.InvariantCulture));

            if (parts.Length < 3)
                return;

            if (parts[2] == "third2")
            {
                Third.Go(2);
            }
            else
            {
                Third.Bottom();
                Third.Skip(1);
            }
        }

        public void Dispose() => engine.Dispose();
    }
}
