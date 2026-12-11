# 015-relation-tree — plan

Phases 3 and 5 of [`DEV_APPROACH.md`](../../DEV_APPROACH.md). Written after `DESIGN.md`, before code.

## Tests

| Layer | Tests | Catches what nothing below can |
|---|---|---|
| 1 Unit | **`RelationRules`**: every branch of §2.4 — untagged; the +1 and its converse; both nullable; a candidate tag over a nullable field; `n <= 0`; clamped to the base; a non-character tag. And the type check over pairs of `ExpressionType`. **`SubtreeMatch`**: two fields of identical shape whose owners differ do not match; an own field matches itself. **`OpenTablesFieldMetadata`**: own name wins over a second table with the same alias; the stem answers for a renamed own table only where no alias matched — with the file open twice and the *parent* handle renamed, the stem reaches the child; an alias two other tables share is refused (−910); an unknown alias resolves to nothing; in a tag's context another table is −510 and its own alias is allowed; the long-name rule follows the named table. **`TableAlias`**: stem, blanks, 32 characters, invalid names | Every branch of the arithmetic and the resolution order, with no files |
| 2 Component | **`Relation`** over real corpus tables in an engine: tree shape and order; the root and deep duplicate refusals; a tag of another table; a child of another engine; the defaults; `Type = Scan` without a tag; enum range; `Alias` uniqueness on assignment; `Table.Query` refusing a foreign field once a second table is open, and still accepting `OWN->FIELD` while a second handle of its file is open | The public surface's state and its refusals, with real tags supplying types and key lengths |
| 3 Fault injection | none new | Nothing here reads bytes in a new way |
| 4 Golden / corpus | **`RelationTreeGoldenTests`** against `net/corpus/RELTREE.relate.dump.txt`: every `createSlave` line (accepted or refused, and with what), every `matchLen` line (base, set, refused), every alias-parse line (resolved, or the parse's code), the −510 and −710 lines, and the defaults. **Divergence tests**, not skips, for the dump lines where the port answers differently by decision: the ambiguous alias (the reference takes the first table opened) | Whether the port's arithmetic and refusals match what the reference returns |

**Corpus coverage.** A new case, `RELTREE`. Three tables, each with its own data (cases.h's rule),
each written through `finish` and `dumpIndex`, so they join every whole-corpus gate. The golden gates
that list index files by hand get the two new `.cdx` files (step 013 7a-12 found that omission once).

- **`RTPARENT.DBF`**: the parent-expression fields.
  - `P_NUM N(6,2)`, `P_NUM4 N(4,0)`, `P_TEXT C(10)`, `P_LONG C(14)`, `P_SHORT C(4)`.
  - `P_NTEXT C(8)` nullable, `P_DATE D`, `P_INT I`.
- **`RTCHILD.DBF` + `.cdx`**, cp1252: the child tags.
  - `C_NUM` over `CH_NUM N(6,2)`, `C_TEXT` over `CH_TEXT C(10)`, `C_NTEXT` over a nullable `CH_NTEXT C(8)`.
  - `C_CAND`, a candidate tag over `CH_NTEXT`.
  - `C_UPPER` over `UPPER(CH_TEXT)`, `C_DATE` over `CH_DATE D`, `C_INT` over `CH_INT I`.
  - `C_LEFT` over `LEFT(CH_TEXT,4)`.
  - `C_GEN` over `CH_TEXT` under GENERAL, created in a second `i4create` with the collating sequence
    switched, as `CDXCOLL` does.
- **`RTGRAND.DBF` + `.cdx`**: `G_TEXT` over `GR_TEXT C(10)`. It deepens the tree for the duplicate
  refusals.

A handful of records each: nothing in this step positions or reads one. Later steps get cases of
their own rather than extending this one, so this case's files never change again.

**The second handle.** `RTCHILD` is opened twice in one `CODE4`, which the reference refuses by
default (`singleOpen` is 1, C4CODE.C:1045; D4OPEN.C:1526). The case sets `singleOpen` to
`OPEN4DENY_NONE` for that open and restores it afterwards. Those rows are the only witness for the
self-join and the ambiguity divergence, so they are not dropped. If the reference refuses anyway, the
refusal is recorded and the case asks again before going on.

The dump is written by `case-reltree.cpp` itself, since every row is this case's data (cases.h's rule). Each line is one call and its result. The rows are
fixed here, because the case is frozen once sub-step 1 lands.

**`[create]`**, `relate4createSlave(parent node, child, expression, tag)`. A row is either accepted
(type, action and `relate4matchLen(-1)` read back) or refused (`errorCode`). The tree is rebuilt per
row from a fresh `relate4init(RTPARENT)` unless the row names a deeper node.

| # | Parent node | Child | Expression | Tag | Covers |
|---|---|---|---|---|---|
| c1 | root | RTCHILD | `P_TEXT` | `C_TEXT` | equal lengths, 10 |
| c2 | root | RTCHILD | `P_LONG` | `C_TEXT` | expression longer than the key |
| c3 | root | RTCHILD | `P_SHORT` | `C_TEXT` | expression shorter |
| c4 | root | RTCHILD | `P_TEXT` | `C_NTEXT` | the +1: a non-null parent, a nullable tag |
| c5 | root | RTCHILD | `P_NTEXT` | `C_TEXT` | the converse: a nullable parent, a non-null tag |
| c6 | root | RTCHILD | `P_NTEXT` | `C_NTEXT` | both nullable |
| c7 | root | RTCHILD | `P_TEXT` | `C_CAND` | a candidate tag over a nullable field: no +1 |
| c8 | root | RTCHILD | `P_TEXT` | `C_UPPER` | a computed character tag |
| c9 | root | RTCHILD | `P_TEXT` | `C_LEFT` | a key shorter than the expression |
| c10 | root | RTCHILD | `P_TEXT` | `C_GEN` | a collated key, twice the expression's length |
| c11 | root | RTCHILD | `P_NUM` | `C_NUM` | numeric against numeric |
| c12 | root | RTCHILD | `P_NUM4` | `C_NUM` | another width, the same type |
| c13 | root | RTCHILD | `VAL(P_TEXT)` | `C_NUM` | `r4numDoub` against `r4num`: refused |
| c14 | root | RTCHILD | `P_INT` | `C_NUM` | integer against numeric: refused |
| c15 | root | RTCHILD | `P_NUM` | `C_INT` | numeric against integer: refused |
| c16 | root | RTCHILD | `P_INT` | `C_INT` | integer against integer |
| c17 | root | RTCHILD | `P_DATE` | `C_DATE` | date against date |
| c18 | root | RTCHILD | `DTOS(P_DATE)` | `C_TEXT` | a character expression from a date |
| c19 | root | RTCHILD | `P_TEXT` | `C_NUM` | character against numeric: refused |
| c20 | root | RTCHILD | `P_INT` | none | by record number: no type check, base `expr4keyLen` |
| c21 | root | RTCHILD | `P_TEXT` | none | by record number with a character expression: accepted |
| c22 | root | RTPARENT | `P_TEXT` | none | the root itself as a child: refused |
| c23 | c1's child | RTGRAND | `CH_TEXT` | `G_TEXT` | a grandchild; its expression is over the child |
| c24 | c23's child | RTCHILD | `GR_TEXT` | `C_TEXT` | a duplicate two levels down: refused |
| c25 | root | RTCHILD second handle | `P_TEXT` | its `C_TEXT` | a self-join's second handle beside the first: accepted |
| c26 | root | RTCHILD | `NOSUCH` | `C_TEXT` | the parent expression fails to parse: the parser's code |
| c27 | root | RTCHILD | `RTGRAND->GR_TEXT` | `C_TEXT` | a parent expression naming another open table: accepted |
| c28 | root | RTCHILD | `P_SHORT` | `C_NTEXT` | the +1 where the key does not cut it (added in step 5: c4 cannot show it) |
| c29 | root | RTCHILD | `P_SHORT` | `C_CAND` | no +1 against a candidate tag, where the key does not cut it (added in step 5: c7 cannot show it) |

**`[matchlen]`**, `relate4matchLen(n)` for n in {−1, 0, 3, base, base + 1, 50}, with the result or
`errorCode`, on the nodes of c1, c4, c5, c7, c9, c10, c11 (non-character: n > 0 refused), c17
(the same) and c20 (untagged). Then on the root: `relate4matchLen(root, 5)` → E84405, recorded for
completeness. The port cannot express that call, and the golden test notes so.

**`[defaults]`**, read on c1's node: `relationType`, `errorAction` and `matchLen`. Then
`relate4type` and `relate4errorAction` set to each valid value, with the old value each returns.

**`[alias]`**, `expr4parse` against `RTPARENT` with all three tables open (one `RTCHILD` handle).
Each records parsed or not and its code, and for a parsed one the resolved type and length:

| # | Expression | Covers |
|---|---|---|
| a1 | `RTCHILD->CH_TEXT` | another table, arrow |
| a2 | `rtchild.ch_text` | another table, dot, lower case |
| a3 | `RTPARENT->P_TEXT` | the own alias |
| a4 | `NOSUCH->P_TEXT` | an unknown arrow alias |
| a5 | `NOSUCH.P_TEXT` | an unknown dotted alias |
| a6 | `RTCHILD->RECNO()` | `RECNO()` after an alias |
| a7 | `RTCHILD->CH_TEXT + P_TEXT` | two tables in one expression |
| a8 | `RTCHILD->CH_TEXT` with the second `RTCHILD` handle open | ambiguity: which handle the reference took (the resolved field's `DATA4` compared with the two handles, written as `first` or `second`) |

**`[tagexpr]`**, `i4create` on a scratch table `RTSCRATCH.DBF` (deleted afterwards, never copied to
the corpus), with `RTPARENT` open:

| # | Tag expression | Covers |
|---|---|---|
| t1 | `RTPARENT->P_TEXT` | another open table in a tag: −510 |
| t2 | `RTSCRATCH->S_TEXT` | the own alias in a tag: accepted |

**`[query]`**, `relate4init(RTPARENT)` then `relate4querySet`:

| # | Query | Covers |
|---|---|---|
| q1 | `RTCHILD->CH_TEXT = "A"` | a table outside the relation: −710 |
| q2 | `RTPARENT->P_TEXT = "A"` | the own alias: accepted |

The generator resets the error code after every refused call (`error4set(cb, 0)`), as `dump-expr.cpp`
does, because `relate4matchLen` returns at once while an error is pending (r4relate.c:2998-2999).

**Expected values.** Every number and code comes from the dump. Unit tests of `RelationRules` assert
the §2.4 rule on lengths taken from real compiled expressions, not lengths typed in from the spec.
Their worked cases are the same pairs the dump records, so the dump confirms the unit layer's
reading.

## Steps

| # | Step | Verify by |
|---|---|---|
| 1 | **Corpus.** `case-reltree.cpp`, registered in `cases.h`/`main.cpp`; generator built and run; the files copied into `net/corpus/`; `net/corpus/README.md` and `test-files-generator/README.md` updated | Regeneration changes no existing corpus file, and adds only `RT*` files and `RELTREE.relate.dump.txt`. The dump read by hand against §2.2/§2.4, and anything surprising checked in the source before going on |
| 2 | **Owner and alias.** `IFieldOwner`, `FieldReference.Foreign`, `SubtreeMatch` comparing owners; `TableAlias`; `Table.Alias` get/set with the engine's uniqueness check | Layer-1 tests red first, then green. A mutation in each direction: ignoring the owner reddens the new unit test; making own fields unequal reddens the counted-work goldens (`MergeGoldenTests`, Gate C). The full suite is green, so nothing existing moved |
| 3 | **Resolution among open tables.** `OpenTablesFieldMetadata`, the lexer's per-table long-name rule, `ErrorCode.TagExpression`. `Table.CompileFilter` and the parent expression go through it; a tag's expression is checked through it once, before its first use (`Table.CheckTagExpression`), while `KeyTypeResolver` and `SeekConverter` keep seeing their own table, as `DbfOpener` builds them before any engine is in reach (a deviation, see `STATE.md`). The −710 refusal in `Table.Query` and −510 in tag context land **in this same sub-step**, so no path is ever open that would evaluate a foreign field | Layer-1 and layer-2 tests; the `[alias]`, `[tagexpr]` and `[query]` golden sections, plus the ambiguity divergence test. The full suite green |
| 4 | **The tree.** `RelationNode`, `Relation`, `RelatedTable`, `RelationRules`' admission half: duplicate, foreign tag, other engine, the type check | Layer-2 tests; the `[create]` golden section, refusals included |
| 5 | **The settings.** `Type` (with ADR-92's scan refusal), `MissingRecord`, `MatchLength` with `RelationRules`' length half | Layer-1 tests over every §2.4 branch; the defaults and the `[matchlen]` golden section |
| 6 | **Close.** XML docs (docgen rules); `README.md` "Differences from CodeBase" (ambiguous alias, own name wins, `Alias` uniqueness, scan without a tag); `RELATIONS.md` §13 and the parent/child mapping; `crap4csharp` over every changed file and `mutate4csharp` on `RelationRules` and `OpenTablesFieldMetadata`; `SUMMARY.md`, `PORTING-PLAN.md` §5, `claude/dev/README.md`, root `STATE.md` | The gate, and the numbers recorded in `STATE.md` |

## Gate

`dotnet test net/CodeBase.Net.sln -c Release` green. That includes `RelationTreeGoldenTests`, which
asserts every line of `RELTREE.relate.dump.txt`: each line is matched or covered by a named
divergence test, and none is skipped.

## Risks

- **A foreign field reaches an evaluator before 016.** It would read the parent's record at the foreign
  field's offset: a wrong value with no exception. *Exposed by:* step 3 lands the refusals together with
  the widening; a layer-2 test per public path (`Query`, `Seek`, tag use) with a second table open.
- **The owner check is wrong in the quiet direction.** Own fields stop matching their own tags, and every
  equivalence gate stays green. *Exposed by:* step 2's second mutation, which must redden the
  counted-work goldens.
- **`ExpressionKey.Length` is not `expr4keyLen`** for some expression type (§2.4's base). *Exposed by:*
  the `[create]` and `[matchlen]` sections cover every field type `RTPARENT` has.
- **The reference refuses or crashes on a generator row** this plan assumes it accepts — for example the
  second handle on `RTCHILD`, opened twice in one `CODE4`. *Exposed by:* step 1 runs first. A crash means
  dropping the row and recording why.
