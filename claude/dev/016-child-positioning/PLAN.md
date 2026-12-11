# 016-child-positioning — plan

Phases 3 and 5 of [`DEV_APPROACH.md`](../../DEV_APPROACH.md). Written after `DESIGN.md`, before code.

## Tests

| Layer | Tests | Catches what nothing below can |
|---|---|---|
| 1 Unit | **`RelationKey`**: each key kind (machine, collated, wide, double, date, integer, currency, datetime, logical); the four null-marker cases; a null value against a tag that cannot be null (zeros, one byte shorter); the cut taken after the reconcile; a short parent kept short. **`RelationRecordNumber`**: each type as `expr4double` reads it; truncation; 0 for the types it does not read. **`KeySearch`**: compares exactly the bytes given (a key ending in the pad byte, an all-zero key, a key cut mid-way). **The evaluator**: a foreign field read from its owner's record, null flag and memo, through a fake owner | Every branch of the key and the number, with no files |
| 2 Component | **`RelationLookup` and the two calls** over real tables: the tag selected after a hit and after a miss; no running search left behind; a miss under each action and the child's state after it; `PositionChildren` from a child, which leaves the parent and siblings alone; a closed child; a foreign field from a table moved between two calls | Sequencing and the state each call leaves, with real tags |
| 3 Fault injection | none new | No new reading of bytes |
| 4 Golden | **`ChildPositioningGoldenTests`** against `net/corpus/RELPOS.relate.dump.txt`: every `[key]` line (the port's key before the reconcile and cut, against `expr4key`'s), every `[doone]` line, every `[doall]` line. **Divergence tests** for the lines ADR-93 changes (the sibling order, the blank cascade), and, if the user chooses ADR-64's way, the ASCEND/DESCEND lines | Whether the port finds the record the reference finds |

**Corpus coverage.** A new case, `RELPOS`. Its tables are its own (cases.h's rule), and later steps
get their own cases. Each table is written through `finish`, plus `dumpIndex` where it has an index,
and joins the whole-corpus gates, so the golden lists kept by hand gain the new `.cdx` files.

- **`PPARENT`**: the parent, about ten records. Fields:
  - character: `P_TEXT C(8)`, `P_SHORT C(3)`, `P_LONG C(12)`, `P_NTEXT C(8)` nullable, `P_GEN C(8)`;
  - numbers: `P_NUM N(6,2)`, `P_RECNO N(8,2)`, `P_INT I`;
  - `P_DATE D`.
- **`PCHILD` + `.cdx`**, cp1252: the child.
  - Fields: `CH_TEXT C(8)`, `CH_NTEXT C(8)` nullable, `CH_NUM N(6,2)`, `CH_DATE D`, `CH_INT I`,
    `CH_GEN C(8)`, `CH_LINK C(8)`, `CH_ID I` (one per record, which the scan gates need to tell the two `beta` records apart).
  - Tags: `C_TEXT`, `C_NTEXT`, `C_NUM`, `C_DATE`, `C_INT` over `CH_INT I`, `C_DESC` (the descending
    flag), `C_DEXP` over `DESCEND(CH_TEXT)`, and `C_GEN` under GENERAL by `i4tagAdd`.
  - Records:
    - `alpha`;
    - `beta` twice, a duplicate key;
    - `betamax`, sharing a prefix;
    - `delta`;
    - a record with every key blank and `CH_NTEXT` null;
    - `gamma`, **deleted**;
    - `école`, against the parent's `ECOLE` under GENERAL.
- **`PGRAND` + `.cdx`**: `G_TEXT` over `GR_TEXT C(8)`, including a record with a **blank key**, for the
  blank cascade.
- **`PSIB` + `.cdx`**: `S_TEXT` over `SB_TEXT C(8)`. A sibling whose parent expression reads
  `PCHILD->CH_LINK`, for the order of `doAll`.
- **`PTHIRD`**: `T_TEXT C(8)`, no index. A table outside every tree whose field a parent expression
  reads: moved to a record, then to end of file.

**`[key]`**, `expr4key(masterExpr, &ptr, tagFile)` after `expr4context`, for each tagged relation
`r` and each parent record. Each line records the bytes and the length, before the reconcile and the
cut, which happen in a static function the generator cannot call.

**`[doone]`**, for each relation `r` and each parent record: `relate4doOne`'s rc and error code, then
the child's record number, `eof`, `bof` and selected tag.

**`[doall]`**, for each tree `t` and each parent record: `relate4doAll`'s rc and error code, then
every table's record number, `eof`, `bof` and selected tag, after a failure too.

The relations, each a fresh `relate4init(PPARENT)` with one `relate4createSlave`:

| r | Expression | Tag | Type | Action | MatchLen | Kills |
|---|---|---|---|---|---|---|
| r1 | `P_TEXT` | `C_TEXT` | exact | blank | — | hit on the first of duplicates; exact miss between keys left blank; past the last key |
| r2 | `P_TEXT` | `C_TEXT` | approx | blank | — | approx landing on the next key; approx past the last key to end of file, not a miss |
| r3 | `P_TEXT` | `C_TEXT` | exact | skip | — | `doOne` −710 on a miss, and the child's state after it |
| r4 | `P_TEXT` | `C_TEXT` | exact | terminate | — | −720 on a miss |
| r5 | `P_SHORT` | `C_TEXT` | exact | blank | — | a 3-byte parent prefix-matches `beta`; dropping the cut to the parent's own length kills it |
| r6 | `P_LONG` | `C_TEXT` | exact | blank | — | a 12-byte parent cut to the key's 8 |
| r7 | `P_TEXT` | `C_TEXT` | exact | blank | 3 | a shortened match length finds `beta` for `betty` |
| r8 | `P_NTEXT` | `C_NTEXT` | exact | blank | — | nullable against nullable: a null parent finds the null key |
| r9 | `P_NTEXT` | `C_TEXT` | exact | blank | — | nullable against not: the marker dropped, and a null value seeks zeros one byte short |
| r10 | `P_TEXT` | `C_NTEXT` | exact | blank | — | not nullable against nullable: `0x80` added |
| r11 | `P_NUM` | `C_NUM` | exact | blank | — | a numeric key, a blank numeric parent finding the zero key |
| r12 | `P_DATE` | `C_DATE` | exact | blank | — | a date key, a blank date finding the blank date |
| r13 | `P_GEN` | `C_GEN` | exact | blank | — | GENERAL: `ECOLE` finds `école`, and a case variant finds its key |
| r14 | `P_TEXT` | `C_DESC` | exact and approx | blank | — | the descending flag: a hit, and what "after" means there |
| r15 | `P_TEXT` | `C_DEXP` | exact | blank | — | the raw copy for a `DESCEND()` tag (Decision 3) |
| r16 | `P_RECNO` | none | exact | blank | — | values 2, 2.7, 0, −1, the count and the count + 1 |
| r17 | `P_RECNO` | none | approx | blank | — | approx by record number out of range: end of file, not a miss |
| r18 | `P_INT` | none | exact | blank | — | an integer expression reads as 0: always a miss |
| r19 | `P_TEXT` | none | exact | blank | — | a character expression through `c4atod` |
| r20 | `PTHIRD->T_TEXT` | `C_TEXT` | exact | blank | — | a foreign field, with `PTHIRD` on record 2 and then at end of file |
| r21 | `P_TEXT` | `C_TEXT` | scan | blank | — | a scan child on its first match |
| r22 | `P_TEXT` | `C_INT` | — | — | — | refused (type): a control row, so r23 means what it says |
| r23 | `P_INT` | `C_INT` | exact | blank | — | an integer key |
| r24 | `P_W` | `C_WMACH` | exact | blank | — | a wide key, machine order (added at the close) |
| r25 | `P_W` | `C_WGEN` | exact | blank | — | a wide key under GENERAL, cut at the uncollated length (added at the close) |
| r26 | `P_O` | `C_O` | exact | blank | — | the `O` type (added at the close) |
| r27 | `P_SHORT` | `C_DEXP` | exact | blank | — | a short parent through `DESCEND()`: a prefix (ADR-95; added at the close) |

The trees, each a fresh relation:

| t | Shape | Kills |
|---|---|---|
| t1 | `PPARENT` → `PCHILD` (`P_TEXT`, `C_TEXT`, exact, blank) → `PGRAND` (`CH_LINK`, `G_TEXT`, exact, blank) | the blank cascade: on a child miss the reference looks the grandchild up by a blank key and finds `PGRAND`'s blank record (ADR-93 divergence) |
| t2 | `PPARENT` → `PCHILD` (`P_TEXT`, `C_TEXT`) and `PSIB` (`PCHILD->CH_LINK`, `S_TEXT`), with `PCHILD` moved to record 1 before each call | the sibling order: the reference positions `PSIB` from `PCHILD`'s old record (ADR-93 divergence) |
| t3 | as t1, the child on skip | `doAll` −720 on a skip miss, and every table's state after it |
| t4 | as t1, the grandchild on terminate | −720 from two levels down |

Parent records, each chosen for the rows it kills:

| p | `P_TEXT` | other fields | For |
|---|---|---|---|
| p1 | `beta` | `P_SHORT` `bet`, `P_LONG` `beta    zzzz`, `P_NUM` 2, `P_DATE` 2000-01-02, `P_RECNO` 2, `P_INT` 2, `P_GEN` `BETA` | hits everywhere; duplicates |
| p2 | `carrot` | `P_RECNO` 2.7 | misses between keys; truncation |
| p3 | `\xFEzulu` | `P_RECNO` count + 1 | past the last key (`0xFE` sorts above `école`'s `0xE9`) |
| p4 | blank | `P_NUM` blank, `P_DATE` blank, `P_RECNO` 0 | blank parents against blank keys |
| p5 | `betty` | `P_RECNO` −1 | the shortened match length |
| p6 | `gamma` | `P_NTEXT` null, `P_RECNO` the count | the deleted child record; a null parent |
| p7 | `delta` | `P_GEN` `ECOLE` | collated hit; approx at the last key |

The generator resets the error code after every refused call, and `relate4init` is never given a
null table (015's hang).

**Expected values.** Every position, rc and code comes from the dump. `RelationKey`'s unit tests
take their expectations from round-trips and the reference's rule; the `[key]` lines check those
rules against `expr4key`'s own bytes.

## Steps

| # | Step | Verify by |
|---|---|---|
| 1 | **Corpus.** `case-reltpos.cpp` writes `PPARENT`, `PCHILD`, `PGRAND`, `PSIB`, `PTHIRD` and the dump; READMEs updated; the hand-kept golden lists gain the new `.cdx` files | Every existing corpus file regenerates byte-identical. The dump read against §3 and §4.4, and anything surprising checked in the source. **Then the user decides Decision 3** |
| 2 | **Foreign fields read from their owner.** `IFieldOwner.ReadingContext`; the evaluator's three readers | Unit tests red first. The `[key]` lines of r20 green once step 3 exists. Mutation: reading the compiling table's record for a foreign field reddens them |
| 3 | **`RelationKey` and `RelationRecordNumber`**, and the `KeySearch` contract tests | Unit tests red first; every `[key]` line. Mutations: the reconcile, the cut's order, the collation |
| 4 | **`RelationLookup`, `Table`'s moves, `Position()`, `ErrorCode.LookupError`** | Component tests; every `[doone]` line |
| 5 | **`PositionChildren()`**: preorder, forward, the blank cascade | Component tests; every `[doall]` line; the two divergence tests |
| 6 | **Close.** XML docs (docgen); `README.md` differences (ADR-93, and Decision 3's answer); `RELATIONS.md` §13 and §11.5; `crap4csharp`, `mutate4csharp` on `RelationKey` and `RelationLookup`; `SUMMARY.md`, `PORTING-PLAN.md` §5, the index, `STATE.md` | The gate |

## Gate

`dotnet test net/CodeBase.Net.sln -c Release` green (the unit project on two threads while the CPU
is shared). `ChildPositioningGoldenTests` asserts every line of `RELPOS.relate.dump.txt`; each line is
matched or covered by a named divergence test.

## Risks

- **The key differs from `expr4key`'s in a case no row reaches.** It would show as a wrong child
  record. *Exposed by:* a `[key]` line for every tagged relation and every parent, and the "Kills"
  column.
- **A foreign field read without its owner's claim**, or from the compiling table's buffer. It would
  give a wrong key with no exception. *Exposed by:* r20, with `PTHIRD` moved between calls, and the
  step 2 mutation.
- **Reading back where a child landed is itself wrong**, if `eof` and `bof` after a blank differ from
  `d4goEof`'s. *Exposed by:* every `[doone]` line records both flags.
