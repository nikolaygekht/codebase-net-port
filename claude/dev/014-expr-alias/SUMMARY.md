# 014-expr-alias — summary

Written when the step closes. **Assume this is the only file from this folder anyone reads again.**

**Outcome:** abandoned 2026-11-24, before any design was written  ·  **Gate:** not run — nothing was
built  ·  **Commits:** the one recording this
**Capability advanced:** none. `EXPR-ALIAS` is folded into `RELATE` (`PORTING-PLAN.md` §5, ADR-89).

## Why it was abandoned

The step was to let an expression name a field of another open table (`ALIAS->FIELD`), ahead of
relations (ADR-62). Researching it before the design found that the reference's query refuses a filter
naming a table outside its relation tree (−710, `relate4verifyExpression`, r4relate.c:4024-4052), and
the user chose to refuse it the same way. A tag naming another table is refused with −510, and the
expression engine is internal (ADR-51). With both refusals in place nothing a caller can reach would
evaluate another table's field: the step would have changed a refusal code and added code nothing
runs. The user decided to bring multi-table relations into v1 instead, with expressions over several
tables as part of them (ADR-89).

## What it established, for `RELATE`

Decided by the user and recorded in ADR-89: a query over a table outside the relation refused (−710);
an alias two open tables share refused as ambiguous; the alias is the opened name's stem, blanks to
`_`, matched without regard to case. Found in the port: `SubtreeMatch.SameField` identifies a field
without its table, which becomes a wrong-record-set risk the moment a field may belong to another
table (ADR-89).

The reference's alias resolution, read for this step and to be written into `specs/RELATIONS.md`
(and `EXPRESSIONS.md` where it is the parser's): the alias must follow the name immediately, `->` or,
in S4FOX, `.` (e4parse.c:2357-2378); an unknown dotted alias falls back to a field of the current
table, so `.NOT.`/`.AND.` survive; an unknown `->` alias ends at −210 through −420
(e4parse.c:2252-2272, d4field.c:111-112); `getData4fromName` walks the open `DATA4` handles by alias,
then by file name (C4CODE.C:2694-2787); a field of another table reads that table's record buffer as it
stands, blank after open or at end of file (e4functi.c:597-620, D4OPEN.C:449-458, d4go.c:450-479);
`DELETED()` and `RECNO()` ignore any alias (e4parse.c:513-520, :736-761); and the optimizer never
matches a field of another `DATA4` to a tag, a second handle on the same file included
(r4log.c:176-190).

## Deferred

Everything, to `RELATE`.

## For the next step

`specs/RELATIONS.md` first, then `RELATE` cut into steps along the seams it finds.
