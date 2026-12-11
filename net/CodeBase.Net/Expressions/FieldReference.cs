using CodeBase.Net.Dbf;

namespace CodeBase.Net.Expressions;

/// <summary>
/// A field an expression names, together with its position in its table and, for a field of another table, that table.
///
/// The definition carries everything the engine needs except the one thing it is not told: which
/// field of the table it is. That number is what the reference implementation stores on a field node
/// so the expression can be bound to another record of the same layout later (e4parse.c:2470), so it
/// travels with the definition rather than being looked up again.
///
/// A field of the table the expression is compiled over has no owner: that table is implied, and
/// every compile path in the library compiles one table's own fields. Only a field named through the
/// alias of another open table carries one (ADR-89).
/// </summary>
/// <param name="Number">The field's position in its table, counted from one.</param>
/// <param name="Definition">The field.</param>
/// <param name="Foreign">The other table the field belongs to, or null where it is the compiling table's own.</param>
internal readonly record struct FieldReference(int Number, FieldDefinition Definition, IFieldOwner? Foreign = null);
