using System.Buffers.Binary;
using System.Text;
using AwesomeAssertions;
using CodeBase.Net.Dbf;
using CodeBase.Net.Expressions;
using Xunit;

namespace CodeBase.Net.Tests.Expressions;

/// <summary>
/// A field of another table is read from that table's current record, its null flags and its memo file.
/// </summary>
/// <value>
/// The reference reads a field node through the record pointer of the table that owns it, as that
/// buffer stands when the expression is evaluated (e4parse.c:2465-2485, e4functi.c:597-620), and its
/// null flag from that table (F4FIELD.C:1830-1849). Here the two tables are laid out alike on purpose:
/// the same field at the same offset, so reading the compiling table's record by mistake gives a value,
/// just the wrong one.
/// </value>
[Trait("Layer", "Unit")]
public sealed class ForeignFieldEvaluationTests
{
    private static readonly FieldDefinition Name = new("NAME", 'C', 'C', 6, 0, 1, false, false, false, false, null);
    private static readonly FieldDefinition Qty = new("QTY", 'I', 'I', 4, 0, 7, false, false, false, false, 0);
    private static readonly FieldDefinition Notes = new("NOTES", 'M', 'M', 4, 0, 11, false, false, false, false, null);
    private static readonly FieldDefinition NullFlags = new("_NullFlags", '0', '0', 1, 0, 15, false, true, false, false, null);

    [Fact]
    public void AForeignFieldIsReadFromItsOwnersRecordNotTheCompilingTables()
    {
        var other = new Owner(Record("OTHER ", 5, nullQty: false, memoBlock: 0), memo: null);

        Evaluate("OTHER->NAME", other, Record("MINE  ", 1, nullQty: false, memoBlock: 0)).Bytes.ToArray()
            .Should().Equal(Encoding.ASCII.GetBytes("OTHER "));
    }

    [Fact]
    public void AnUnqualifiedFieldBesideItIsStillReadFromTheCompilingTable()
    {
        var other = new Owner(Record("OTHER ", 5, nullQty: false, memoBlock: 0), memo: null);

        Evaluate("NAME + OTHER->NAME", other, Record("MINE  ", 1, nullQty: false, memoBlock: 0)).Bytes.ToArray()
            .Should().Equal(Encoding.ASCII.GetBytes("MINE  OTHER "));
    }

    [Fact]
    public void AForeignFieldIsNullByItsOwnersNullFlagsNotTheCompilingTables()
    {
        var other = new Owner(Record("OTHER ", 5, nullQty: true, memoBlock: 0), memo: null);

        Evaluate("OTHER->QTY", other, Record("MINE  ", 1, nullQty: false, memoBlock: 0)).IsNull.Should().BeTrue();
    }

    [Fact]
    public void AForeignFieldIsNotNullWhereItsOwnerSaysSoWhateverTheCompilingTableSays()
    {
        var other = new Owner(Record("OTHER ", 5, nullQty: false, memoBlock: 0), memo: null);

        ExpressionValue value = Evaluate("OTHER->QTY", other, Record("MINE  ", 1, nullQty: true, memoBlock: 0));

        value.IsNull.Should().BeFalse();
        value.Integer.Should().Be(5);
    }

    [Fact]
    public void AForeignMemoIsReadThroughItsOwnersMemoFile()
    {
        var other = new Owner(Record("OTHER ", 5, nullQty: false, memoBlock: 3), memo: _ => Encoding.ASCII.GetBytes("note"));

        Evaluate("LEFT(OTHER->NOTES, 4)", other, Record("MINE  ", 1, nullQty: false, memoBlock: 0)).Bytes.ToArray()
            .Should().Equal(Encoding.ASCII.GetBytes("note"));
    }

    [Fact]
    public void AForeignMemosEmptinessIsTheOwnersRecords()
    {
        var other = new Owner(Record("OTHER ", 5, nullQty: false, memoBlock: 3), memo: _ => Encoding.ASCII.GetBytes("note"));

        Evaluate("EMPTY(OTHER->NOTES)", other, Record("MINE  ", 1, nullQty: false, memoBlock: 0)).Logical
            .Should().BeFalse();
    }

    /// <summary>
    /// The owner's record is read when the expression is evaluated, not when it was compiled: a table
    /// that moved between two evaluations gives its new value.
    /// </summary>
    [Fact]
    public void AForeignFieldFollowsItsOwnerWhenTheOwnerMoves()
    {
        var other = new Owner(Record("FIRST ", 5, nullQty: false, memoBlock: 0), memo: null);
        CompiledExpression compiled = Compile("OTHER->NAME", other);
        var evaluator = new ExpressionEvaluator(compiled);
        EvaluationContext mine = Context(Record("MINE  ", 1, nullQty: false, memoBlock: 0));

        evaluator.Evaluate(mine).Bytes.ToArray().Should().Equal(Encoding.ASCII.GetBytes("FIRST "));

        other.Current = other.Current with { Record = Record("SECOND", 5, nullQty: false, memoBlock: 0) };

        evaluator.Evaluate(mine).Bytes.ToArray().Should().Equal(Encoding.ASCII.GetBytes("SECOND"));
    }

    private static ExpressionValue Evaluate(string text, Owner other, RecordBuffer mine) =>
        new ExpressionEvaluator(Compile(text, other)).Evaluate(Context(mine));

    private static CompiledExpression Compile(string text, Owner other)
    {
        var names = new OpenTablesFieldMetadata(
            [Name, Qty, Notes, NullFlags], "MINE", "MINE", false,
            [new OpenTableFields(other, "OTHER", [Name, Qty, Notes, NullFlags], false)], inTag: false);

        return TypeResolver.Resolve(ExpressionParser.Parse(text, names, names.Aliases));
    }

    private static EvaluationContext Context(RecordBuffer record) => new()
    {
        Record = record,
        NullFlags = NullFlags,
        Memo = _ => Encoding.ASCII.GetBytes("mine"),
    };

    private static RecordBuffer Record(string name, int qty, bool nullQty, int memoBlock)
    {
        RecordBuffer record = new(16);
        Span<byte> raw = record.Raw;

        raw[0] = (byte)' ';
        Encoding.ASCII.GetBytes(name).CopyTo(raw[1..]);
        BinaryPrimitives.WriteInt32LittleEndian(raw[7..], qty);
        BinaryPrimitives.WriteInt32LittleEndian(raw[11..], memoBlock);
        raw[15] = nullQty ? (byte)1 : (byte)0;

        return record;
    }

    private sealed class Owner : IFieldOwner
    {
        public Owner(RecordBuffer record, Func<FieldDefinition, ReadOnlyMemory<byte>>? memo)
        {
            Current = new EvaluationContext { Record = record, NullFlags = NullFlags, Memo = memo };
        }

        public EvaluationContext Current { get; set; }

        public string Alias => "OTHER";

        public EvaluationContext ReadingContext() => Current;
    }
}
