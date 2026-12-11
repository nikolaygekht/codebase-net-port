using CodeBase.Net.Dbf;
using CodeBase.Net.Expressions;

namespace CodeBase.Net.Relations;

/// <summary>
/// Turns the parent expression's number into the record number a relation without a tag goes to.
///
/// Every numeric type gives its value, cut toward zero: a numeric field's text, a computed number, an
/// integer, a currency, a float (ADR-96). That is Visual FoxPro's reading. CodeBase's
/// [c]expr4double[/c] (E4EXPR.C:147-180) reads an integer, a currency, a logical and a datetime as
/// zero, so a relation over an integer field never found a record there (corpus RELPOS, r18). No other
/// type reaches here: [c]AddChild[/c] refuses it, as Visual FoxPro refuses a character expression into
/// a table with no index.
/// </summary>
internal static class RelationRecordNumber
{
    /// <summary>
    /// Answers whether a relation by record number can read an expression of this type.
    /// </summary>
    /// <param name="type">The parent expression's result type.</param>
    /// <returns>True for the numeric types.</returns>
    public static bool Reads(ExpressionType type) => type is
        ExpressionType.NumericAsText or ExpressionType.NumericAsDouble or ExpressionType.Float
        or ExpressionType.Double or ExpressionType.BinaryFloat or ExpressionType.Integer or ExpressionType.Currency;

    /// <summary>
    /// Reads the record number a value names.
    /// </summary>
    /// <param name="value">The parent expression's value, a number.</param>
    /// <returns>The record number, which may be zero or negative: both are a miss.</returns>
    public static long Of(ExpressionValue value)
    {
        double number = value.Type switch
        {
            ExpressionType.NumericAsText => FoxNumeric.ToDouble(value.Bytes),
            ExpressionType.Integer => value.Integer,
            ExpressionType.Currency => value.Scaled / 10000.0,
            _ => value.Number,
        };

        return double.IsFinite(number) ? (long)Math.Truncate(number) : 0;
    }
}
