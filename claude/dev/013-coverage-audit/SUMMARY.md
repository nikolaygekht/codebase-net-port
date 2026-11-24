# 013-coverage-audit — summary

Written when the step closes. **Assume this is the only file from this folder anyone reads again.**

**Outcome:** completed  ·  **Gate:** passed — Release 3276 unit (1 skipped), 1834 golden; no F1–F4
member at 0% unit coverage that `STATE.md` does not explain  ·  **Commits:** `d3088f9`, `997adeb`,
`e1f7fed`, `2400862`, `f19a1db`, `6a5bc1d`, `3cfafb0`, `9660e57`, `607c0fa`, `8e909e6`, `ce0ba23`,
`d5993f9`, `3052ead`, `d6979ce`, `5611823`, `b6803cb`, `ff001cc`, `e22be21`, `bd1bec9`, `e2b9e3f`,
`047db79`, `c454ab3`, `8421bed`, `2e49e44`, and the closing commit
**Capability advanced:** `DBF-READ`, `CDX-READ`, `COLLATION`, `EXPR`, `QUERY`, `CORPUS` — no status
change; each gained what 7a decided (`PORTING-PLAN.md` §5).

## What shipped

Two steps in one folder, as the plan grew. **The audit's clean-up** (sub-steps 1–7): the code that
only the golden layer reached, `AUDIT.md`'s F1–F5, tested at its own level. And **the divergences**
(7a, added at the user's call): every place the port refuses, skips or answers differently from
CodeBase, gathered in `DIVERGENCES.md` and decided one by one with the user: fixed, kept and
documented, or deferred.

- **Coverage, against `baseline.txt`:** 690 members, 79 above CRAP 8.0, 96 at 0% at the start;
  750, 66 and 10 at the close (`close.txt`). The ten left at 0% have CC 1: `FunctionTable`'s four
  band getters and `Table.CurrentRecord`, which only golden tests read (kept, sub-step 7); and five
  members outside F1–F5, at 0% in the baseline too (`NodeReader.BlockSize`, `Block.AsSpan`, three
  `ToString`s).
- **Defects found by testing at the unit level**, each red first: a descending tag's cursor
  re-entering its ends mirrored (sub-step 3); four in `Query` — flags not cleared after a step,
  `Skip(-N)` from the end stopping short, a forward step in tag order from before the start finding
  nothing, a failed `Top`/`Bottom` setting the mirror-image flags (sub-step 4, ADR-69); `DTOC`'s
  length fixed at 8 whatever the picture, **a wrong record set**, and the `YYYY` picture writing the
  wrong digits (sub-step 6, ADR-71). Dead code removed, decided by the user.
- **Supported, where the port had refused** (7a): long field names (ADR-72); `RECNO()` tags
  (ADR-73); CodeBase's `'7'` datetime with milliseconds (ADR-75); the `'W'`/`'O'` UTF-16 fields, with
  `STR()` by the table's code page (ADR-76, 77); `Seek(decimal)` and `Seek(DateTime)` (ADR-80);
  `PROPER` (ADR-83); CodeBase's `CBnnnnn` collations (ADR-84); collated Unicode keys (ADR-85);
  Visual FoxPro's GENERAL on its thirteen code pages (ADR-86) and all fourteen of its named
  collations on the 51 pairs it builds (ADR-87, 88).
- **Fixed to Visual FoxPro, by the VFP oracle:** a `'T'` key is VFP's conversion, deciphered from
  100 422 keys, where the reference's bitmap is one unit off on some seconds of other days (ADR-78);
  `GetDateTime` reads a `'T'` to the second (ADR-79); `MOD` by zero and `SQRT` below zero raise, with
  VFP's laziness in `IIF`/`AND`/`OR` (ADR-81); a null operand of a VFP function answers null, which
  closed **a wrong record set** (ADR-82).
- **Refusals made real or kept:** ADR-42's date-picture refusal had never been written, and a `DTOC`
  tag answered queries wrongly — **a wrong record set** (ADR-74); `DATE()`/`TIME()`/`RECCOUNT()` tags,
  compressed-data tables (ADR-56) and `CB00004` (ADR-84) stay refused and documented.
- **Documented** (7a-14): every kept divergence a caller can meet is in `README.md`'s "Differences
  from CodeBase" and in the XML docs of the API that meets it. Eleven public members were documented
  in `<remarks>`, which docgen drops; now `<value>`.
- **Process:** nothing made public for a test (ADR-67); the unit tests run without tiered
  compilation (ADR-68) and under a watchdog that ends a looping mutant (ADR-70); the VFP oracle runs
  unattended from the host (`run-in-vm.ps1`, 7a-6).
- **Corpus:** C-generated `LONGNAME`, `FLAGS30`, `RECNOTAG`, `DTMILLI`, `WSTR`, `CBCP1250`,
  `CBCP1252`, `CBCP850`, `WGEN`; VFP-generated `VFPTIME`, `VFPBAND`, `VFPPROP`, the thirteen `VFPG`
  and fifty-one named-collation oracles, and `vfpfunc.prg`'s second run. Every addition left the
  existing files byte-identical.

## Deviations from the design

- **7a was not in the original plan.** `DIVERGENCES.md` was added at the user's request on
  2026-10-31, after sub-step 3 found the optimizer never uses collated tags, and 7a grew from it into
  fifteen sub-steps, each designed and planned first. It also broke the plan's "no new corpus cases",
  by addition only and at the user's call.
- `tests/CodeBase.Net.Golden` changed twice against the plan's gate, both decided by the user: two
  golden tests that exercised library paths nothing else called now go through the library's own
  path, with the same expectations (sub-steps 5 and 7).
- Mutation runs on sub-steps 7a-9 onward were hand-placed only, at the user's call; `mutate4csharp`
  ran at the close.

## What this step proved

Backed by passing assertions now:

- Each F1–F4 rule at its own level — the decomposer's plans, the executor's sets, the result
  cursor's moves, keys from values, the evaluator's kernels, the tag cursor's searches — with the
  golden layer unchanged as the witness that they match the reference.
- Visual FoxPro's own answers where CodeBase has none: its datetime key on every second of a day and
  sampled across six days (`VFPTIME`); `MOD`/`SQRT`/null through its function band (`VFPBAND`);
  `PROPER`'s word rule over every byte (`VFPPROP`); its GENERAL weights on thirteen code pages and its
  named collations on fifty-one, every key rebuilt and every table equal to a fresh recovery.
- CodeBase's own: long field names, the feature flags read on `0x31` only, `RECNO()` keys, `'7'`,
  `'W'`/`'O'`, `CBnnnnn` collations and collated Unicode keys, each from a C-generated case.

Without an oracle, by decision: ADR-53's, 61's and 69's reference defects not replicated (gated by
full-scan equivalence and the corpus dumps that witness both readings); the prefix seek on a collated
wide tag (ADR-85).

## Deferred

- The optimizer's five further ways to answer a term by a tag, and equality on a collated tag as an
  untrusted candidate set: `PORTING-PLAN.md` §2.3.
- OLE-DB key types: out of scope (`PORTING-PLAN.md` §2.2).
- ADR-63's tag creation: `WRITE`.
- `crap4csharp`'s members above 8.0 that stay below 100%, listed with their reasons in `STATE.md`.
- **Unchecked against the reference:** a backwards `Skip` from a record the tag lacks, whose key
  sorts above every key, reports `Bof` and leaves the cursor past the end. The reference may instead
  step back onto the last entry (`tfile4go`, then `tfile4skip(-1)`). Found by the surviving mutant
  `TableTagCursor.cs:553`; not changed without a witness.

## Tools

The final `crap4csharp` and `mutate4csharp` runs were made, and their numbers are the ones `STATE.md`
explains. `crap4csharp`: 750 members, 66 above 8.0, 10 at 0%, every
one of the ten CC 1 and accounted for (`close.txt`, against `baseline.txt`'s 690, 79 and 96).
`mutate4csharp`: `QueryExecutor.cs` 3/3, `QueryDecomposer.cs` 57/59, `Query.cs` 66/68, and
`TableTagCursor.cs` 67/94 at first — eleven then killed by nine new component tests, 78/94. Of the
twenty left, seventeen are equivalent; two (`Synchronize` ending a search) need a second tag the
in-memory image cannot build; and one is an open question about the reference (under Deferred).

## For the next step

Step 014, `EXPR-ALIAS`: a field of another open table in an expression. Its risk is the optimizer,
which must send such a term to the per-record check and never to a tag — and `TagEligibility`,
`QueryDecomposer` and `ResidualFilter` now have unit tests at their own level to extend rather than
only the golden layer.
