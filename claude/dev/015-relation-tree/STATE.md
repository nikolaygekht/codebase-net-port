# 015-relation-tree — state

Live during phase 6 only. Short, current, and deleted-by-replacement rather than appended to
forever. Project-level state goes to the root [`STATE.md`](../../../STATE.md) and decisions to
[`ARCHITECTURE-DECISIONS.md`](../../ARCHITECTURE-DECISIONS.md), not here.

**Status:** done (2026-12-10)
**Current sub-step:** none: the step is closed; `SUMMARY.md` is the record

## Done so far

- [x] phases 1–5: `DESIGN.md`, `PLAN.md` (2026-12-10); the user's decisions recorded as ADR-92
- [x] step 1 — corpus: `RELTREE` (2026-12-10). Regeneration left every existing corpus file
  byte-identical and added eleven: `RTPARENT`, `RTCHILD`, `RTGRAND` with their dumps, the two
  `.cdx` and their dumps, and `RELTREE.relate.dump.txt`. The seven golden gates that count the
  corpus by hand were raised to match: 30 tables, 18 indexes, 95 tags, 777 seek cases and 255
  seek-next runs, 954 numeric values. Every new table and tag passes the existing gates, the
  candidate tag and the GENERAL tag's keys included. Golden: 1944 green.
- [x] step 2 — owner and alias (2026-12-10).
  - **What landed.**
    - `IFieldOwner`, and `FieldReference.Foreign` (null = the compiling table).
    - `SubtreeMatch` compares owners by reference.
    - `TableAlias` (the default, and `Check`), and `Table.Alias` get/set with `CodeBaseEngine.Rename`
      checking uniqueness under the engine's lock.
    - `Table.Owner`, a `TableFieldOwner` per handle.
  - **Tests:** 26 new, all red first for the expected reason.
    - 3 `SubtreeMatchTests` and 15 `TableAliasTests` (unit).
    - 8 `TableAliasOnAnEngineTests` (component).
    - Totals: 3302 unit (1 skipped), 1944 golden.
  - **Mutations,** each restored from a checksummed copy and touched:
    - Ignoring the owner reddens exactly the 2 new foreign-field unit tests. No golden test sees it,
      which is the owed debt below.
    - Own fields never matching reddens 39 unit and 108 golden tests, `TagMatchGoldenTests` and Gate C
      (`QueryWorkGoldenTests`) among them.
  - **`crap4csharp` owed:** it runs the unit tests itself, and they crash on the watchdog (see the
    notes).
- [x] step 3 — resolution among open tables, −710 and −510 (2026-12-10).
  - **What landed.**
    - `OpenTablesFieldMetadata` and `OpenTableFields`: own alias, then the other aliases (two
      refused as ambiguous, −910), then the own file name; −510 in a tag.
    - `IFieldMetadata.LongFieldNamesFor` and the lexer's per-table long-name rule.
    - `ErrorCode.TagExpression` (−510).
    - `Table.CompileExpression` (every open table in reach).
    - `Table.CompileFilter` now refuses a foreign field with −710.
    - `Table.CheckTagExpression`, called once in `CursorFor` before a tag's first use.
  - **Tests:** 18 unit and component (`OpenTablesFieldMetadataTests`, `ForeignFieldPathTests`), and
    3 parser ordering tests. Golden: `RelationTreeGoldenTests` for `[alias]` (a1–a7 line by line,
    and a8's ambiguity as a divergence test), `[tagexpr]` and `[query]`. Totals: 3323 unit
    (1 skipped), 1955 golden.
  - **Mutations,** each restored from a checksummed copy and touched, then a clean rebuild:
    - the scanner failing first reddens exactly the 2 ordering tests and golden a5, a6;
    - the file name checked before the other aliases reddens exactly the 2 self-join tests;
    - −710 removed reddens 2 component tests and the golden `[query]` test;
    - −510 removed reddens 1 unit and the golden `[tagexpr]` test;
    - dropping the final `throw scanFailure` in `ExpressionParser.Parse` reddens nothing, which is
      equivalent today because the top level always meets the failure at `AtEnd` first. It is kept
      as a guard should the top level ever stop at a token before the failure.
- [x] step 4 — the tree (2026-12-10).
  - **What landed.**
    - Public `RelationNode` (abstract, `private protected` constructor), `Relation` and `RelatedTable`.
    - `RelationRules.Admit`: a table once per tree, the same engine, the child's own tag, both
      tables open, the parent expression compiled over the parent, and `RequireSameType`.
    - `Table.Engine`, `Table.EnsureOpen` and `Table.CompileTagExpression`. `Table.CompileExpression`
      now takes the table's claim, which re-enters safely.
  - **Tests:** 15 component tests (`RelationTreeTests`). Golden: every `[create]` row — 24 one by
    one on fresh relations, and c23.base, c23, c24 and c25 together as one tree. Totals: 3338 unit
    (1 skipped), 1980 golden.
  - **Mutations:**
    - Removing the type check reddens exactly c13, c14, c15, c19 and 1 component test.
    - A duplicate check one level deep **survived at first**: c24 and the component test duplicate a
      direct child of the root. A test with the duplicate two levels down was added and kills it.
      The corpus has no such row; the unit layer holds it.
- [x] step 5 — the settings (2026-12-10).
  - **What landed.**
    - Public `RelationType` and `MissingRecordAction`.
    - `RelatedTable.Type`: out-of-range values refused, and a tagless scan refused with −710 (ADR-92).
    - `RelatedTable.MissingRecord` and `RelatedTable.MatchLength`.
    - `RelationRules.BaseMatchLength` and `RelationRules.MatchLength`.
    - `TagKeyShape`, `Table.DescribeTag`, and `TableTagCursor.KeyCanBeAbsent` (the candidate
      exception comes from `SeekConverter.HasNullIndicator`).
  - **Tests:** 18 unit (`RelationRulesTests`, every §2.4 branch) and 9 component
    (`RelatedTableSettingsTests`). Golden:
    - every `[matchlen]` call in order, on the 9 nodes;
    - `[defaults]`, the old values included;
    - the root's −930 as "no such member";
    - each accepted `[create]` row now also checks its `matchLen`, type and action.
    - Totals: 3365 unit (1 skipped), 1993 golden.
  - **Mutations:**
    - Ignoring the candidate exception and dropping the +1 rule were **masked** in the dump: c4 and
      c7 are cut by the key either way.
    - Rows c28 and c29 were added, and each now reddens its own row plus its unit or component test.
    - Removing the non-character refusal reddens c11, c17 and 3 lower-layer tests.
    - Allowing a tagless scan reddens its component test.
- [x] step 6 — close (2026-12-10).
  - **Docs.** XML docs checked against docgen's rules: no XML formatting tags, no angle brackets or
    arrows in prose, every summary's first line a sentence. `README.md`'s "Differences from CodeBase"
    gained the ambiguous alias, the own name and alias uniqueness, and the tagless scan.
  - **`mutate4csharp`,** one worker, tests on two threads, files copied aside and restored by md5
    after each run:
    - First run: `RelationRules` 10 of 12 killed, `OpenTablesFieldMetadata` 9 of 11. The four
      survivors and the tests that now kill them:
      - a tag of a second handle with the child's tag's name was accepted — a new component test;
      - `MatchLength(1)` was not asked — a new unit case;
      - a foreign field's number was never checked (2 mutants) — a new unit test.
    - Second run: 12 of 12 and 11 of 11.
  - **`crap4csharp`** over every library file the step changed ran this time, at half the CPU: 222
    members.
    - At 0%: `Table.CurrentRecord`, already explained in 013, and `RelatedTable.Compiled`, which
      nothing read yet. The latter was removed; 016 adds it back when it reads it.
    - Above 8.0, all of this step's at 100% coverage, so CRAP is CC:
      - `RelationRules.Admit` (11): six refusals in a row;
      - `OpenTablesFieldMetadata.Find` (9): the resolution order;
      - `ExpressionLexer.ReadField` (13) and `ExpressionParser.ParseExpression` (10), one
        condition more each.
    - `SubtreeMatch.Same` (15.5, 86.7%): its uncovered branch predates the step.
  - **The review at the close found one defect.** In a tag, another handle's alias was matched
    before the own file name, so a renamed self-join handle's own tags would be refused (−510).
    Fixed (the stem comes second in tag context) and unit-tested red first.
  - **The close review also:**
    - wrapped `Relation`'s example in `<code>` and wrote the enum members as `[c]` rather than
      `[clink]`, which has no precedent here;
    - corrected `RELATIONS.md` §12, `QUERY-OPTIMIZER.md` §3.3 and `PLAN.md` step 3;
    - made the tree rows c23.base, c23 and c25 assert their match length, type and action.
  - **Final:** 3369 unit (1 skipped), 1993 golden, Release.

## Notes for the next session

- **A `node` process (not ours) holds the CPU** (2026-12-10, as on 2026-11-15). Under it, the
  unit suite's 1-second watchdog (ADR-70) ends the test process at full parallelism.
  - Run the unit tests with `-- xUnit.MaxParallelThreads=2`; they are green that way.
  - At half the CPU (the user's process still holds the other half) `crap4csharp` did run, at the
    close.

- **What the dump said.**
  - Every `[create]` and `[matchlen]` line matches §2.2 and §2.4 as read:
    - the +1 (c4: 11 clamped to the key's 9);
    - the candidate tag with no +1 (c7: 8);
    - the collated tag at the uncollated length (c10: 10 against 20);
    - the three type refusals, −710 each;
    - −930 for the duplicates and for `matchLen` on the root;
    - −710 for `n > 0` on the numeric and date tags.
  - `a8` resolved the ambiguous alias to the first handle opened, as C4CODE.C:2741 says. The port
    refuses it, and that needs a divergence test.
  - **One spec claim was wrong:** `RTCHILD->RECNO()` is −210, because after an alias the scanner
    reads a field name. `RELATIONS.md` §7.2 is corrected.
- **A generator trap, documented in its README.** With an error pending, `relate4init` returns null,
  and `relate4querySet(0, …)` raises with no `CODE4` — a message box that hangs the run.

- The spec's §2.1, §2.3, §2.4 and §7.2 were re-read against the source before the design
  (2026-12-10); `RELATIONS.md` §13 says so.
- **Owed debt, by design:** `SubtreeMatch`'s owner check has no layer-4 witness until step 018 (a
  query over a relation). It is unit-tested here.

## Deviations from the plan

- **Step 5: `RELTREE` gained two rows,** c28 and c29: `P_SHORT` against `C_NTEXT` and against `C_CAND`.
  - **Why.** Mutation showed that no existing row could tell the +1 rule or the candidate exception
    from its absence.
  - **What changed.** Regenerated before the step closed, so only `RELTREE.relate.dump.txt` changed;
    every other file stayed byte-identical. The reference answers 5 and 4.
  - **Generator crash.** One generator run crashed (0xC0000005) in a case before `RELTREE`, with the
    output lost. The rerun was clean and byte-identical. Not reproduced; noted in case it recurs.

- **Step 3: the scanner's failures are deferred** (`ExpressionLexer.TokenizeUntilFailure`, and
  `ExpressionParser`'s `AtEnd`/`Current`).
  - **Not planned.** Golden rows a5 (`NOSUCH.P_TEXT`) and a6 (`RTCHILD->RECNO()`) showed the
    reference reporting −210 where the port reported −480. The reference scans and parses in one
    pass and resolves a name before scanning what follows it; the port scanned everything first.
  - **The fix.** The parser now raises a scanning failure only on reaching its position.
  - **Effect on existing gates.** No existing golden expectation moved; `EXPRESSIONS.md` §3 says so.
- **Step 3: the −510 check is not threaded through every tag compile path.**
  - **Why.** `DbfOpener` hands `PadByteFor` its delegate before any engine is in reach.
  - **What instead.** `Table.CheckTagExpression` parses a tag's expression once against the open
    tables, in `CursorFor`, before the first use. The other tag paths still see only their own
    table, and there a foreign alias is an unknown field.
  - **The gap.** No test reaches the `CursorFor` call. No file holds such a tag, since the reference
    refuses to write one, and an in-memory image would need another table open under the alias.

- Step 1: no `dump-relate.cpp`. Every dump row is this case's data, and cases.h keeps a case's data
  in its own file, so the dump is written by `case-reltree.cpp`. `PLAN.md` updated.

## Blockers

None.
