# 016-child-positioning — design

Phases 1, 2 and 4 of [`DEV_APPROACH.md`](../../DEV_APPROACH.md). Written **before** any code.

## Goal

A child is put on the record its parent's current record names: `RelatedTable.Position()` for one
child (`relate4doOne`), `RelationNode.PositionChildren()` for everything below a node
(`relate4doAll`). It covers the three relation types, the three actions on a miss, and relations by
tag and by record number, and the parent expression may read a field of any open table. **Verified
by** a new generator case, `RELPOS`. For each relation and each parent record it records:

- the key the reference built from the parent expression (`expr4key`);
- what `relate4doOne` and `relate4doAll` returned;
- where every table landed: its record number, `eof`, `bof` and selected tag.

The golden tests assert every line, and every place the port answers differently by decision
(ADR-93) has a divergence test.

**Capability:** `RELATE` (`PORTING-PLAN.md` §5), the second of steps 015–021  ·  **Governing spec:**
[`specs/RELATIONS.md`](../../specs/RELATIONS.md) §3 and §4.4, with §4.1's passes for `doAll`, and
[`EXPRESSIONS.md`](../../specs/EXPRESSIONS.md) §9.2 for the key.

## Not in this step

- **Navigation** (`top`, `bottom`, `skip` over the tree, step 017) and its invalidation. A relation
  still has no position of its own: `Position` and `PositionChildren` move tables and keep nothing.
  So `relate4changed` still has nothing to clear. It will attach in 017, where `isInitialized` and the
  read flags first exist, and the setters will call it there.
- **The scan join** (019). A `Scan` child is positioned on its first match, which is what
  `relate4doAll` does for one (`dir == 0` sets no `scanDone`, §4.1). `scanValue` belongs to 019.
- **Queries, count and sort** (018, 020, 021).

## Classes

| Class | Role | Responsibility | Notes |
|---|---|---|---|
| `IFieldOwner` (changed) | Boundary | Gains `ReadingContext()`: the record, null flags and memo reader a field of that table is read from now | Taken under the owner's claim (ADR-41). The owner may be the child itself, a sibling, or any open table |
| `ExpressionEvaluator` (changed) | Entity | Reads a field with an owner from the owner's reading context, and every other field from its own | Only `LoadField`, `IsFieldNull` and `MemoBytes` change. Case mapping, options and the clock stay the compiling table's |
| `RelationKey` | Entity | Turns the parent expression's value into the search a child's tag is sought with | Pure (`RELATIONS.md` §3.1, `EXPRESSIONS.md` §9.2) — see Decisions 2 |
| `RelationRecordNumber` | Entity | Turns the parent expression's value into a record number, as `expr4double` and the cast do | Pure (§3.3) |
| `RelationLookup` | Controller | Positions one child: evaluate, build the key or record number, seek or go, then act on a miss | `relate4lookup`, `relate4lookupTag`, `relate4lookupRecno`, `relate4lookupError`. Owns no handle |
| `Table` (changed) | Boundary | Gains the moves a lookup makes on a child | Each takes the child's claim. See Public surface |
| `RelatedTable`, `RelationNode` (changed) | Boundary | `Position()`, and `PositionChildren()` | See Public surface |
| `ErrorCode` (changed) | Entity | Gains `LookupError = -720` | `e4lookupErr` |

## Public surface

```csharp
orders.Go(5);
relation.PositionChildren();      // every table below the root, from record 5
customer.Position();              // or one child alone
if (customer.Table.Eof) { … }     // a miss under Blank: a blank record past the end
```

- **`RelatedTable.Position()`** (`relate4doOne`). It puts this child on the record its parent's
  current record names, and selects the relation's tag on it, or none for a relation by record number
  (ADR-91). Its own children are not touched.
- **`RelationNode.PositionChildren()`** (`relate4doAll` from this node). It positions every table
  below this node, each child from its parent once that parent is positioned. Children go in the order
  they were added (ADR-93). A child left blank leaves its children blank too (ADR-93).
- **On a miss.**
  - `Blank`: the child is left on a blank record past its end.
  - `Skip`: `Position` raises −710 and `PositionChildren` −720, as the reference does (§4.4).
  - `Terminate`: −720 from both.
  - What the reference reports as `r4terminate` with `errRelate` off has no counterpart here: the port
    always raises.
- **Not exposed:** the key, or any position of the relation itself.

Internal moves on `Table`, each under the claim:

- `SeekForRelation(Tag, KeySearch)`: select the tag, seek at or after on its own cursor, land on the
  first valid record, and leave no running search.
- `GoForRelation(long)`: `d4go` with `errGo` off.
- `MovePastEndForRelation()`: `d4goEof`.
- `SelectForRelation(Tag?)`.

## Seams

| Seam | Interface | Faked how | Used to test |
|---|---|---|---|
| a foreign field's table | `IFieldOwner.ReadingContext()` | a fake returning a context over an in-memory `RecordBuffer` | the evaluator reading another table's field, null flag and memo, with no files (layer 1) |
| the child tag's key facts | the converter facts `RelationKey` takes (kind, collation, code page, key length, pad, null marker) | built from real compiled expressions, as 015's `TagKeyShape` | every branch of the key, layer 1 |
| tables and tags | none: real `Table`s over `RELPOS` | — | lookups and the trees, layers 2 and 4 |

## Decisions

1. **A foreign field is read from its owner's current record, its null flags and its memo file, under
   the owner's claim.** The context is the owner's at the moment the field is read: a sibling
   positioned earlier in the same `PositionChildren` is read where it now is (ADR-93).
2. **`RelationKey` follows the reference's order exactly.** The steps (`RELATIONS.md` §3.1,
   E4EXPR.C:755-812, r4relate.c:2504-2580):
   1. **The value is keyed by the parent expression's type,** with the child tag's collation:
      - machine order copies the bytes;
      - GENERAL and the named collations weigh them at the expression's own width, heads and tails;
      - a wide tag swaps its code units;
      - numbers, dates and the rest go through the same transforms a tag's keys do.
   2. **The parent expression's null marker:** zeros where the value is null, `0x80` ahead of it
      otherwise.
   3. **Reconciled with the tag's.** A nullable parent against a tag that cannot be null drops the
      marker byte, and a null value then seeks zeros. A parent that cannot be null against a nullable
      tag gains `0x80`.
   4. **Cut to `min(length, MatchLength)`.** The compare length is taken *after* the reconcile, so it
      can be shorter than `MatchLength`.

   The search compares exactly that many bytes, as `tfile4seek` does. *Rejected — reusing
   `TableTagCursor.SearchFor`:* it takes text only, pads to the tag's width, applies ADR-64's
   transform, and uses the tag's own marker rule rather than the reconcile.
3. **A tag whose expression is `ASCEND()` or `DESCEND()` of a string is sought through its transform**
   (ADR-94, the user's decision). The reference copies the parent's value raw for such a tag
   (`hasAscendOrDescend`, E4EXPR.C:674), so a `DESCEND` tag is sought with uncomplemented text and
   finds nothing on any parent record (`RELPOS` r15). The port converts the value the way the tag's
   own keys were converted, as `Seek` does (ADR-64). Rows r15 are divergence tests.
4. **A record-number relation uses `expr4double`'s reading of the value** (E4EXPR.C:147-180) and
   truncates toward zero.
   - **How each type reads.** A double or a date double is taken as is, a numeric field's text and a
     character value through `c4atod`, and a date field as its Julian day.
   - **Every other type reads as 0.0** — integer, logical, currency, datetime — and record 0 is a miss.
     So a relation by record number over an `I` field never finds anything in the reference. `RELPOS`
     witnesses it, and the port does the same, since the alternative would be a relation that finds
     records CodeBase's never does.
   - **Out of range.** Anything outside 1 to the record count is a miss (`d4go` returns `r4entry`).
     The child is left on an invalid blank record until the action decides.
   - **A negative number is a miss too** (ADR-94). The reference raises −930 there (r16.p5, r17.p5),
     and those rows are divergence tests.
5. **On a miss, the child moves only as the action says.**
   - An exact miss under `Skip` or `Terminate` leaves the child where the seek left its record buffer,
     as the reference does: a tag miss does not `d4go`, a record-number miss blanks.
   - The tag is selected either way (r4relate.c:2942).
   - Then the error is raised.
6. **`PositionChildren` is a preorder walk in the order children were added** (ADR-93). For each child:
   - if its parent was left blank past its end, the child is set blank past its end and its subtree
     likewise, with no lookup. "Left blank" covers both ways a child ends past its end: a miss under
     `Blank`, and an approximate relation running past the last key. The second is not a miss, but
     its record is just as blank, and seeking its children by that record's keys is the same spurious
     match ADR-93 rules out;
   - otherwise it is looked up.

   The first `Skip` or `Terminate` miss raises −720 and stops the walk. The tables already positioned
   stay positioned; the rest are untouched.
7. **No invalidation yet** (see Not in this step).

## Open questions

- ~~ASCEND/DESCEND child tags~~ — decided (ADR-94); see Decision 3.
- ~~What `expr4double` returns for each type~~ — read before the design; see Decision 4.
