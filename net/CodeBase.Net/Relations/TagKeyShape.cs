using CodeBase.Net.Expressions;

namespace CodeBase.Net.Relations;

/// <summary>
/// What a relation needs to know about a child's tag: its expression, its key length, and whether a key can be absent.
/// </summary>
/// <param name="Expression">The tag's own expression, resolved for the tag.</param>
/// <param name="KeyLength">The key length the tag's header records.</param>
/// <param name="CanBeAbsent">
/// Whether a key carries the leading null marker: the expression can be null and the tag is not a
/// candidate tag, which reserves no null byte (E4EXPR.C:894-899).
/// </param>
internal readonly record struct TagKeyShape(CompiledExpression Expression, int KeyLength, bool CanBeAbsent);
