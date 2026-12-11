using CodeBase.Net.Dbf;

namespace CodeBase.Net.Expressions;

/// <summary>
/// One other open table, as an expression compiled over a different table sees it.
/// </summary>
/// <param name="Owner">The table, as the owner of the fields an expression names in it.</param>
/// <param name="Alias">The name it answers to.</param>
/// <param name="Fields">Its fields, in table order.</param>
/// <param name="LongFieldNames">Whether it stores long field names.</param>
internal sealed record OpenTableFields(
    IFieldOwner Owner, string Alias, IReadOnlyList<FieldDefinition> Fields, bool LongFieldNames);
