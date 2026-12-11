using System.Text;
using AwesomeAssertions;
using CodeBase.Net.Expressions;
using CodeBase.Net.Relations;
using Xunit;

namespace CodeBase.Net.Tests.Relations;

/// <summary>
/// The record number a relation without a tag goes to: the parent expression's number, cut toward zero.
/// </summary>
/// <value>
/// Every numeric type gives its value, an integer and a currency included, as Visual FoxPro reads
/// them (ADR-96); CodeBase's [c]expr4double[/c] reads those as zero. Only numbers reach here:
/// [c]AddChild[/c] refuses any other parent expression for a relation without a tag.
/// </value>
[Trait("Layer", "Unit")]
public sealed class RelationRecordNumberTests
{
    [Theory]
    [InlineData(2.0, 2)]
    [InlineData(2.7, 2)]
    [InlineData(-1.0, -1)]
    [InlineData(-1.5, -1)]
    [InlineData(0.0, 0)]
    public void ADoubleIsCutTowardZero(double number, long expected) =>
        RelationRecordNumber.Of(ExpressionValue.Numeric(number)).Should().Be(expected);

    [Theory]
    [InlineData("    2.70", 2)]
    [InlineData("   -1.00", -1)]
    [InlineData("        ", 0)]
    public void ANumericFieldsTextIsReadAsANumber(string text, long expected) =>
        RelationRecordNumber.Of(ExpressionValue.NumericText(Encoding.ASCII.GetBytes(text))).Should().Be(expected);

    [Fact]
    public void AnIntegerIsItsRecordNumber() =>
        RelationRecordNumber.Of(ExpressionValue.Whole(3)).Should().Be(3);

    [Theory]
    [InlineData(30000, 3)]
    [InlineData(37000, 3)]
    [InlineData(-10000, -1)]
    public void ACurrencyIsItsWholeUnits(long scaled, long expected) =>
        RelationRecordNumber.Of(ExpressionValue.Currency(scaled)).Should().Be(expected);

    [Fact]
    public void ABinaryFloatIsCutTowardZero() =>
        RelationRecordNumber.Of(ExpressionValue.Float(4.9)).Should().Be(4);
}
