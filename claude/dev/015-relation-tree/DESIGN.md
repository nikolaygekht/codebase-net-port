# 015-relation-tree — design

Phases 1, 2 and 4 of [`DEV_APPROACH.md`](../../DEV_APPROACH.md). Written **before** any code.

## Goal

A caller can build a relation tree — a parent table with child tables below it, each child related by
a parent expression and an optional child tag — and set each child's type, missing-record action and
match length. An expression can now name a field of another open table (`ALIAS->FIELD`,
`ALIAS.FIELD`), and that field never matches the parent's tag. **Verified by** a new generator case,
`RELTREE`. Its dump records what the reference returns for every `relate4createSlave`, every
`relate4matchLen`, every alias parse, the −510 and −710 refusals and the defaults. The golden tests
assert every line of it.

**Capability:** `RELATE` (`PORTING-PLAN.md` §5), the first of steps 015–021  ·  **Governing spec:**
[`specs/RELATIONS.md`](../../specs/RELATIONS.md) §1–§2 and §7.2, plus [`EXPRESSIONS.md`](../../specs/EXPRESSIONS.md)
for the parser

## Not in this step

- **Positioning a child, and evaluating a field of another table.** Both are step 016. In this step a
  foreign field exists only as a node in a compiled parent expression, which the relation holds and
  nothing evaluates. `EvaluationContext` stays single-table. A foreign field reached by any path this
  step leaves open would read the wrong record, so every such path refuses it:
  - `Table.Query` refuses it (−710);
  - a tag expression refuses it (−510);
  - the parent expression is never evaluated.
- **Invalidation (`relate4changed`).** There is nothing to invalidate until a relation has a position
  (016) or a query (018). The setters will call it from there; until then they only store.
- **`relate4free`, `relate4doOne`/`doAll`, query, count, sort** — steps 016–021. A `Relation` holds
  no file handle and no cursor in this step, so it needs no `Dispose`.
- **A layer-4 witness for the owner check in `SubtreeMatch`.** The reference only exercises it on a
  query over a relation (step 018). Until then it is unit-tested, and the debt is recorded in
  `STATE.md`.

## Classes

| Class | Role | Responsibility | Notes |
|---|---|---|---|
| `Relation` (public) | Boundary | The root of a tree: the parent table and the children added to it | Holds no handle; `RELATION4` with its embedded root (§1.2) |
| `RelatedTable` (public) | Boundary | One child: its table, its parent, its compiled parent expression, its tag, and the three settings | `RELATE4` minus everything positioning needs (§1.1) |
| `RelationNode` (public, abstract) | Boundary | What the root and a child share: a table, children, and `AddChild` | Its constructor is internal, so callers cannot derive from it |
| `RelationType`, `MissingRecordAction` (public enums) | Entity | The three relation types and the three actions on a miss | `relate4exact/scan/approx`, `relate4blank/skipRec/terminate` |
| `RelationRules` | Entity | The rules a child must pass when it is added, and the base match length and its clamping | Pure: compiled expressions, tag facts and lengths in, a length or a refusal out (§2.2 steps 2 and 6, §2.4) |
| `IFieldOwner` | Boundary | Identifies the table a foreign field belongs to | Narrow: `Alias` now; 016 adds the current record |
| `FieldReference` (changed) | Entity | Gains `Foreign`, an `IFieldOwner?`. Null means the table the expression was compiled over | See Decisions 1 |
| `OpenTablesFieldMetadata` | Entity | Resolves a name in one table's context among all the tables its engine has open | Own name first, then the other aliases; refuses an ambiguous alias; in a tag's context, refuses another table (−510) |
| `TableAlias` | Entity | Derives a table's default alias from the name it was opened by, and checks one a caller assigns | Stem, blanks to `_`, at most 32 characters (D4OPEN.C:785-787, d4data.h:3461, d4defs.h:1694) |
| `Table` (changed) | Boundary | Gains `Alias` (get/set). Compiles filters and parent expressions through `OpenTablesFieldMetadata` (`CompileExpression`), and checks a tag's expression against the open tables once, before its first use (`CheckTagExpression`) | The engine is now known to the table. The other tag paths (`PadByteFor` and `SeekConverter`) still see their own table only: `DbfOpener` builds them before any engine is in reach |
| `CodeBaseEngine` (changed) | Boundary | Lets a table see the other open tables' aliases, and refuses an alias already taken | Through the snapshot it already keeps |
| `SubtreeMatch` (changed) | Entity | Two field references are the same field only when their owners are the same | `ReferenceEquals` on `Foreign`, r4log.c:176-190 |
| `ExpressionLexer` (changed) | Entity | Checks the long-field-name rule against the table the alias names, not the expression's own table (e4parse.c:2404-2417 reads `basePtr`). For the parser it scans up to a failure and returns the failure rather than raising it | The reference scans and parses in one pass, so a name is resolved before what follows it is scanned (`EXPRESSIONS.md` §3) |
| `ExpressionParser` (changed) | Entity | Raises a scanning failure only when the parse reaches its position | Added in step 3: golden rows a5 and a6 |

## Public surface

```csharp
Relation relation = new(orders);                         // relate4init
RelatedTable customer = relation.AddChild(customers, "CUST_ID", customers.Tags["CUST_ID"]);
RelatedTable lines    = relation.AddChild(lines, "RECNO()", childTag: null);   // by record number
RelatedTable item     = lines.AddChild(items, "ITEM_ID", items.Tags["ITEM_ID"]);

customer.Type = RelationType.Scan;                          // Exact (default) | Scan | Approximate
customer.MissingRecord = MissingRecordAction.Skip;          // Blank (default) | Skip | Terminate
customer.MatchLength = 4;                                   // clamped; 0 or less restores the maximum
int stored = customer.MatchLength;

orders.Alias = "ORD";                                       // d4aliasSet; refused if another open table has it
```

- **`Relation(Table parent)`.**
  - Has `Table`, `Children` and `AddChild`. Children keep the order they were added in (L4LINK.C:25-30).
  - It has no `Relation` property: C# forbids a member named after its type. The base class holds
    the root as an internal `Root`.
- **`RelatedTable`.**
  - Has `Table`, `Parent` (the `RelationNode` above it), `Relation`, `ParentExpression` (the text),
    `ChildTag` (null for a record-number relation), `Children` and `AddChild`.
  - Has `Type`, `MissingRecord` and `MatchLength`.
- **Not exposed:** anything that moves a cursor, and the compiled parent expression.

**Refusals, and how each surfaces.**

| Case | Reference | Here |
|---|---|---|
| The child is already anywhere in the tree, the root included | −930, E84403 | `ArgumentException` |
| The child tag is not one of the child's tags | not checked (a `TAG4*`) | `ArgumentException` |
| The child is open in another engine | impossible (one `CODE4`) | `ArgumentException` |
| The parent expression does not parse | the parser's code | `CodeBaseException`, the parser's code |
| The tag's result type differs from the expression's | −710, E84404 | `CodeBaseException(ErrorCode.Relate)` |
| `MatchLength` above 0 on a tag that is not `r4str` | −710, E84412 | `CodeBaseException(ErrorCode.Relate)` |
| `Type = Scan` on a child without a tag | a null dereference (§11.1) | `CodeBaseException(ErrorCode.Relate)` (ADR-92) |
| An enum value outside its members | −930, E84416/E84407 | `ArgumentOutOfRangeException` |
| `MatchLength` or `Type` on the root | −930, E84405 | cannot be written: `Relation` has neither |
| A filter (`Table.Query`) naming another open table | −710, E81510 | `CodeBaseException(ErrorCode.Relate)` |
| A tag expression naming another open table | −510, E80909 | `CodeBaseException(ErrorCode.TagExpression)`, a new member |
| An alias two other open tables share, named in an expression | the first table opened | `CodeBaseException(ErrorCode.Info)`, as the `E4MISC` build raises (ADR-89) |
| An alias assigned that another open table already has | allowed | `ArgumentException` (ADR-92) |

## Seams

| Seam | Interface | Faked how | Used to test |
|---|---|---|---|
| a foreign field's table | `IFieldOwner` | a two-line fake | `SubtreeMatch` with two same-shape fields of different owners, no files (layer 1) |
| the open tables an expression resolves among | `OpenTablesFieldMetadata` takes the own table's metadata and a list of `(IFieldOwner, TableFieldMetadata)` | built in memory from field definitions | own-name-wins, ambiguity, −510, long names per table (layer 1) |
| tables, tags, expressions | none: real `Table`s over the corpus | — | `Relation` and the rules end to end (layers 2 and 4) |

There is no new I/O, so no new boundary needs Moq. `RelationRules` is pure and gets the exhaustive
layer-1 tests for §2.4's branches. The tables are real, because compiling a tag needs one.

## Decisions

1. **A field's owner is the handle, and null means "the table this expression was compiled over".**
   `FieldReference.Foreign` is set only for a field of another table. Every existing compile path
   compiles one table's own fields, so none of them changes. In particular a filter and a tag can
   never be stamped differently, which would silently stop every tag from matching. `SubtreeMatch`
   compares owners by reference, so a second handle on the same file is another owner (r4log.c:176-190).
   *Rejected — stamp the owning `Table` on every field from every compile path:* it adds a required
   argument to the three paths, and a mismatch between them shows only in counted work. *Rejected —
   compare by alias or file:* the reference compares the `DATA4`.

2. **Resolution order: own alias, then the other tables' aliases, then the own file stem.**
   - **Own name wins** (ADR-92, the user's choice). In an expression, the alias of the table it is
     compiled over always means that table, whatever else is open. This keeps step 011's
     `CDXEXPR->K_NUM` working while a second handle of the file is open.
   - **Then every other open table's alias.** One match resolves the name; two or more are ambiguous
     and refused. Ambiguity is checked only where an expression names the alias, among the *other*
     tables.
   - **The own file stem, last.** The reference tries every alias first and only then a file name
     (C4CODE.C:2721-2779). A tag expression comes from the file and may qualify a field by the file's
     name, so a renamed table still answers to its stem — but only where no alias matched. Otherwise a
     self-join breaks: with `EMP.DBF` open twice and the *parent* handle renamed to `E`, `EMP->NAME`
     must reach the child, whose alias it is, and not the parent by its stem. That would be silent: the
     owner would be null and the term could match the parent's tag. A unit row holds this case. The
     reference's fallback compares a full path, not a stem, and applies to any table; the port keeps
     only the own table's stem, which is the case a tag expression needs.
   - **In a tag's expression the own file name comes second,** before the other tables (found at the
     close): a tag is its file's, so in a renamed handle's tag the file's name means that handle, not
     the other handle on the same file whose alias it is.

3. **`Alias` is settable and unique on assignment** (ADR-92). The default may collide, because two
   handles of one file share a stem. That collision is harmless until an expression names it, and
   renaming one handle is how a self-join names the other's fields. An alias must be 1–32 name
   characters, the set the scanner accepts. Anything else could never be matched, so it is refused.

4. **The parent expression is compiled once, at `AddChild`**, against the parent table among every
   table its engine has open (e4parse with no tag context, r4relate.c:1334), as the reference parses
   it in `createSlave`. Renaming an alias afterwards does not recompile it.

5. **The type check compares `ExpressionType`s**, whose values are the reference's type letters. The
   tag's own compiled expression (from the child's tag cursor) is compared with the parent
   expression's. `VAL(X)` (`n`) against an `N` tag (`N`) is refused, as §2.2 step 6 says.

6. **Match length** (§2.4, `RelationRules`).
   - **The base.** Without a tag, `ExpressionKey.Length(parent)`. With one, it is
     `min(ExpressionKey.Length(parent) + extra, tag.KeyLength)`, where `extra` is 1 when the parent
     cannot be absent and the tag's expression can.
   - **Whether the tag can be absent** is the tag's own rule: a candidate tag over a nullable field
     cannot, and reserves no null byte (E4EXPR.C:894-899), so `extra` is 1 against it.
   - **Setting it.** A value of 0 or less stores the base. A value above 0 is refused on a non-character
     tag, and is otherwise clamped to the base. The reference clamps again to the tag expression's key
     length (r4relate.c:3065-3073), but the base is already no longer than the tag's key, and an open
     tag's expression length equals its header's (step 012's E84901 rule). So that branch cannot change
     the result, and the port does not have it.
   - **The API.** A property whose setter may store less than it was given. That is documented, and the
     getter says what was stored. *Rejected — a `SetMatchLength(int)` returning the length:* two
     members for one value.
   - **The collated case.** The parent expression has no tag context, so under GENERAL the base is the
     *uncollated* length: 10 against a 20-byte key. That is the reference's arithmetic, and `RELTREE`
     witnesses it. Whether the seek then compares only the heads is step 016's question.

7. **Vocabulary: parent and child** in the public API (the user's choice), as in Visual FoxPro's
   `SET RELATION`. The specs and the ADRs keep CodeBase's master and slave, and `RELATIONS.md` gets one
   line mapping the two.

8. **A child from another engine is refused.** Alias resolution is per engine, and so is the open-table
   set the parent expression was compiled among.

## Open questions

None blocking. Step 016 inherits two:
- what an approximate seek does with a match length shorter than the collated key;
- how evaluating a foreign field takes the claim on that table (ADR-41's detector).
