using CodeBase.Net.Cdx;
using CodeBase.Net.Expressions;

namespace CodeBase.Net.Relations;

/// <summary>
/// Turns the parent expression's value into the search a child's tag is sought with.
///
/// The reference's order, exactly (specs/RELATIONS.md section 3.1; E4EXPR.C:755-812,
/// r4relate.c:2504-2580):
///
/// 1. The value is keyed by the parent expression's type, with the child tag's collation
///    ([c]Keyed[/c], which is [c]expr4key[/c]): machine order copies the bytes, a collation weighs
///    them at the value's own width, a wide tag swaps its code units, and numbers, dates and the rest
///    go through the transforms a tag's keys do. A nullable parent expression then gets its null
///    marker: zeros where the value is null, 0x80 ahead of it otherwise.
/// 2. That is reconciled with the tag's own marker. A nullable parent against a tag that cannot be
///    null loses the marker byte (a null value keeps its zeros, one byte shorter). A parent that cannot
///    be null against a nullable tag gains 0x80.
/// 3. The length is cut to the match length, after the reconcile.
///
/// One departure, by decision: a tag whose expression is ASCEND or DESCEND of a string is keyed
/// through that transform, where the reference copies the value unconverted and so never finds a
/// record through such a tag (ADR-94); over the value's own length, so a short parent is a prefix there
/// as through a plain tag (ADR-95).
/// </summary>
internal static class RelationKey
{
    /// <summary>
    /// Keys the parent's value as the reference's [c]expr4key[/c] does, before the reconcile and the cut.
    /// </summary>
    /// <param name="value">The parent expression's value on the parent's current record.</param>
    /// <param name="parent">The compiled parent expression.</param>
    /// <param name="tag">The child tag's converter.</param>
    /// <returns>The key.</returns>
    public static byte[] Keyed(ExpressionValue value, CompiledExpression parent, SeekConverter tag)
    {
        byte[] key = KeyOfValue(value, parent, tag);

        if (!ExpressionKey.CanBeAbsent(parent))
            return key;

        if (value.IsNull)
            return new byte[key.Length + 1];

        return [0x80, .. key];
    }

    /// <summary>
    /// Builds the search a child is sought with.
    /// </summary>
    /// <param name="value">The parent expression's value on the parent's current record.</param>
    /// <param name="parent">The compiled parent expression.</param>
    /// <param name="tag">The child tag's converter.</param>
    /// <param name="matchLength">The relation's match length.</param>
    /// <returns>The search, which compares exactly as many bytes as it holds.</returns>
    public static KeySearch Search(ExpressionValue value, CompiledExpression parent, SeekConverter tag, int matchLength)
    {
        byte[] keyed = Keyed(value, parent, tag);
        byte[] key = keyed;
        bool parentMarked = ExpressionKey.CanBeAbsent(parent);

        if (parentMarked && !tag.HasNullIndicator)
        {
            // A null value's key is zeros, and stays where it is; a value skips its marker.
            key = keyed[0] == 0 ? keyed[..^1] : keyed[1..];
        }
        else if (!parentMarked && tag.HasNullIndicator)
        {
            key = [0x80, .. keyed];
        }

        int length = Math.Min(key.Length, matchLength);
        byte[] buffer = new byte[Math.Max(tag.KeyLength, length)];
        buffer.AsSpan().Fill(tag.PadByte);
        key.AsSpan(0, length).CopyTo(buffer);

        return KeySearch.Into(buffer, length, tag.KeyLength, tag.PadByte);
    }

    /// <summary>
    /// The value's key in the tag's form, without any null marker (E4EXPR.C:777-790).
    /// </summary>
    private static byte[] KeyOfValue(ExpressionValue value, CompiledExpression parent, SeekConverter tag)
    {
        ReadOnlySpan<byte> bytes = value.Bytes;

        switch (parent.ResultType)
        {
            case ExpressionType.Character when tag.Conversion != KeyConversion.None:
            {
                // ADR-94: the tag's own transform, as its keys went through it. Over the value's own
                // length, unpadded, so a parent shorter than the field is a prefix here as it is
                // through a plain tag (ADR-95); one as wide as the field keys the same either way.
                byte[] converted = new byte[Math.Max(tag.KeyLength, bytes.Length) * 2];
                int length = ConversionSearch.Write(tag, bytes, prefix: true, converted);
                return converted[..length];
            }

            case ExpressionType.Character when tag.Kind == KeyKind.CollatedCharacter:
            {
                byte[] text = bytes.ToArray();
                if (parent.HasTrim)
                {
                    // Trailing NULs left by a trim become blanks before the translation (E4EXPR.C:695-700).
                    for (int i = text.Length - 1; i >= 0 && text[i] == 0; i--)
                        text[i] = (byte)' ';
                }

                byte[] collated = new byte[text.Length * 4];
                int length = CollatedKey.Write(text, tag.Collation, tag.CodePage, includeTails: true, collated);
                return collated[..length];
            }

            case ExpressionType.Character:
                return bytes.ToArray();

            case ExpressionType.WideString or ExpressionType.WideStringWithLength
                when tag.Kind == KeyKind.CollatedWideCharacter:
            {
                byte[] collated = new byte[bytes.Length * 4];
                int length = CollatedKey.WriteWide(bytes, tag.Collation, tag.CodePage, collated);
                return collated[..length];
            }

            default:
            {
                byte[] key = new byte[ExpressionKey.Length(parent) - (ExpressionKey.CanBeAbsent(parent) ? 1 : 0)];
                int length = ExpressionKey.Write(value, parent.HasTrim, withIndicator: false, key);
                return key[..length];
            }
        }
    }
}
