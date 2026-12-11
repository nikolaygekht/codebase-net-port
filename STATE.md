# Project state

**Updated:** 2026-12-10 · **steps 015 and 016 are closed** — the relation tree with its settings and expressions over several open tables (015), and positioning a child from its parent's record, `RelatedTable.Position()` and `RelationNode.PositionChildren()` (016). The user's decisions are ADR-92 to ADR-96. 3425 unit (1 skipped, run on two threads while a user process shares the CPU) and 2511 golden green. Both are committed and pushed. Next: step 017, navigating the tree. Record: [`claude/dev/016-child-positioning/SUMMARY.md`](claude/dev/016-child-positioning/SUMMARY.md).
Before it, 2026-11-24: **step 013 is closed, and multi-table relations come into v1** (ADR-89): step 014 (`EXPR-ALIAS`) was abandoned before design, since with the reference's refusals nothing a caller reaches would evaluate another table's field; `RELATE` absorbs it, `specs/RELATIONS.md` is written, and the capability is cut into steps 015-021.
The last session changed the process, not the library: `ub-mode`'s rules adapted into
`DEV_APPROACH.md` (ADR-60), and `tools/` fetching Microsoft's `crap4csharp` and `mutate4csharp`,
run after each sub-step and before a step closes (`DEV_APPROACH.md` §4). Their first run audited
steps 001–011 into step 013's [`AUDIT.md`](claude/dev/013-coverage-audit/AUDIT.md) — the clean-up
that follows 012, before anything new. Development moved to native Windows; the generator builds there, now with
zlib, and regenerated the corpus byte-identical. Done in 012 so far: compressed memo entries read
(ADR-55), compressed-data tables refused at open (ADR-56), `Seek` by text only on character tags
(ADR-58), a race in the engine's table list fixed, the suite run in Release with the timed gates
alone (ADR-57), and the query refusals each witnessed by case `QRYGATE` — which found that **the
reference answers queries with GENERAL tags and gets them wrong**: its refusal is compiled out. The
port keeps refusing them, a divergence by decision (ADR-59). Then `.NOT.` over a null, which
returned the null records as well and now does not, and the reference's sticky `isNull` witnessed
by a second, fresh-per-record reading of every field expression and not replicated (ADR-61).
Record: [`claude/dev/012-p1-tails/STATE.md`](claude/dev/012-p1-tails/STATE.md).
Then the tag-context parse: the port resolved a tag's expression as a filter, so a bare memo tag
could match a memo term the reference never lets it answer; both length rules now apply, witnessed
by parsing with real tags. Then the tags themselves, in cases `TAGCTX` (machine) and `TAGGEN`
(GENERAL): **the reference's `i4tagAdd` writes a GENERAL tag over `DESCEND` with a key length it
then refuses to open** — `i4create` re-parses once the collation is set and `i4tagAdd` does not — so
both cases are built by `i4create`, and the writer will follow it on every path (ADR-63). The port
keyed such a tag the opposite way to the reference and threw; now it collates inside the conversion
and copies, and a `DESCEND` tag is sought by its plain text, which the reference never manages
(ADR-64). Then the reference's open-time check, which the port lacked: a tag whose expression
resolves to another key length than its header's is refused (E84901) — `TAGBAD` is the file
`i4tagAdd` writes and the reference refuses, and the port refuses it too. Designing it found a memo
under GENERAL resolved at half the cap, now applied. Then `UPPER`/`LOWER` by the table's own code
page (ADR-65): the reference follows the host's, and the port changed only `a`–`z` — byte by byte,
which in a multi-byte table also broke characters whose trail byte equals a letter. An unmarked table
keeps ASCII unless the host names its encoding. Gated by Visual FoxPro's cp1251 keys. Closing it
found that `Seek` found **nothing** in a tag over a nullable field — the search lacked the `0x80`
byte the keys begin with — now fixed and gated, along with the candidate tag's exception. The first
full `mutate4csharp` run: 91 mutants killed, 8 left, all explained. Next: step 013.
**Before it, step 011
closed: `QUERY` is done, and it is the library's headline feature.** A filter over one table becomes
a record set produced by seeking indexes instead of reading them. `dotnet test` green on **3262
tests** (801 golden, 2461 unit), up from 1909 at the start of the step, and **no existing corpus file
changed at any point** — the three `*.query.dump.txt` files were pure addition.

```csharp
table.SelectTag(table.Tags["NAME"]);
Query q = table.Query("UPPER(NAME) = \"SM\" .AND. SALARY > 50000");

for (GoResult go = q.Top(); go == GoResult.Ok; go = q.Next())
    Console.WriteLine(table.GetString(name));

int howMany = q.Count;      // reads no record at all when the tags answer the whole filter
```

**Three gates that fail differently, and all three green.** Full-scan **equivalence** on every filter
in both tag scopes, which needs no reference at all; the reference's **own answers at five depths**
over 81 filters — including the candidate bitset *before* residual filtering, and a **depth 0** taken
with the reference's own optimizer switched off; and **counted work**, because every correctness
check in the suite passes on an optimizer that never optimizes.

**Risk R12 — "the optimizer returns a wrong record set" — is retired, and it was real.** The gates
caught one three times.

- **The reference inverts a range bound.** `K_INT > 0 .AND. 4 > K_NUM` returns
  **{3, 9, 11, 12, 14, 15}** optimized and **{5, 6, 8}** scanned — *disjoint*. Its four reflection
  sites test an assignment rather than a comparison, so the port implements the intent (**ADR-53**).
  Witnessed, not inferred, because every filter is dumped twice.
- **A collated tag lost six records.** `K_TEXT > "M"` dropped `alpha`, `cafe`, `café`, `Æther`,
  `æon`, `aeon` — each begins with a byte above `M`'s and each collates below it. A filter's
  comparisons are defined in byte order and a collated tag is not, so answering one from the other
  swaps the question. **ADR-54** supersedes ADR-52's collation half: refused in both scopes.
- **A shared-buffer alias** in the key converter, which nothing before merging could expose, because
  a range with two ends is the first thing that holds two comparands at once.

**The first two were found by gates the other half of the suite is blind to** — the defect by dumping
every query twice, the collation by an expectation that owes the reference nothing. That is the
step's transferable lesson, along with the reorder: the merge algebra was moved to land **after** the
record sets were green, which is why it went red the instant it was wrong.

**Four spec corrections**, each of which would have cost something: the `.AND.` fold is an
**intersection** and the source's own comment beside it says otherwise (§6.4); the type gate is a
**blacklist of four**, so date and logical tags are eligible where its comment names three (§3.4); a
leaf's set does not depend on the connective above it, so one routine replaces four (§6.5); and the
partial-string widening is complete rather than asymmetric (§4.4). §12 items 1, 2 and 3 are resolved
and item 7 is narrowed twice.

**The omitted go-around is settled by measurement, not preference.** A selectivity sweep over
`PERF10K`: 0.1% of the table costs **0.001×** a full scan, 10% costs 0.101×, and the crossover is at
**total** selectivity, where the loss is **1.2%** — the descent and the leaf walk, about 121 reads of
10 121. The go-around could recover at most that.


**One fix landed after the step closed.** A field qualified by the table's **own** name —
`CDXEXPR->K_NUM` — was refused as an unknown field, in filters and tag expressions alike, because
neither compile path passed the alias set to the scanner (the reference reads it there,
`e4parse.c:2357-2417`). One argument in each of two places. It also found that the query tests'
harness carried its **own copy** of the compile path, so the suite stayed green while the real one
was broken; it goes through `Table.CompileFilter` now, which is what a harness should have been doing
all along. **3262 tests green** (801 golden, 2461 unit).

State only: what is ready, what changed last session, what is next. Decisions and their reasoning
live in [`claude/ARCHITECTURE-DECISIONS.md`](claude/ARCHITECTURE-DECISIONS.md); per-capability status
and gates in [`claude/PORTING-PLAN.md`](claude/PORTING-PLAN.md) §5.

---

## 1. What is ready

**The library answers a query.** A filter over one table becomes a record set produced by seeking
its indexes rather than reading them, which is what the whole port exists for — and beneath it a DBF
can be read whole, its records read in an index tag's order, and the read path is cached.
`net/CodeBase.Net.sln` builds six projects — `CodeBase.Net` (**no NuGet dependencies** by design,
ADR-17), `CodeBase.Net.Tests`, `CodeBase.Net.Golden`, `CodeBase.Net.TestUtils`,
`CodeBase.Net.Benchmarks` and `CodeBase.Net.Profiling` — and `dotnet test -c Release` is green on **5110 tests**,
1834 of them golden (3276 unit, 1 skipped).

**Since 2026-12-10 tables can be related** (`RELATE`, steps 015-016). The API is in parent/child words:

```csharp
var relation = new Relation(orders);
RelatedTable customer = relation.AddChild(customers, "CUST_ID", customers.Tags["CUST_ID"]);
orders.Go(5);
relation.PositionChildren();      // or customer.Position() for one child
```

- **What a relation does.** It puts each child on the record its parent names, by tag or by record
  number, as `Exact`, `Approximate` or `Scan` (its first match). A miss is handled as `Blank`, `Skip`
  or `Terminate`.
- **`MatchLength`** follows CodeBase's arithmetic.
- **Expressions may name another open table's field.** `ALIAS->FIELD` reads that table where it
  stands; `Table.Alias` can be changed for a self-join; a one-table query or a tag naming another
  table is refused.
- **Differences from CodeBase:** ADR-92 to ADR-96. Navigating a tree as a joined row set is step 017.

**Since 2026-11-12 it also reads** CodeBase's long-field-name layout (ADR-72), tags over `RECNO()`
(ADR-73), the `'7'` datetime with milliseconds (ADR-75), and the `'W'`/`'O'` UTF-16 fields with
machine-ordered tags, text seeks and `STR()` (ADR-76, ADR-77) — each gated by a new corpus case
(`LONGNAME`, `FLAGS30`, `RECNOTAG`, `DTMILLI`, `WSTR`). A tag keyed through the date picture is refused
until the picture is chosen (ADR-74), closing a wrong record set. Since 2026-11-15 `MOD` by zero and
`SQRT` below zero raise `ExpressionEvaluationException` as VFP does, an expression evaluates only what
VFP evaluates — the chosen `IIF` branch, `.AND.`/`.OR.` left to right up to the deciding operand — and
the VFP-only functions answer null for a null operand (ADR-81, ADR-82; case `VFPBAND`). `PROPER`
is the fourteenth of them (ADR-83; case `VFPPROP`). And an index collated by one of CodeBase's own
`CBnnnnn` collations opens and is sought — Croatian and Spanish (simple, one-for-one), Avaya, and
GENERAL by name — except `CB00004`, read from disk tables no index carries (ADR-84; cases `CBCP1250`,
`CBCP1252`, `CBCP850`). A `W` or `O` tag under GENERAL or Avaya opens and is sought too (ADR-85;
case `WGEN`). And `GENERAL` is VFP's on every code page VFP has it on — thirteen, cp1250 among them,
which CodeBase refuses — with weights recovered from VFP's own keys (ADR-86; the `VFPG` cases).
Visual FoxPro's fourteen named collations are read on the 51 (collation, code page) pairs VFP builds
(ADR-87, ADR-88). **Every place the library answers differently from CodeBase is documented** in
`README.md`'s "Differences from CodeBase" and in the XML docs of the API that meets it (step 013,
closed 2026-11-24).

```csharp
using var engine = new CodeBaseEngine();
using Table table = engine.OpenTable("employee.dbf");

table.SelectTag(table.Tags["NAME"]);                  // or leave it, for record-number order
Query q = table.Query("UPPER(NAME) = \"SM\" .AND. SALARY > 50000");

for (GoResult go = q.Top(); go == GoResult.Ok; go = q.Next())
    Console.WriteLine(table.GetString(table.Fields["NAME"]));

int howMany = q.Count;      // reads no record at all when the tags answer the whole filter
```

Each term some tag's key expression can answer becomes a seek; terms over one tag merge into one
range so the tag is seeked once; the record-number sets combine; and only the terms no tag could
answer are evaluated, on the candidates that survive rather than on the table. A filter nothing can
be seeked for still works and reads every record, which is what a table scan is. Measured on 10 000
records: a filter matching 0.1% of them costs **0.001×** a full scan's reads, 10% costs 0.101×, and
the crossover is at *total* selectivity where the loss is 1.2%.

`CodeBaseEngine.QueryTagScope` chooses which tags may answer: `Compatible` uses only the ones the
reference would, which keeps its record sets comparable; `AllSeekable` adds the integer and currency
tags it refuses. Filtered, unique and **collated** tags are refused in both — the first two because
they index a subset rather than the table, the third because a filter's comparisons are in byte order
and a collated tag's keys are not (**ADR-54**). The reference, as built, *uses* collated tags and
returns the wrong records, so there the port diverges on purpose (**ADR-59**).

```csharp
using var engine = new CodeBaseEngine();
using Table table = engine.OpenTable("customer.dbf");

for (GoResult go = table.Top(); go == GoResult.Ok; )
{
    FieldDefinition name = table.Fields["NAME"];
    string text = table.GetString(name);     // decoded, trailing blanks kept (ADR-21)
    if (table.Skip(1) != SkipResult.Moved) break;
}
```

Opening a table reads its header, its stored descriptors and its resolved field table, and opens the
memo file beside it when the header declares one. It resolves the code page mark: `CodePage`,
`CodePageNumber` and `CodePageByte` answer for all 26 marks Visual FoxPro documents, without needing
an encoding provider (ADR-19, ADR-20). Moving the cursor reads one record, and the typed accessors
read fields out of it — `GetString`, `GetRawBytes`, `GetBoolean`, `GetInt32`, `GetDouble`,
`GetDecimal`, `GetDate`, `GetDateTime`, `IsNull`, plus `Deleted`, `Eof` and `Bof`. Memo fields answer
too — `GetMemoBytes`, `GetMemoString`, `GetMemoLength`, `GetMemoBlock`, `GetMemoType` — in both
reference encodings.

**The production index opens with the table, and a tag is an order the cursor can follow:**

```csharp
FieldDefinition name = table.Fields["NAME"];
Tag byName = table.Tags["NAME"];          // Table.Tags is empty when the header declares no index

table.SelectTag(byName);                  // Top, Bottom and Skip now move through the tag
for (GoResult go = table.Top(); go == GoResult.Ok; )
{
    string text = table.GetString(name);
    if (table.Skip(1) != SkipResult.Moved) break;
}

// or per call, leaving the table's mode alone:
for (GoResult go = table.GoFirstIndexed(byName); go == GoResult.Ok; go = table.GoNextIndexed(byName))
    Console.WriteLine(table.GetString(name));
```

Both forms share one cursor per tag, so a walk started with either continues with the other. A tag's pad
byte is **derived** from the table's field descriptors when its expression is a bare field name (ADR-28);
the reader below stays `internal`.

`CodeBase.Net.Cdx` reads both file shapes — a compound file through its tag directory, and a
single-tag `.IDX` whose tag is named after the file — then tag headers, interior nodes with their
big-endian pointers, and **bit-packed leaves**. Walking follows the leaf chain in either direction and
inverts for a descending tag. Machine and `GENERAL` collation both read; a `GENERAL` tag needs no
weight table, because reading a key never computes one.

**And a table can be asked where a value is**, which is what the whole read path was for:

```csharp
table.SelectTag(table.Tags["NAME"]);

table.Seek("SMITH");             // exact, whole key: Ok or NoRecord, and a miss lands on nothing
table.SeekPrefix("SMITH");       // SMITH, SMITHSON, SMITHERS alike
table.SeekAtOrAfter("S");        // Found | After | Eof -- positions on a neighbour by design
table.SeekAtOrBefore("S");       // Found | Before | Bof -- a range's other end

while (table.SeekNext() == GoResult.Ok)
    Console.WriteLine(table.GetString(name));
```

**One method per behaviour.** Whether a miss repositions, and whether a short value is a prefix, are
each a choice of method rather than a status code to read or a trailing space to remember. `Seek` also
takes a `double`, an `int`, a `DateOnly`, a `decimal` and a `DateTime` where the tag's keys are of that
kind, and refuses by name where they are not (ADR-58, ADR-80).

Behind it: the `COLL4ARR.C` weight tables for cp1252, cp437 and cp850 **copied verbatim**, every
numeric transform including `t4dblToFox`'s `-0.0` wraparound, the `GENERAL` head-and-tail key with its
expansions, and the empirical `flags4dateTime` bitmap. Collated tags are checked against the table's
code page, because `GENERAL` names a sort order and not a table.

`TagCursor` still offers the same five operations over raw key bytes underneath, and `Synchronize` now
**descends** to a record's position instead of walking to it.

**And the read path caches its blocks**, which is what step 009 was for:

```csharp
using var engine = new CodeBaseEngine
{
    BlockCache = BlockCacheMode.Always,   // Off | WhenExclusive (default) | Always
    BlockCacheBlocks = 2048,
};
…
table.Refresh();                          // forget what was cached and re-read this record
int dropped = engine.DropCachedBlocks();  // or table.DropCachedBlocks(), for one table
```

A hash-addressed pool of fixed-size windows decorates `IRandomAccessSource`, so **one pool serves a
table's data, index and memo alike** — which is where the reference caches, and the only place that
catches a walk, whose reads are 96% DBF (ADR-36). It is optional on the reference's own three-valued
policy, and **the default caches nothing**: no file this port opens excludes other writers yet, so
`WhenExclusive` evaluates to "cache nothing" and **starts caching by itself when `LOCKING` adds deny
modes** (ADR-37). Eviction is a pure class in the C's own priority order — `other`, `dataLow`,
`indexLow`, `dataHigh`, `indexHigh` — so a table scan cannot evict the index tree (ADR-39).

**The library states a threading contract and detects its breach.** Not concurrently, not one thread:
no two operations against one `Table` at the same time, which is ADO.NET's contract for `DbConnection`.
An interlocked claim on each of `Table`'s 22 entry points turns a missing caller lock into an exception
rather than a wrong record set — **a smoke alarm, not a fire door** — and the library's one real lock
sits inside `BlockCache`, because the engine's pool is shared and two tables of one engine queried in
parallel is ordinary (ADR-41).

**Performance can be re-measured by anyone.** `net/benchmarks/CodeBase.Net.Benchmarks` on
BenchmarkDotNet over the committed `PERF10K`, and `CodeBase.Net.Profiling`, a single-process driver an
external profiler can watch that prints reads, `Length` queries and cache hits per operation. The
speed-up itself is gated in the suite at 2× (ADR-40). **Run them natively on Windows, never through
`/mnt/d`** — the same seek costs 9.2 µs natively and 1.58 ms across the 9p bridge.

**Everything is gated against the C library's own view, with nothing skipped.** On the table side: all
twelve corpus tables, every record, every field, and every memo value. On the index side — counted at
step 006, so **a floor**: `CDXTIME` has joined the corpus since, taking the dumps to 25 tag headers and
166 blocks — **22 tags, 3364 keys, 155 blocks and 3425 block entries** — including each leaf entry's stored duplicate and trail
counts, so the bit-packing is checked as an encoding and not only through the keys it rebuilds. Seeking
adds **206 recorded search cases, 104 seek-next runs and 3364 exact-pair assertions**, plus properties for
the three operations the C library does not have. Navigating a table by index adds **3364 records reached
through 18 tags, with every field of every one checked against that record's own dump** — through both
surfaces, in both directions. **Compressed memo entries** are read too, since step 012, gated by
`CMPMEMO` (ADR-55, superseding ADR-23).

**`test-files-generator/`** builds and runs end to end (Windows/MSVC):

```bat
build-lib.bat     :: 137 TUs -> obj\codebase.lib   (~2 min; ~1.4 s incremental)
build-gen.bat     :: src\*.cpp -> bin\testgen.exe
bin\testgen.exe   :: -> bin\out\
copy-corpus.bat   :: -> ..\net\corpus\
```

**`net/corpus/`** — thirteen cases, six of them indexed. Each table has a `<NAME>.dump.txt` and each
index file a `<NAME>.cdx.dump.txt`, both written by the C library:

| File | Version | Covers |
|---|---|---|
| `DB3TYPE.DBF` | `0x03` | dBase III / FoxPro 2.x set `C N D L`, no memo |
| `VFPTYPE.DBF` | `0x30` | every non-memo VFP type `C N F D L I B Y T` |
| `F2XMEMO.DBF` + `.fpt` | `0xF5` | FoxPro 2.x memo, 10-byte ASCII memo reference |
| `VFPMEMO.DBF` + `.fpt` | `0x30` | memo + binary types `M X G Z`, 4-byte reference, payloads straddling an FPT block boundary |
| `VFPNULL.DBF` + `.fpt` | `0x30` | nullable fields, the hidden `_NullFlags` descriptor, and the memo/null interaction |
| `CP1251.DBF` + `.fpt` | `0x30` | a marked code page, single-byte (byte 29 = `0xC9`) |
| `CP936.DBF` + `.fpt` | `0x30` | a marked code page, multi-byte (byte 29 = `0x7A`), characters cut in half |
| `CDXBASE.DBF` + `.cdx` | `0x30` | **ten tags, one block each** — one per key shape: prefixes, blanks, descending, duplicates, unique, sub-`0x20` bytes, numeric, `-0.0`, date, integer, filtered |
| `CDXDEEP.DBF` + `.cdx` | `0x30` | **three levels deep** — 600 records, 55 leaves under two levels of branch, full leaves, equal keys across block boundaries, and one **descending** tag so a backwards walk crosses blocks |
| `CDXCOLL.DBF` + `.cdx` | `0x30` | **machine beside `GENERAL`** over one cp1252 field: `keyLen` 20 and 40, pad `0x20` and `0x00`, accents and the `œ`/`ß`/`þ` expansions |
| `IDXONE.DBF` + `.cdx` + `.IDX` | `0x30` | **one tree in both file shapes**, the `.IDX` derived and verified by walking both (ADR-25) |
| `CDXTIME.DBF` + `.cdx` | `0x30` | **256 datetimes**, built in step 008 so real keys could check the 10802-byte `flags4dateTime` copy |
| `CDXEXPR.DBF` + `.cdx` + `.fpt` | `0x30` | **the expression case, step 010** — 16 records, **22 tags** whose keys are not bare fields, the corpus's only `H` field, a deleted record, and a tag over a nullable field. Beside the usual dumps it carries `CDXEXPR.expr.dump.txt`; `FUNCTIONS.dump.txt` sits next to it |

Beside them, `net/corpus/benchmark/PERF10K.DBF` + `.cdx` (610 456 + 304 640 bytes): a 10 000-record
table with a `C(20)` and an `N(12,2)` tag, **benchmark data and not a gate** — no `.dump.txt`, no golden
test, and invisible to `Corpus.TableNames`, which is not recursive.

And `net/corpus/vfp/` — **produced by Visual FoxPro 9, not by CodeBase** (ADR-44), one directory
down for the same reason as `benchmark/`: `VFPFUNC.DBF` + `.CDX`, 16 records and **18 tag groups of
which 17 are live tags**, one per function CodeBase refuses; and `VFPFVAL.DBF`, 77 constant
expressions stored in fields of their own type. The **files** are the oracle — the C library cannot
dump a VFP-built CDX at all — with `*.vfp.dump.txt` beside them as provenance.

Regeneration is byte-identical, index files included; the VFP corner's `.cdx` version counter is the
one exception, and is assert-and-mask.

**Documentation:** seven format specs **plus
[`QUERY-OPTIMIZER.md`](claude/specs/QUERY-OPTIMIZER.md)**, the porting plan, the development approach
and the decision log. `EXPRESSIONS.md` gained §5.1 (the 35-function set and the absence of
arithmetic) and §7.7 (the 47 comparison rows), and had §7.3's date-format claim corrected — it said
the default picture was set outside this source drop; it is at `C4CODE.C:1126`, which
`API-ERRORS.md` had cited all along.
**`claude/specs/QUERY-OPTIMIZER.md` now exists** (2026-09-03), so every in-scope subsystem has a
source-cited spec and **risk R13 is retired**. Step 011's design pass then corrected it in three
places: §4.4 gains the slot table showing **which two operator branches widen a short constant and
why exactly those**, plus the argument that the widening is *exact* rather than a safety margin;
§7.3 gains the finding that `log4true` reads the wrong two positions and is conservative as a result;
§11.1 and §3.4 now point at **ADR-52**; and **§12 item 2 is resolved** — the widening asymmetry is
not a second defect.
`EXPRESSIONS.md` §3 and §4 were then corrected against the scanner as it was ported: whitespace is
**three rules and not one** — only the space character counts where a *value* is expected, and the
spec had cited that very site for the opposite claim — an **empty parameter list is empty only when
nothing at all is between the brackets**, and a field name over ten characters is `e4unrecValue`.

---

## 2. This session (2026-12-10), the ones before it, and the four before those

Two steps of `RELATE`, both closed, committed and pushed: 015 as `6e2a3d8` (with `52e834b` before it),
then 016.

**Step 016: positioning a child.** `RELATIONS.md` §3 and §4.4 were re-read against the source first.
The user decided three things up front (ADR-93):
- the API is `RelatedTable.Position()` and `RelationNode.PositionChildren()`, returning nothing;
- children are positioned in the order they were added, where `relate4doAll` walks them in reverse;
- a child left blank leaves its children blank, where CodeBase seeks them by blank keys.

A new corpus case, `RELPOS`, has 5 tables, 24 relations and 4 trees, and records `expr4key`'s key and
where `relate4doOne`/`relate4doAll` put every table. It showed four things the spec lacked:
- a `DESCEND()` tag never matches;
- a negative record number raises −930;
- `expr4double` reads an integer as 0;
- a GENERAL key is cut at its uncollated length.

The user then chose the transform and a miss for the first two (ADR-94).

Then the code. A field of another table is read from that table's record, null flags and memo, under
its claim. `RelationKey` matches `expr4key` on all 133 key lines; `Position` lands where `relate4doOne`
did on all 159 lines; `PositionChildren` matches on the 15 tree lines ADR-93 leaves alone. Every
divergence has its own test. Each sub-step had hand-placed mutations, all caught; two of them first
exposed gaps in the tests, filled. The generator crashed twice, intermittently, while writing
`LONGNAME.query.dump.txt`, which its README now records. The close ran `mutate4csharp` (two survivors killed by new tests, the rest explained) and `crap4csharp`. Then, at the user's request: wide `W`/`O` relations added to `RELPOS` (r24-r26, all agreeing with the reference), a short parent through a `DESCEND()` tag made a prefix (ADR-95, r27), and a VFP probe `vfprelno.prg` run on `VAL()` and record-number relations, from which the user decided ADR-96: an integer is a record number as in VFP, and a non-numeric expression without a tag is refused. 3425 unit (1 skipped), 2511 golden.

**Step 015 designed and planned.** Before the design, `RELATIONS.md` §2.1, §2.3, §2.4 and §7.2 were re-read against the source (§13 updated; §7.2 gained the 32-character alias and that the long-name rule follows the named table). Three decisions went to the user and are ADR-92: `Table.Alias` can be set, unique on assignment, and a table's own name always resolves to itself — otherwise a self-join could name neither handle's fields and `CDXEXPR->K_NUM` would break with a second handle open; the public API says parent and child; a scan child without a tag is refused when its type is set, where the reference dereferences a null. The design keeps a foreign field's owner as `FieldReference.Foreign`, null meaning the compiling table, so no existing compile path changes and `SubtreeMatch` compares owners by reference. Nothing evaluates a foreign field until 016; the paths that could (`Table.Query`, a tag) refuse it with −710 and −510 in the same sub-step that widens resolution. Six sub-steps, gated by `RELTREE`'s dump. Then sub-step 1: the generator case `RELTREE` (`case-reltree.cpp`) — three tables and `RELTREE.relate.dump.txt`, recording `createSlave`, `matchLen`, the setters, alias parses, −510 and −710. Every line matched the spec's reading but one: `ALIAS->RECNO()` is −210, not the parsing table's `RECNO()`, and §7.2 is corrected. Golden gates that count the corpus by hand were raised; 1944 golden green. Then sub-step 2: a field's owner (`FieldReference.Foreign`, null meaning the compiling table), compared by reference in `SubtreeMatch`; `Table.Alias` settable and unique per engine. Both mutation directions caught. 3302 unit (1 skipped) and 1944 golden green; the unit suite runs on two threads while an unrelated `node` process holds the CPU, and `crap4csharp` is owed for the same reason. Then sub-step 3: a qualified name resolves among the engine's open tables (own alias, then the others' — two sharing one refused — then the own file name); a single-table query naming another table is refused (−710), a tag naming one (−510). And the scanner's failures now wait until the parser reaches them, as in the reference's one-pass scan, which golden rows a5 and a6 demanded (`EXPRESSIONS.md` §3). 3323 unit and 1955 golden green. Then sub-step 4: the public tree — `Relation`, `RelatedTable`, `RelationNode.AddChild` with the reference's refusals (a table once per tree, equal result types) and three of its own (another engine, another table's tag, a closed table); every `[create]` row of the dump agrees. 3338 unit and 1980 golden green. Then sub-step 5: `RelationType`, `MissingRecordAction`, and a child's `Type`, `MissingRecord` and `MatchLength` (§2.4), every `[matchlen]` and `[defaults]` line agreeing; two rows (c28, c29) added to `RELTREE` because the existing ones could not tell the null-marker rules from their absence. 3365 unit and 1993 golden green. Then the close: `mutate4csharp` killed 10 of 12 and 9 of 11 at first, four new tests took both files to every mutant killed; `crap4csharp` ran at half the CPU (the user's process keeps the other half, so the unit suite still runs on two threads) and found nothing of the step at 0% once an unread property was removed; `README.md`'s differences gained the step's three. The review at the close found that a renamed self-join handle's own tags would be refused (−510) and fixed it. Step closed: 3369 unit (1 skipped), 1993 golden.

### Before it (2026-11-24)

**Step 013 closed.** Sub-step 7a-14, the documentation pass: `README.md`'s "Differences from
CodeBase" gained every kept divergence a caller can meet that it lacked — ADR-43 with 81/82, 53/59
and where the optimizer scans, 58, 61, 64, 65, 66, 69, 71, 78/79 — and a paragraph for ADR-45/50,
where CodeBase was kept against VFP; the XML docs of `Table.Query`, `Query.Top`/`Bottom` and
`ExpressionOptions.DatePicture` say the same. Found on the way: **eleven public members were
documented in `<remarks>`, which docgen drops** — `Seek(string)` among them, so its ADR-58/64/65/76
text reached no reader of the help; now `<value>`. Then the close: `crap4csharp` over the library
against the step's baseline (750 members, 66 above 8.0, 10 at 0%, every one of the ten CC 1 and
explained; filed as `close.txt`), and `mutate4csharp` on the four files the plan names —
`QueryExecutor` 3/3, `QueryDecomposer` 57/59, `Query` 66/68, `TableTagCursor` 67/94, then 78/94 after
nine new component tests (seeks and steps over index entries naming no record, a skip after `Go`,
the whole value behind a nullable tag's null byte, `DropCachedBlocks` ending a search). Of the twenty
left, seventeen are equivalent, two need a second tag the in-memory image cannot build, and one is a
question about the reference: what a backwards `Skip` does from a record the tag lacks whose key
sorts above every key (`013-coverage-audit/SUMMARY.md`, Deferred). Tests: 3276 unit (1 skipped), 1834
golden. Committed and pushed.

**Then multi-table relations, into v1.** Step 014 (`EXPR-ALIAS`, ADR-62) was researched before its
design, in the reference and in the port. The reference's query refuses a filter naming a table outside
its relation (−710), and the user chose the same; a tag naming another table is −510; and the
expression engine is internal. So nothing a caller reaches would have evaluated another table's field.
The user decided to bring relations into v1 instead, absorbing `EXPR-ALIAS` (**ADR-89**, superseding
ADR-62; also: an alias two tables share is refused as ambiguous). Step 014 is abandoned with a
`SUMMARY.md`. The research found one latent risk in the port, recorded in ADR-89: `SubtreeMatch`
identifies a field without its table. Then [`specs/RELATIONS.md`](claude/specs/RELATIONS.md), written
from r4relate.c, r4log.c and m4map.c, its central sections re-read against the source (§13): the tree,
positioning a slave, the eager positioning of the tree, navigation, the scan join, a query over several
tables, count, sort, and eight defects of the reference. It also found that the single-table `Query`
moves backwards where the reference requires `relate4skipEnable` (E84417), unrecorded until now —
kept, ADR-90; and a positioned slave selects the relation's tag, as in the reference, ADR-91. The
capability is cut into steps 015-021, sort included at the user's call (`§3`). Committed, not pushed.

### Before it (2026-11-15)


**Step 013, sub-step 7a-9: `MOD` and `SQRT` raise as VFP does — and two findings on the way.** VFP's
raising had never been witnessed, so a new oracle script, `vfpband.prg`, ran in the VM before any
design: error 1307 for a zero divisor, 61 below zero. It also showed VFP **lazy** — `IIF` evaluates
only the chosen branch, `AND`/`OR` stop at the deciding operand, left to right — while the port
evaluated every operand and checked a conjunction's residual terms right to left, so the guards VFP
users write would have raised. The user chose a lazy tree walk and a derived exception carrying VFP's
number (`ExpressionEvaluationException`, `ErrorCode.Result`, ADR-81); the residual now checks terms
in written order, which bounds it: **the port raises only where a VFP scan would**. And the thirteen
VFP-only functions dropped a null operand's marking — `ABS(K_NNUM) = 0` admitted the null records, a
wrong record set — now null as in VFP, gated by VFP's own null keys in the new case `VFPBAND`
(ADR-82). No golden value moved, and a residual query costs the same. Process: on a sub-step only
hand-placed mutations, `mutate4csharp` at a step's close (the user). Committed, not pushed.

**Then 7a-10: `PROPER`.** A second new oracle script, `vfpprop.prg`, asked VFP what a word is — 36
named probes and every byte between two letters, under a `PROPER(K)` tag. On 1251 exactly
`0x09`–`0x0D`, `0x20` and `0xA0` begin one; an apostrophe, a hyphen, a digit or a full stop do not
(`O'neil`, `Mary-jane`, `1st Place`, `Mcdonald`). The port tells white space by the character through
the table's code page, as ADR-65 cases (ADR-83); all 292 keys of the new case `VFPPROP` rebuild, and
`VFPFUNC`'s `T_PROPER` is no longer skipped. On the way: a step-012 thread-stress test was now and
then killed by the watchdog in a full run; it runs alone now, in a new non-parallel
`ThreadStressCollection` (the user's call). And a mutation restore that kept an old write time left
a mutant in the Release binaries — `DEV_APPROACH.md` §4 now says to touch a restored file. Tests:
3117 unit (1 skipped), 1442 golden, ten full runs green. Committed, not pushed.

**Then 7a-11: CodeBase's `CBnnnnn` collations.** A tag header's `CB` and five digits is the
reference's collation ordinal, and it names the weights outright, whatever the table's code page —
unlike `GENERAL`. A new C-generator case writes three tables (cp1250, cp1252, cp850) with every byte
alone under each of `CB00002`, 3 and 5–10; the existing corpus regenerated byte-identical. The five
missing weight tables were extracted from `COLL4ARR.C` by script. Four of the collations are
**simple** — one weight per byte, the field's width, trailing blanks weighed — and their weights break
both GENERAL conventions (Croatian `ž` weighs 255, Spanish control bytes 0–15), so the simple
transform and its prefix search are their own. Every key of the 11 new tags rebuilds and is found by
value and by prefix; `CB00004`, CodeBase's disk-loaded slot, is refused (ADR-84). Tests: 3160 unit
(1 skipped), 1550 golden. Committed, not pushed.

**Then 7a-12: collated Unicode keys.** A `W`/`O` tag under GENERAL or Avaya is keyed from the byte
tables: a code unit below 256 weighs as the byte of that number, whatever character that is in the
code page (U+009C expands to OE, U+0153 does not), every unit from 256 up as itself; 16-bit heads,
then `00 tt` tails; only U+0020 stripped, so CodeBase's U+2000 blank is weighed. A new generator case,
`WGEN`, met two reference quirks — `i4tagAdd` reads the character collation for a wide tag, and a
descending collated wide tag crashes the reference's dump — and its every key rebuilds and every
record is found by its text and by a prefix. A prefix is sought by its heads, where CodeBase's own
short seek searches zero bytes and lands on the first key (ADR-85). It also corrected 7a-11: two
golden gates list their index files by hand and lacked the `CBCP*` tables; added, they found a
harness defect, not a library one. Tests: 3174 unit (1 skipped), 1643 golden. Committed, not pushed.

**Then 7a-13: VFP's GENERAL beyond CodeBase's three code pages.** A fifth oracle script ran VFP
under each code page through a `config.fpw` — once the Task Pane's startup dialog was cleared, which
the user spotted — and found GENERAL on thirteen pages and refused on seven. Each table holds every
byte alone and beside two partners, whose nonzero tails tell a tail of zero from none; from those
keys a recovery reads every byte's heads and tails and writes them in CodeBase's own table form, so
they go through the existing transform. VFP's keys rebuild through CodeBase's tables on cp437 and
cp1252, and **not on cp850**: CodeBase keys thorn as one head and a tail where VFP expands it to TH.
The user chose VFP's; `CB00007` keeps CodeBase's. Every key of the thirteen tables rebuilds (ADR-86).
An unrelated `node` process held the CPU at ~95% meanwhile, so the unit suite ran on two threads and
`crap4csharp` is owed. Tests: 3186 unit (1 skipped), 1680 golden. Uncommitted.

**Then 7a-15: RUSSIAN, the first of VFP's named collations** (the user's call). The script took the
collation's name and an every-letter-pair block, the only place a contraction would show. RUSSIAN on
cp1251 and cp866 is GENERAL's layout with no expansion, tails only on `Ґ`/`ґ`, and no contraction —
every letter pair rebuilt. Those tables were 800 KB; the corpus keeps them regenerated without the
pairs, the negative recorded (ADR-87). Tests: 3189 unit (1 skipped), 1686 golden. Uncommitted.

**Then the rest of them** (the user's call, while the CPU stayed busy). A survey script found VFP
builds a named collation on 51 (collation, code page) pairs. A first pass with letter pairs found the
contractions — Czech and Slovak CH, Spanish CH and LL, Nordic AA, Hungarian CS to ZS and DZS — and
three expansions CodeBase's table form cannot hold; the final pass kept two partners and rows aimed
at those, about 1 MB. Both go into weighed sequences beside the tables, the longest match first, and
every key of all 64 oracles rebuilds (ADR-88). Once `node` let go of the CPU, `crap4csharp` ran over both
sub-steps' files and found two members short of a unit test, now written. Tests: 3267 unit (1 skipped),
1834 golden. Committed and pushed: `e2b9e3f`, `047db79`, `c454ab3`, `8421bed`, `2e49e44`.

### Before it (2026-11-14)

**Step 013, sub-step 7a: the collation row decided, and the VFP oracle no longer needs the user.**
The row split three ways (`DIVERGENCES.md` §1): CodeBase's `CBnnnnn` collations to be supported
(7a-11); the disk-loaded `CB00004` refused, since its three tables exist nowhere but on a CodeBase
user's own disk; VFP's GENERAL on other code pages to be tried, by weights recovered from VFP's own
keys (7a-13). Reading `i4init.c` for it found that GENERAL on cp1251 matches no branch in the
reference, to be checked in 7a-13. Then **7a-6**: `test-files-generator/vfp/run-in-vm.ps1` runs an
oracle script in the VMware VM through `vmrun`, credentials from the environment, with a wrapper
that turns an untrapped error into a file and a timeout that kills a hung `vfp9.exe`. Its first job
was the second `vfpfunc.prg` run, now in the corpus: `VFPFUNC` byte-identical, `VFPFVAL` changed in
its three `CTOD` rows only. That made a VFP-written `T` table cheap, so 7a-7 came back, and it
found something: **VFP's datetime key, which CodeBase's authors called undeciphered**, is
`fl(fl(day·86400 + s) × fl(1/86400))` — the seconds times a rounded reciprocal, whose error grows
with the day. Found by testing formulas against all 100 422 keys VFP wrote in `VFPTIME`; it also
reproduces all 256 of CodeBase's `CDXTIME`. The bitmap CodeBase carries is that formula sampled
around 2000 — exact on 2000-01-01, one unit off on a few seconds of 1900 and 2026 and on half of
them before ~1029 and after ~6771, where a seek into a VFP-written tag would miss. `T` keys follow
VFP now (ADR-78), the bitmap stays for `'7'`; and since VFP stores `DTOT(d) + n` one millisecond
short half the time, `GetDateTime` reads `T` to the second (ADR-79). Risk R7 retired. Before it,
the rest of `DIVERGENCES.md` was decided, and five optimizer improvements recorded for later.
Then **7a-8**: `Seek(decimal)` and `Seek(DateTime)` with their positional siblings — a `T` moment
rounds to the second, a fifth decimal or a `'7'` value finer than a millisecond is refused (ADR-80);
every currency and datetime in the corpus, `VFPTIME`'s 100 422 included, is found by its own value.
Tests: 3032 unit (1 skipped), 1438 golden.

### Before it (2026-11-12)

**Step 013, sub-step 7a: `DIVERGENCES.md` gone through with the user, five entries turned into
support.** Each one designed and planned in the step's `DESIGN.md`/`PLAN.md` first, tests red first,
a corpus case where the corpus had none, mutants on both test layers. Commits `ce0ba23`, `d5993f9`,
`3052ead`, `d6979ce`.

- **7a-1, long field names, read** (ADR-72). The feature flags are read on `0x31` only, as the
  reference — the port had misread them on `0x30`. Cases `LONGNAME`, `FLAGS30`.
- **7a-2, tags over `RECNO()`** (ADR-73); `DATE()`, `TIME()`, `RECCOUNT()` stay refused and
  documented. Found on the way: a padded seek value shorter than its key was compared over the key's
  width; now over its own, as the reference (`CDX-FORMAT.md` §7). Case `RECNOTAG`.
- **7a-3, ADR-42's refusal, which had never been implemented** (ADR-74). A tag keyed through `DTOC`
  or `CTOD` answered a query wrongly under the default picture — `DTOC(K_DATE) = "01/01/00"` counted
  2 through the tag and 0 per record. Refused now until `CodeBaseEngine.ExpressionOptions` is chosen.
- **7a-4, the `'7'` datetime with milliseconds** (ADR-75, superseding ADR-32): read, evaluated, keyed
  without rounding. The expression engine already had the type and keyed it through `'T'`'s rounding
  transform. Case `DTMILLI`, 600 keys rebuilt.
- **7a-5, the `'W'`/`'O'` UTF-16 fields** (ADR-76, ADR-77): read (the U+2000 blank kept), keyed and
  sought in machine order, `W` on `0x32` refused as VFP 9's Blob; `STR(W)` narrows by the table's code
  page. .NET's code-page encodings and Windows' `WideCharToMultiByte` disagree on a few punctuation
  code points — U+2000 among them on cp1251 — so a new Windows tool, `test-files-generator/bestfit/`,
  writes the supplement the library carries. Case `WSTR`, which needs a host whose ANSI code page is
  1251.
- **Kept, by the user's call:** compressed data stays refused (ADR-56 reconfirmed — only compressed
  memo entries are read), now documented in `README.md` and on `OpenTable`. OLE-DB types: no.
- `README.md` gained a "Differences from CodeBase" section.

### Before it (2026-11-01)

**Step 013, sub-steps 4 to 7: the code only the Golden layer reached now has tests of its own, and
the tests found defects.** Planned on 2026-10-31 with sub-steps 1–3 (a fresh `crap4csharp`
baseline, the decomposition and the execution tested at their own levels); this session did the rest
but 7a and 8.

- **4, the query's result cursor** — four defects in `Query`, each red first: `Eof`/`Bof` not
  cleared after a step, `Skip(-N)` from past the end stopping short, a step forward from before the
  start in tag order finding nothing, and a top or bottom that found nothing setting the mirror-image
  flags (ADR-69). And a watchdog on every unit test: past one second, or a test's own
  `[MaxRunTime]`, the test process ends, so a looping mutant can no longer leave a process spinning
  (ADR-70). Tiered compilation is off in the unit-test project, which was what made the timed cache
  gates flaky (ADR-68).
- **5, keys from values** — no defect. A `RecordKey.WriteValue` overload, `DoubleOf` and
  `SeekConverter.Field` had no library caller since 012; removed, and the golden every-key gate now
  builds its 3563 keys the way the library does.
- **6, the expression engine** — two defects in `DTOC`: its length was fixed at eight whatever date
  picture was configured, so a longer picture was cut and a filter comparing the cut text admitted
  every day sharing its first eight characters; and a `YYYY` picture wrote the wrong year digits.
  The resolver now takes the engine's options, and `YYYY` is the whole year as `CCYY` is (ADR-71,
  the user's call; the reference writes `87YY`).
- **7, the tag cursor and the public API** — no defect. Every kind of tag sought through the table,
  and one test per public forwarding member (ADR-67). `Table.EnsureOpen` and `Table.CompiledFor`
  had no library caller; removed.

Every sub-step ran `crap4csharp` and `mutate4csharp` over what it touched; each surviving mutant is
either killed by a new test or recorded as equivalent in the step's `STATE.md`. Tests: 2895 unit
(1 skipped), 1133 golden, in Release.

### Before it (2026-10-31)

**012's sub-steps 5a and 5b, added at the user's call.** A corpus case to hold the tag-context tags
began as one table with `G_DESC` added by `i4tagAdd` under GENERAL, and the generator could not
reopen it: `i4tagAdd` skips the re-parse `i4create` makes once the collation is set, so it writes
key length 20 where the open resolves 40 (−310). Comparing the two paths found three more omissions
(`CDX-FORMAT.md` §8.6). Decided: the writer creates every tag the way `i4create` does and takes the
length from the open path's own resolution (ADR-63, `PORTING-PLAN.md` `WRITE`); `original/source/`
stays unpatched. Cases `TAGCTX` (machine: bare memo, nullable memo, `ASCEND`, `DESCEND`, plain) and
`TAGGEN` (GENERAL, cp1252: plain, `ASCEND`, `DESCEND`), every tag by `i4create`; the generator also
stopped treating a nullable tag's seek as an identity. The memo tags matched the port as it stood.
The GENERAL conversions did not: the port converted without the collation, collated the result
again, and threw. Now the conversion collates under the tag and the key is copied, and a tag whose
whole expression is `ASCEND`/`DESCEND` of a string is sought through that transform, machine and
GENERAL (ADR-64). Three mutations, each caught. Then 5c: a tag whose expression disagrees with its
header's key length is refused when first used, as the reference refuses the index (E84901) —
witnessed by `TAGBAD`, the file `i4tagAdd` writes, whose `open.dump.txt` records the reference's
−310. Designing it found a second missing rule, a memo under GENERAL resolved at half the cap (120,
key 240), now witnessed by `TAGGEN`'s memo tags and applied. Two more mutations caught. Then
sub-step 6: `UPPER`/`LOWER` change case by the table's code page through a `CaseMap` built from its
encoding and Unicode's invariant mapping, keeping a character only where its other case is in the
page at the same byte length (ADR-65); an unmarked table maps ASCII unless the host set
`DefaultEncoding`, amended by the user. `VFPFUNC`'s `T_UPPER`/`T_LOWER` keys now rebuild byte for
byte and the oracle's `LOWER` case is gated. `c4upper` turned out to be in the source after all.
And a filter's string literals are now encoded as the table's text is read (ADR-66): they were
Latin1, so a filter over a cp1251 table could not name a Cyrillic value and an unencodable one
silently matched nothing. Then the close: `SUMMARY.md`, the capability table, the index, and the
first full `mutate4csharp` run over `CaseMap`, `ConversionSearch` and `SeekConverter` — four real
survivors killed by new layer-1 tests, eight equivalent or out of scope and recorded. And a defect
found on the way: `Seek` on a tag over a nullable field never found anything, since step 010 — the
query path put the `0x80` byte in front of the value and the seek path did not. Fixed, with a gate
over the corpus's three nullable tags; a candidate tag now reserves no null byte, as in the
reference. Tests: 2622 unit, 1133 golden.

### Before that (2026-10-30)

**The process, not the library.** Robert C. Martin's `ub-mode` rules were read against
`DEV_APPROACH.md` and the ones worth having restated in it, in the phase each belongs to — shape rules
(§3.4), test first and the "returns nothing" check (§4), fix the cause and attack the premise (§6),
commit messages (§7); where they conflict, ours stand (ADR-60). Its own tools read no C#, so
`tools/fetch.bat` and `fetch.sh` clone and build Microsoft's C# ports, `crap4csharp` and
`mutate4csharp`, latest commit, gitignored. First CRAP run over the library: 93 of 663 members above
8.0, 129 at 0% unit coverage, mostly `Queries/` and the evaluator that only the Golden layer reaches.
§4 now runs `crap4csharp` after each sub-step and both tools before a step closes, numbers into the
step's `STATE.md`, no threshold yet. `mutate4csharp` has only been run with `--scan`. That run,
attributed to the step that created each file, became step 013's `AUDIT.md`; 013 is the clean-up
after 012 closes, and the counted query comparison moves to 014 — and then, with `EXPR-ALIAS` put at 014 (ADR-62), to 015. Then 012's sub-step 4, the first
under the new rules: `.NOT.` of a null is false and null, as in the reference — the port negated it
and a filter `.NOT.(K_NNUM = 0)` returned the three null records too — and `CDXEXPR`'s field
expressions evaluated a second time, parsed afresh per record, which shows the reference's `isNull`
carrying a null forward on exactly two of 82 expressions (ADR-61). Then sub-step 5: a tag's
expression resolved for that tag — a bare memo capped at 240, `DESCEND`/`ASCEND` of a string widened
under GENERAL — witnessed by a `[tag context]` section parsed with real tags; and expressions over
several open tables scheduled as their own capability, `EXPR-ALIAS`, step 014 (ADR-62). Tests:
2509 unit, 940 golden.

### And before that (2026-10-29)

**Step 012 opened as `012-p1-tails`** — the P1 capabilities' owed tails in one folder, one generator
trip — and the counted query comparison moved to 013. Development moved from WSL to native Windows.
Done, each with a mutation check: the generator rebuilt with VS 2026 and zlib 1.3.1 vendored
(regeneration byte-identical, `.gitattributes` keeps `.bat` files CRLF so `cmd.exe` parses them);
case `CMPMEMO` and the port reading type-3 memo entries (ADR-55, superseding ADR-23); compressed-data
tables refused at open (ADR-56); `Seek` by text refused on every non-character tag (ADR-58), with
`FoxNumeric`'s first layer-1 tests; `CodeBaseEngine`'s table list made thread-safe (it tore under
concurrent open/close); the suite documented as `-c Release`, the clock gates skipping in Debug and
running in their own non-parallel collection (ADR-57 — the "11.6× Debug" behind ADR-40 was never a
measurement). Then the query refusals: `CDXCOLL` gained a query dump and case `QRYGATE` isolates
each refused kind of tag, and the reference turned out to use GENERAL tags — the refusal at
r4log.c:114-120 is compiled out by d4defs.h:669-673 in every non-testing build, and all six such
filters disagree with its own scan. ADR-59; the decision gates skip those six by a rule read from the
dumps, and `CollationDivergenceGoldenTests` holds the port to the reference's scan instead. Remaining
in 012: null operands, the tag-context parse,
case mapping by code page, and close. Tests: 2493 unit, 937 golden, in Release.

### Earlier still (2026-09-04)

**Step 011 closed and `QUERY` is done** — the record is
[`SUMMARY.md`](claude/dev/011-query-optimizer/SUMMARY.md), and §1 above says what a caller can now
do. **Risk R12 is retired**, and it was a real risk: the gates caught a wrong record set three times.
Gate C came in on exact numbers rather than thresholds — a fully mapped `Count` reads **zero**
records, a fully mapped walk reads **exactly what it returns** — and a selectivity sweep over
`PERF10K` settled the omitted go-around with a measurement: the crossover is at *total* selectivity
and the loss there is **1.2%**.

**Then one fix, and what it found is worth more than the fix.** `CDXEXPR->K_NUM` — a field qualified
by the table's **own** name — was refused as an unknown field, because neither compile path passed
the alias set to the scanner. One argument in each of two places. But `QueryHarness`, the helper every
query golden test compiles through, carried its **own copy** of the compile path: parser and resolver
assembled by hand. So production changed and the tests did not notice, which is exactly how a suite
stays green while the real thing is broken. It goes through `Table.CompileFilter` now, and the only
tests that caught the discrepancy were the two using the public `Query`.

**Gate A landed, and it was right twice on its first run — both times only under `AllSeekable`,
which no reference-backed gate can see at all.**

**The one that matters retires half of ADR-52.** Over `CDXCOLL`, `K_TEXT > "M"` **lost six records**:
`alpha`, `cafe`, `café`, `Æther`, `æon`, `aeon`. Each begins with a byte above `M`'s, so the filter
admits it; `GENERAL` collation sorts each below `M`, so a range seek of the collated tag started past
them. ADR-52 had widened the collation gate arguing the reference's reason was "inert here, because
the two orders never meet in one answer" — **they do not have to**. The filter's meaning is byte
order, the tag is another order, and answering the filter from the tag swaps them, with nothing
downstream to put the records back because a term answered by a tag is never checked again.
**ADR-54** makes collation structural: refused in both scopes, and `AllSeekable` widens the **type
gate only**.

**The other was a crash.** `TagProbe.KeyFor` built a key from what the constant *is* rather than what
the tag's keys *are* — an integer field compared against a number promotes to a double, so eight
bytes of double went into a four-byte integer key. Fixing it by bypassing the key writer then dropped
the null-indicator byte and broke `T_NULL` under the **default** scope, which the reference-backed
gates caught at once.

**And widening the type gate needed a refusal the reference has no equivalent of:** the constant must
be expressible in the tag's key domain **exactly**, because `K_INT >= 2.5` is not `K_INT >= 2`. A
fractional constant against an integer tag falls back to being checked per record.

**Why nothing else could have found either.** Every other gate compares against what the C library
answered, and under `Compatible` a collated tag is refused — so no reference-backed check can say
anything about one. Gate A computes its own expectation, which is why it is the only check that can
be pointed at tags the reference would not use. `PORTING-PLAN.md` §5 called it non-negotiable; it
earned that on its first run.

**Before that in the same session — sub-step 7: a caller can run a query.** `ResidualFilter`, the public `Query`
with both skip strategies, `Table.Query`, `CodeBaseEngine.QueryTagScope` and `ErrorCode.Relate`.
**Depth 4 green on its first run** — 81 filters, record-number order and tag order, counts and
backwards walks — and with it **ADR-53's second divergence is proved**: the port's residual checks
strictly fewer terms than the reference's, because it asks the plan rather than reading two fixed
positions beside each term, and returns the same records on every filter.

**Three of five mutations did not redden, and that is the right shape rather than a gap.** The trust
rule fails in one direction only. Trusting a term no leaf answered loses the records that term would
have excluded (12 tests red), and a count that skips the residual keeps candidates that are not
answers (2 red). Trusting *nothing*, or refusing to split the outer conjunction, only makes the port
check terms the bitmap already answered — which can only agree with it, so no record moves and
nothing can see it.

**Which is why the fully-mapped short-circuit needed its own assertion**, and writing one found that
the per-term rule did not cover it: a filter rooted at an `.OR.` has its leaves recorded against the
comparisons inside it, so asking whether that one term is answered says no even when every part of it
is. Whole-filter and per-term are the same question at two scales, and the coarse one has to be asked
first.

**Two mutations were invalid before they were valid**, both caught by insisting a run distinguish a
build failure from a pass — one read a field while its own initializer was still running. A mutation
that does not execute proves nothing, and an empty failure list looks identical either way.

**One naming change:** the public class is `Query`, so the namespace is `CodeBase.Net.Queries` — a
class cannot share a name with its own namespace, the caller-facing name is the one a reader sees,
and `Expressions` beside it already sets the plural precedent.

**Before that in the same session — sub-step 6: two terms over one tag become one seek.** `ConstraintMerge`, a fold
pass in the decomposer, and a leaf that answers several terms rather than one. **Depth 3 stayed
green**, which is the claim merging has to make, and `MergeGoldenTests` counts leaves, which is the
claim no correctness check can see — a merge that is perfectly correct and never merges passes every
record-set assertion in the suite.

**The reorder paid off twice on the day it was meant to.** Depth 3 went **red the moment merging
landed**, and both causes were real. One helper conflated *which end wins* with *what a missing end
means*, so every conjunction came back too wide. And `TagProbe.KeyFor` returned searches over a
**shared buffer**, so a second call clobbered the first — nothing before merging ever held two
comparands at once, and a range with two ends is the first thing that does. The probe contract gained
the promise that would have caught it, which is the kind a stand-in passes by accident, because it
allocates, while an implementation careful about allocation fails.

**Where the reference shuffles, this groups.** It can only fold *adjacent* children, so it lifts
non-matching leaves into sibling branches until same-tag ones sit together; grouping by tag reaches
the same pairs with no shuffle, because a branch here is an array rather than a list to reorder.

**The corpus was extended to reach the disjunction side, and that was the most productive part.**
Seven filters were added to `CDXEXPR` (43 to 54; only its query dump changed). **The reference does
fold `.OR.` ranges, and its answers are exactly what the cautious fold produces** on all five shapes
— so Decision 9's refusal to build on the untranscribed `bmf4OrOt` now has its *answers* witnessed,
and §12 item 7 narrows a second time. A second filter puts **`doCheck`'s own case** in the corpus and
shows the port needs no such guard: seeking one end and testing the other reaches the same nothing.

**And extending found a gap, whose fix found a bug.** `K_NUM > 0 .OR. K_NUM = 0` did not fold,
because an exact value was only ever treated as sitting *inside* a range and never as extending its
edge. Reading it as a range whose ends have met removed three special cases rather than adding one —
and immediately broke everything, because the unbounded test looked only at the two ends and an exact
value keeps its value in its own field. Two exact values took the path meant for struck-out values
and came back as **everything**. Caught by the population test and depth 3 together.

**And a prediction in the plan was wrong, which the run said out loud.** Omitting the rule that moves
an inclusive bound past a value struck out at it was supposed to cost one record. It costs none: a
range walk that also drops excluded values drops this one whether or not the bound moved first. So it
is a cost and tidiness rule, not a correctness one, gated by the structural assertion and nothing
else. `QUERY-OPTIMIZER.md` §5.4 now says that rather than repeating the reference's implication.

**Before that in the same session — sub-step 5: the optimizer became complete and correct.** `QueryExecutor`
walks the plan, seeks each leaf and folds the children, and **depth 3 is green on all 74 filters
across three tables** — before any residual filtering, so a decomposition error cannot hide behind a
later pass, and before any merging, so what it measures is decomposition, seeking and combination
alone. The port seeks one tag twice where it will later seek once, which is the right answer reached
the slow way. **That is what the reorder after sub-step 2 was for**: the merge algebra lands next
against a gate that is already green, so anything it moves is its own.

**A spec correction that would have cost the whole gate.** `QUERY-OPTIMIZER.md` §6.4 quoted the
reference's own header comment approvingly — an `.AND.` map "marks as true all records which meet
**at least one** condition". The code beside it folds an `.AND.` branch with `f4flagAnd`, an
**intersection**. Built from the comment, the executor would union where it must intersect and return
far too many records. The comment's parenthesis is the true half: an `.AND.` branch is a superset
because an unoptimizable conjunct was dropped, and the residual check removes what it would have
excluded.

**One routine where the reference has four**, and the reason narrows an open risk. Every leaf starts
from a **freshly zeroed** bitmap, so the mode that picks between the and-side and or-side routines
chooses *how* a leaf's set is computed and never *what it means* — a leaf's set does not depend on
the connective above it. Now §6.5, and it **narrows §12 item 7**: `bmf4OrOt` being untranscribed
cannot affect evaluating a leaf, only merging two `.OR.` leaves on one tag.

**And one thing recorded rather than replicated.** A leaf proved empty short-circuits asymmetrically:
under an `.AND.` the set stays empty, which is right; under an `.OR.` **every record succeeds**, which
under the reference's own or-semantics would turn the query into the whole table. Reachability is not
settled and no corpus case reaches it, so §6.6 records it to stop anyone reproducing it deliberately.

**Before that in the same session — sub-step 4: a constraint reaches its records.** `ITagProbe`, `TagProbe`,
`RecordSet`, `ConstraintSeeker`, and the **first end-to-end signal** — 41 single-leaf filters (24 on
`CDXEXPR`, 9 on `CDXBASE`, 8 on `CDXDEEP`) reaching exactly the records the reference's bitmap holds.
The fake and the real probe are held to **one contract test run against both**, because a stand-in
that reported the end of the keys one entry early would make every layer-2 test above it confidently
wrong.

**The seam is stored order, not tag order**, and that is the whole of what `TagProbe` decides: keys
sort ascending whatever a descending tag's flag says, so stepping up in stored order steps that
cursor backwards. `CDXDEEP`'s `D_PFX` is descending and the only tag over its field, so the corpus
catches it — walking in tag order reddens both its golden tests.

**The range walk seeks one end where the reference seeks two.** The reference reaches two of its four
seek positions by inverting the tag and seeking forwards on the reversed view; this port seeks the
lower end and tests each key against the upper bound as it walks. Same records, one descent, no
inversion — and an empty range needs no rule at all, because the first key tested is already past the
upper bound.

**Four mutations reddened; the fifth found dead code.** Scrubbing the spare bits after a complement
changed nothing, because every read of the set goes through its range check — a bit outside one to
the record count is not a record however it came to be set. Removed, with the invariant left in one
place and a note for whoever later counts bits a byte at a time. The test that claimed to cover it
was renamed to what it actually catches.

**Before that in the same session — sub-step 3: a filter decomposes into a constraint tree.** `ConstraintValue`,
`LeafConstraint` as the closed union Decision 2 asked for, `ConstraintNode`, `QueryPlan` and a
`QueryDecomposer` grown from matching tags to building constraints. **Depth 2 green on all 74
filters, asserted unconditionally** — the reference's defect changes which *slot* a constant lands
in, not which *terms* were optimized, so `fullyMapped` agrees even where its records are wrong.

**Four of five mutations reddened; the fifth is inert, and that is a fact rather than a hole.**
Taking the evaluated width instead of the declared length — Decision 4's rule, and the thing that
decides whether a character constant is a prefix — changed **nothing**. Across all 74 filters the
corpus reaches **93 constants and the two numbers never differ**, because only six kinds of node are
constants at all (a number, a string, the four logical words, and the two functions that read a date
out of text) and each is compiled at its own natural width, so none truncates. The rule is kept
because it is right if they ever diverge, and a new assertion **pins the agreement** so that the day
they do, something goes red instead of quietly changing behaviour. The other four reddened as
designed: reflecting `>` the wrong way (eight tests), never widening a short constant, not clearing
`fullyMapped` on an unoptimizable conjunct, and an `.OR.` keeping the operands it could optimize.

**Nothing merges yet, deliberately.** `K_NUM > 0 .AND. K_NUM < 100` is two leaves that seek one tag
twice and intersect — the right answer reached the slow way, and what lets sub-step 5 gate the record
sets before any merge code exists to change them.

**Before that in the same session — sub-step 2: the port matches tags exactly where the reference
does.** Depth 1
green on its first run across all 74 filters and every node, and five mutations reddened it —
widening eligibility under `Compatible`, visiting a connective's operands forwards, an `.OR.` that
does not abandon its branch, dropping the field-loader row exemption, and dropping the field-identity
check. Restores from a checksummed copy, verified, never `git`.

**The decomposition walk had to land here rather than in sub-step 3.** `e4isTag` is called from
exactly two places, both inside `bitmap4can`'s comparison branch (m4map.c:165, 172) — never from a
sweep over the node array. Only one operand of a comparison whose *other* operand is a constant is
ever tested, and only for comparisons the walk reaches. So the tag array is a property of the
**walk**, and depth 1 cannot be satisfied without it.

**The sharpest pair in the corpus exists to gate exactly that.** `K_NUM > 0 .OR. K_LOG` and
`K_LOG .OR. K_NUM > 0` select the same fourteen records and neither is optimized — but one records
`T_NUM` and the other records nothing, because a connective's operands are visited **backwards** and
an `.OR.` dies at the first one it cannot use. A port that filled the array by testing every node
against every tag would fill both and look right on every other measure.

**A spec correction that would have cost three kinds of tag.** §3.4 said the type gate allows
`r4double`, `r4charBin` and `r4memoBin` — which is what the *comment* at r4log.c:71 says. The **code**
refuses four types and falls through on everything else, so **date, logical and binary-float tags are
eligible**. Four filters were added to witness it, and `K_DATE = STOD("20200101")` and
`EMPTY(K_TEXT) = .T.` both match a tag and are fully mapped. `STOD` is the clock-free way to write a
date constant, since `CTOD` takes its century from the system date. Same pattern as ADR-33: the code
is authoritative, the comment is noise.

**Before that in the same session — sub-step 1: the query oracle exists, and it overturned two things
on its first run.** `dump-query.cpp` sets each filter on a real `RELATE4` and reads what the optimizer decided out
of `RELATE4`/`RELATION4`; each filter is then run a **second** time with `RELATION4.bitmapDisable`
set, so the dump carries the reference's own scan truth beside its optimized answer. 43 filters on
`CDXEXPR`, 15 on `CDXBASE`, 12 on `CDXDEEP`. **All 48 pre-existing corpus files regenerate
byte-identical**, and two independent generator runs produce identical bytes.

**The defect is witnessed, and it is worse than a bound off by one.**
`K_INT > 0 .AND. 4 > K_NUM` returns **{3, 9, 11, 12, 14, 15}** optimized and **{5, 6, 8}** scanned —
**disjoint**. The bound was *inverted*: the dump shows the leaf holding the same raw bits as the
correct `K_NUM < 4` leaf with `isFlip` set, so the complement was taken, and the residual filter then
trusted the term because its operand had matched a tag. Written tag-first, or un-nested, the
reference is correct. **One filter of seventy** disagrees, and it is the one written to provoke it.
ADR-53's choice is evidence now, not inference, and `QUERY-OPTIMIZER.md` §12 item 1 is closed.

**Three more predictions confirmed, none previously checked:** an `H`-field comparison **never**
optimizes (§12 item 3 closed — the refusal comes from the constant side, as §3.2 read it); a
**skipped tag does not end the search**, since `K_DUP = "CHERRY"` matches the plain tag sitting
beside a unique one; and the **short-constant widening changes no records**, which is Decision 6's
"exact, not a safety margin" made a test and is what ADR-53's trust rule rests on.

**Two things the design had wrong, both corrected.** **`bitmapsFreed` is not "there is no bitmap"** —
it means bitmapping *failed*, and across all 70 filters it is **never set**, including the ten that
optimize nothing; a port treating it as the fall-back signal would read a condition that never
occurs. And **the go-around complement fires constantly** — 599 of `CDXDEEP`'s 600 records come back
as **one** raw bit — so depth 3 compares the *effective* set, not the stored bits. `DESIGN.md`
Decision 8 already said that; `PLAN.md`'s "bit for bit" was the loose wording and now says effective.

**Open question 1 answered by the dump rather than by reasoning:** the bitset survives the walk. It
is taken twice and compared, and `setStable` is yes for all 70.

**One thing the corpus still cannot isolate, and it is a decision rather than an oversight:** the
**filtered-tag refusal**. Every filtered tag in the corpus shares its field with a plain tag found
first, so no dump separates "refused" from "something else was found first". Isolating it needs a new
tag, hence a rewritten `.cdx` and every index dump with it — not worth that for one branch of a pure
predicate that sub-step 2 tests exhaustively at layer 1.

**Before that in the same session — step 011 was designed and planned.** `claude/dev/011-query-optimizer/`
holds `DESIGN.md` (five stages, seventeen classes, eleven decisions, four open questions) and
`PLAN.md` (four test layers, nine sub-steps, seven named mutations, two gates). No C# exists.

**Visual FoxPro is not an oracle for this step, and the reason is worth carrying.** ADR-44's rule is
that VFP witnesses a value it computes and the bytes it writes; the optimizer writes nothing, and
three of the four things worth recording are CodeBase's own internal state. The fourth, a record
sequence, VFP *would* answer — under **its** prefix `=` semantics, which the VFP oracle itself showed
run the opposite way from CodeBase's (ADR-45, ADR-50) and which this port deliberately does not
follow. A VFP result set would redden a correct implementation. **CodeBase is the only oracle here —
and it can be asked twice.**

**`RELATION4.bitmapDisable` is a plain struct member** (m4map.c:341), and setting it makes
`bitmap4can` return 0 at once, after which `log4true` re-evaluates every conjunct per record. So each
filter is dumped twice: the reference's optimized answer, and **the reference's own scan truth** with
the optimizer out of the circuit. That is **depth 0**, and it is what makes ADR-53 checkable —
on the `.AND.`-nested reflected comparison the reference's defect can invert a bound, so a *correct*
port is expected to disagree with `relate->set` there. Without a second reading the gate cannot tell
"we decompose differently" from "the reference is wrong here", and would have needed a hand-written
exception; with it, the disagreeing filters are **read from the dump, never listed in the C#**. It
also closes `QUERY-OPTIMIZER.md` §12 item 1, which had the `tagPos = 1` intent as inferred from four
source comments and never observed.

**The design pass found a much better oracle than the plan assumed, and it changed the gate's
shape.** `RELATE4` and `RELATION4` are **public structs in `R4RELATE.H`**, so the generator can dump
what the reference decided at **four depths** instead of only comparing final record sets:
`log.infoReport[i].tag` per node, `relation->fullyMapped`, **`relate->set` — the candidate bitset
before any residual filtering** — and the `relate4top`/`skip`/`count` sequence. Depth 3 is the one
that matters: it compares the set a decomposition error cannot hide from, because no residual pass
has run yet to remove the same records by accident. Beside it runs **full-scan equivalence**, which
needs no reference at all, on every case, always.

**Two decisions were taken and are ADRs rather than notes.** **ADR-52**: tag eligibility replicates
CodeBase's four refusals by default (`QueryTagScope.Compatible`) and widens the **type and collation**
gates under `AllSeekable` — the filter and unique gates are **never** widened, because a filtered tag
indexes a subset of the table and a unique tag stores one key per duplicate group, so both are
structural. The default is what keeps three of the four gate depths meaningful, since the reference is
an oracle only where both sides used the same tags. **ADR-53**: the reference's
`if ( tagPos = 1 && constPos == 0 )` is an assignment C# cannot even compile, so the port implements
the **intent**; and the residual filter trusts a term when decomposition produced a leaf for it, not
by reading two fixed positions. Both **close ADR-46**, which was open on exactly them.

**Reading the C settled two things the spec had left open or wrong.**

- **`QUERY-OPTIMIZER.md` §12 item 2 is resolved and is not a defect.** The partial-string widening
  looks asymmetric because only two of six operator branches apply it — but those two are exactly the
  two that write the `gt` slot, and they are the only two that write it (m4map.c:211-283). Only an
  exclusive *lower* bound can wrongly drop a prefix group. And the widening is **exact rather than a
  safety margin**, because `EXPRESSIONS.md` §8's tie-break — which the corpus found in step 010 —
  already makes `"SM" + 18 blanks > "SM"` true. That is what makes a widened leaf safe to trust with
  no residual re-check, so it is load-bearing for ADR-53 and not a footnote.
- **`log4true` reads the wrong two positions.** It tests the nodes at `-1` and `-2` from a conjunct's
  root, which are the operand roots only when the right operand occupies a single node (r4log.c:770).
  Where it does not, the reference **re-evaluates a term its own bitmap already answered** — slower,
  never wrong. Now in the spec's §7.3.

**And a third gate, because the first two are blind to the thing the step is for.** A `QUERY` that
decomposes nothing and scans every time is **perfectly correct** — a null bitmap answers yes for
every record (r4relate.c:82-91) — so Gate A compares a scan against a scan and passes. That is
**ADR-40's failure repeating in a second module**, and it takes ADR-40's answer: gate the speed-up
itself, and **count rather than time**, because a read count is exact and identical on every machine.
Gate C is five assertions, three of them exact numbers rather than thresholds: a fully-mapped `Count`
reads **zero** records (the reference's own headline claim, r4relate.c:6780-6781), a fully-mapped
query runs **zero** residual evaluations and reads **exactly** what it returns, `x > 5 .AND. x < 10`
compiles to **one** leaf — leaf count is seek count, and the merge algebra's stated purpose is that
the tag is seeked once (C4CONST.C:300-307) — and a selective query's block reads are a small fraction
of a scan's. Step 009 already left the instrumentation: `CountingSource` plus `CodeBaseEngine`'s
factory constructor. Two of the plan's mutations exist only for this gate, and **Gate A stays green
under both of them**.

Separately measured and deliberately **not** gated: a selectivity sweep over `PERF10K` locating where
the optimizer stops beating a scan. That is the measurement that would reverse Decision 8's omission
of the go-around complement — with a number rather than a preference. `PERF10K` stays benchmark data.

**What step 010 already discharged, so step 011 does not.** `OptimizerContractGoldenTests` gates all
four things `QUERY-OPTIMIZER.md` §3 asks of the compiled form. Step 011 owes structural equality
between two node arrays, tag eligibility, the `BITMAP4` tree, the merge algebra, the four seek
positions, the `F4FLAG` bitset, the residual filter and the public surface — and nothing else.

**One housekeeping defect was fixed.** Step 010's close wrote its `claude/dev/README.md` row into the
**renumbering table** rather than the steps table, so the index still said 010 was "in progress —
sub-steps 1-2 of 8". Both rows are now what they should be.

### The five sessions before it

**Step 010's sub-step 5 landed: the evaluator, and the step is at its designed stop point.**
`net/CodeBase.Net/Expressions/` gained `ExpressionValue` (the closed union over the ten types),
`ExpressionOptions` (**ADR-42**, made real), `EvaluationContext` and `ExpressionEvaluator`. Beside
them `FoxDate` gained the julian-to-text direction the reader never needed, and `Table` an internal
`CurrentRecord` that sub-step 8 needs anyway. **Both gates are green:** the layer-1 semantic table is
**168 spec-authored cases**, and layer 4 confirms it on **every one of the 131 constant expressions
and all 77 field expressions at all 16 records**.

**Two families are deliberately outstanding**, deferred by a rule computed from the rows rather than
a list of names, so finishing one empties it: the four that format text are sub-step 6's, and
ascending and descending conversion are sub-step 7's because they produce key bytes. `DTOS` moved
from 6 to 5, because it is the julian-to-text conversion `DAY`/`MONTH`/`YEAR` need anyway.

**The corpus caught two things, and the second is the interesting one.** A memo operand is
**NUL-padded, not blank-padded** — which `specs/EXPRESSIONS.md` §11 already said and I had misread;
it matters because key time turns trailing zero bytes into blanks, so a memo operand keys as though
trimmed. And **the inclusive comparisons do not break a tie on width while the strict ones do**: the
tie-break flag is assigned only for the two *named head* rows, and `<=` calls the greater kernel on
its own node where that flag was never written. So `"AAAA" > "AAA"` and `"AAAA" <= "AAA"` are
**both true**. Now in `specs/EXPRESSIONS.md` §8 with a table, and §7.4b gained `EMPTY`'s five rows
and four answers.

**Only two records in the whole corpus distinguish that**, and no constant expression could have:
a constant comparison has two operands of equal width, so the tie-break never fires. That is the
argument for the field half of the value gate, made concrete.

**Three things are owed and named rather than skipped quietly:** the Windows ANSI upper-case mapping
(the corpus witnesses only the ASCII path, and a 1252 table with an `UPPER` tag would be a new
generator case); `<>` over one absent operand; and ADR-42's other three language presets, which are
a picture string each and gated by nothing.

**Five mutations, and every one reddened both layers** — prefix equality over the full width, a trim
padding with blanks, the inclusive forms breaking a tie, division by zero raising, and date
arithmetic not short-circuiting on a blank date. That the layer-1 table reddens too is the point: it
is a specification and not a restatement of the implementation.

**Before that in the same session — step 010's sub-step 4: overload resolution, and the compiled form is now frozen.**
`net/CodeBase.Net/Expressions/` gained `TypeResolver` and `CompiledExpression`; `ExpressionNode`
gained its result type, the conditional's second length and the row rewrite a promotion is; two more
`ErrorCode` members arrived (−440, −460). **The resolution gate passed on its first run** — all 212
expressions, every node's row and length, each expression's result type and trim marking.

**A second generator run was needed, and it was needed exactly where the plan said.** The gate's own
assertion 2 requires every table row to be oracle-gated or declared unreachable, and on the first
reading only **98 of 193** were reached; 46 of the rest were reachable and simply absent, which means
a wrong overload could have been selected into them with nothing to compare against. 46 expressions
were added to `case-cdxexpr.cpp`, **every one landed on the row it was written for**, and coverage
went to **144 gated plus 49 declared unreachable** — 39 naming a field type this library does not
open, 6 the currency comparisons that are dead in the reference itself, 4 the report writer's and the
terminator. **The corpus regenerated byte-identical except the expression dump**, which is what
adding expressions rather than tags buys, and both corpus READMEs now say the expression lists are
sized by row coverage.

**The one thing the design had wrong.** `DESIGN.md` §2b said a promotion "changes a node's row and
its length". The length assignment is to the *simulated stack*, not to the node — the producer's own
length was written when the walk visited it and the walk never returns. So **a promoted numeric field
still reports the field's width**: `K_NUM + 0`'s field node is row 8 with length 12, not 8, which the
oracle shows directly and which the query optimizer will read. Corrected in `DESIGN.md` and recorded
in `specs/EXPRESSIONS.md` §6, and there is now a mutation that proves it.

**Four mutations, and the one that matters most reddened as designed:** wrapping a promoted producer
in a conversion node instead of rewriting its row turns the resolution gate red **on sequence
length**. That is the shape the design's own earlier draft would have shipped, and it is why the gate
is a sequence equality rather than a per-node lookup. One restore went wrong — the `cp` ran with a
working directory an earlier `cd` had changed — and was caught by the checksum and redone.

**Before that in the same session — step 010's sub-step 3: the parser, and it is gated as a shape.** `net/CodeBase.Net/Expressions/`
gained `FunctionRows`, `FieldReference`, `IFieldMetadata`, `TableFieldMetadata`, `ExpressionConstant`,
`ExpressionNode`, `ParsedExpression` and `ExpressionParser`, plus `FunctionTable.FindByName` and five
more `ErrorCode` members (−210, −400, −425, −430, −460, −470).

**The parse pass is bigger than the plan's one line said**, and reading `e4parse.c` before writing any
of it is what showed that: `expr4parseLow` runs the shunting-yard to completion and *then* calls
`e4massage`, and five behaviours sit on the parse side of that line. A field's loader row is chosen
from the field's type — which is the new `IFieldMetadata` seam `DESIGN.md` §Seams had not listed. The
parameter-count check is parse-time, and happens **twice** with two different conditions. `DTOC` and
`TTOC` given two parameters are **rewritten, not refused**. Nine functions read a constant parameter
and **remove its node**, so `STR(K_NUM,12,3)` is **two** nodes and not four. And a top-level `)` or
`,` ends the expression with the rest of the text ignored, so `K_LOG)` and `K_TEXT,K_CITY` compile to
their first term, as they do there.
`DESIGN.md` §2b, `PLAN.md` sub-step 3 and `specs/EXPRESSIONS.md` §4 were all updated in place.

**And that finding is what made the sub-step gateable before any type exists.** Promotion rewrites a
node's row and its length and adds no node, so `numParms`, `numEntries` and `fieldNo` are final the
moment the parser returns — and the dump records all three per node. So the layer-4 gate is a
**shape** equality against the C's own `E4INFO` arrays: node count plus that three-field sequence,
over all 162 expressions the C compiled. It passed on the second run; the one failure was a wrong
error code, not a wrong shape. `numEntries` is computed in the parser here and in `e4massage` there,
a divergence in *where* and not in *what*, and it is what buys the gate.

**Two reference behaviours a sensible parser gets wrong**, both now tested. `STR` and `STRZERO`
report a non-constant width as **`e4typeSub` (−460)**, while the other eight report `e4notConstant`
(−425) — deliberate in the C, and the corpus records both. And a parameter list is **re-tested at
every comma**, not only at its opening bracket, so `UPPER(K_TEXT,)` is `UPPER(K_TEXT)` with one
parameter; that **corrected the scanner**, whose flag had only applied at the bracket.

**A corpus gap the mutations found.** Four mutations were run; three reddened the shape gate by name.
The fourth — stop counting a variadic operator's repeats — reddened **layer 1 only**, because
`CDXEXPR` holds no run of three or more identical `.AND.`/`.OR.` operators. The variadic collapse
that `QUERY-OPTIMIZER.md` §4.1 depends on has no layer-4 oracle today, and the second generator run
the plan budgets for should add one.

**Before that in the same session — step 010's sub-step 2: the function table and the scanner.** `net/CodeBase.Net/Expressions/`
now holds `ExpressionType`, `FunctionRow`, `FunctionTable`, `ExpressionTokenKind`, `ExpressionToken`
and `ExpressionLexer`, plus four new `ErrorCode` members (−450, −480, −490, −500). Two golden
classes gate them and one unit class covers the scanner's decisions as a table of token streams.

**The plan's sub-steps 2 and 3 swapped their first halves**, and `PLAN.md` says so. An operator is
not tokenized and then looked up: it is **prefix-matched against `v4functions` rows 36-106 in row
order**, first match wins (`e4parse.c:1195`). `>=` beats `>` only because row 60 precedes row 84. So
the table has to exist before the scanner, and the transcription gate lands a sub-step earlier — which
the plan's own ordering rationale wanted anyway.

**The transcription gate passed on the first run**, 193 rows, every field, including the reference's
own inconsistencies (unnamed rows carrying a name length, the wide-string `STR` overload declaring a
length of one). The two readings are genuinely independent: the port typed from `e4functi.c:32-301`,
the dump walked out of the compiled library. **Three mutations were run and all three reddened by
name** — a swapped parameter type, a changed priority, and `PLAN.md`'s `-FIELD` acceptance.

**The scanner is a self-driving two-state pull scanner**, because the language needs the state: a
minus begins a literal where a value is expected and is subtraction where an operator is expected. One
extra flag — *what comes next is the start of a parameter* — reproduces two more behaviours exactly:
`DATE()` scans and `DATE( )` does not, and `UPPER(` is `e4rightMissing` and not `e4unrecValue`.
**Seven of the eighteen recorded rejections are the scanner's**, and the gate asserts both halves —
those seven carry the C's own code, the other eleven **scan cleanly**, because refusing them here
would answer at the wrong pass.

**Three spec corrections came out of it**, all in `specs/EXPRESSIONS.md`: whitespace is **three
rules, not one** (only the space character counts before a *value*, so a tab there is
`e4unrecValue`); an **empty parameter list is empty only when nothing at all is in it**; and a field
name over ten characters is `e4unrecValue`, which also means the dump's comment on `NOSUCHFIELD`
names the wrong cause.


**A second oracle exists on paper: Visual FoxPro 9, in a VM the user can run `.prg` files in.**
That makes ADR-04's premise false — it declined a VFP VM because none existed and the questions
were few — so **ADR-44 supersedes it** and ADR-11 is unblocked though still open. VFP can witness
exactly two things, a value it computes and the bytes it writes; CodeBase stays the only authority
on its own internals (the rejection surface, the error codes, the compiled node arrays) and on the
extensions VFP cannot write, so **ADR-23 is unaffected**.

Written **and run** this session: `test-files-generator/vfp/vfpfunc.prg`, which builds
`VFPFUNC.DBF` + `.CDX` with **18 tags** — one per VFP-only function, plus `TRIM`, `STR` and `PROPER`
as divergence probes and `UPPER` as a control — and `VFPFVAL.DBF`, **77 constant expressions** whose
results are stored in fields of their own type so a numeric answer is bits rather than decimal text.
Its output is committed in **`net/corpus/vfp/`**, a subdirectory `Corpus.TableNames` does not sweep,
published by `copy-vfp-corpus.bat`. Two decisions inside it are worth knowing: the DBF header stamp
is frozen to `26-01-01` exactly as the C generator freezes it (ADR-07), and **the trailing `0x1A`
that VFP writes and CodeBase does not is deliberately kept** — it is a reader-tolerance case the
corpus never had.

**What the second oracle answered, in the order it matters.** Full list in
[`test-files-generator/vfp/README.md`](test-files-generator/vfp/README.md); the durable form is
`specs/EXPRESSIONS.md` §9.1 and `specs/CDX-FORMAT.md` §3.

- **ADR-43's named risk does not materialise.** Key lengths read out of the tag headers VFP wrote:
  every numeric-returning function **8**; `LOWER`/`PROPER`/`TRIM`/`UPPER` over a `C(20)` **20**;
  `REPLICATE(k_text,2)` **40**; `STR(k_num,12,3)` **12**. The same rule the port would compute.
- **`STRTRAN` fails at build time, not parse time.** VFP sizes a value-dependent result at the
  **operand's** width, writes the header, then errors on the first row that does not fit — and
  **leaves the failed tag's three blocks in the file**, well-formed and unreferenced. So the tag
  directory is the only authority on which tags exist; scanning for header blocks finds eighteen
  where `TAGCOUNT()` says seventeen.
- **`TRIM` does not diverge in length**, which was the one divergence that would have broken
  *reading* a VFP-written tag. **`STR` rounding agrees**, closing ADR-43's own open question.
- **The oracle overturned a document rather than confirming it, for the first time.** Prefix `=`
  runs the **opposite** way from Sequiter's own comment at `e4parse.c:59-62`: VFP compares to the end
  of the *right* operand, so `"AAAA" = "AAA"` is true and `"AAA" = "AAAA"` is false. That comment had
  been repeated into `EXPRESSIONS.md` §8 and `DESIGN.md` Decision 8 on its authority; all three are
  corrected, and **ADR-45** settles that the port replicates CodeBase (both true) — which makes
  `NAME = "SM"` a **prefix range** for `QUERY`, not an equality.
- **The century pivot is a second divergence of the same kind.** VFP has a rollover
  (`yy < nYear` → `nCentury + 1`, inclusive at `nYear`); CodeBase has none at all. On a 2026 clock
  `CTOD("01/15/99")` is **2099 in CodeBase and 1999 in VFP**. VFP's default rollover is the machine's
  year + 50 mod 100, so the script now pins it — unpinned, those rows churn every January.
- **Two incidentals worth knowing before reading the bytes:** VFP **lower-cases identifiers** in the
  stored expression text (`INDEX ON ABS(K_NUM)` → `ABS(k_num)`) while `KEY()` returns them
  upper-cased; and `STRZERO` is **not a VFP function**, so two `VFPFVAL` rows are refusals.
- **One scope call, not a defect.** The VM's code page is **1251**, so these two tables carry mark
  `0xC9` where the rest of the corpus carries `0x00`. `MACHINE` ordering is unaffected; case
  conversion above `0x7F` is that code page's, and record 16 is the only row that reaches it.

**Why the file is the artifact and the text dump is only provenance:** the C library cannot dump a
VFP-built CDX at all. Opening a tag parses its expression (`i4ntag.c:1390-1395`), so a tag over
`LOWER(…)` fails to open and the existing dumper never sees it.

**Last session, 2026-08-28: step 010's sub-step 1 landed — the expression oracle.** Three new generator files
(`dump-expr.h/.cpp`, `case-cdxexpr.cpp`), seven new corpus files, **no C# of the engine**. The
existing corpus regenerates **byte-identical**; the only C# touched was five inventory assertions
that the corpus's own policing fired on, plus one guard in `CachedReadGoldenTests` that skips tags
whose expression is not a bare field — ADR-28's refusal, and **sub-step 8 deletes that guard**.

**The gate was redesigned before any of it was built, on the user's objection**, and this is the
change most worth carrying forward. The first draft made the C dump the oracle for everything, on a
misreading of `CLAUDE.md` — which bars hand-written expected **bytes**, an on-disk fact, not
`UPPER("abc") == "ABC"`. It is now **two axes that fail differently**, split where the reference
itself splits (`expr4vary` returns a value, `expr4keyConvert` turns it into key bytes):

- **Axis A, what a function computes** — C#-authored expectations at layer 1, **tested over
  constants** so the expression *is* the case and no failure can be a field-decode bug in disguise.
  Fields appear only for the four types no literal reaches (`r4num`, `r4date`, `r4int`,
  `r4currency`), which are also the four **no function returns**.
- **Axis B, what a value becomes on disk** — stored key bytes only, and **driven from the C library's
  recorded value rather than from our evaluator**, so a wrong kernel and a wrong transform can never
  cancel on the tags the corpus happens to hold.

**What the first run answered, having been listed as unknown:** `STR` rounds **half away from zero on
the decimal digits** (`0.135` → `0.14`, though the nearest double is below it) and overflows to `***`;
the default `dateFormat` picture is **8 characters** and a compile-time constant, not a locale
(`C4CODE.C:1126`); `r4floatBin` keys to **4** bytes; **a tag over a logical expression exists and its
key is 1 byte**, so `KeyTypeResolver`'s refusal of `'L'` goes; the null indicator is one byte marked
by `typeCode` bit **0x02**; and `TRIM` returns the **source width, NUL-padded** — a C#-authored guess
would have said three bytes for `TRIM("abc   ")`.

**Three things the oracle found that no amount of reading would have:**

- **`CTOD` has no century pivot — it reads the clock** (`D4DATE.C:580-601`). Every two-digit year
  becomes the current century, so **no twentieth-century date is reachable through `CTOD`**. That
  made nine cases clock-dependent, which is why the dump now records `dateFormat` and `century` in
  its header and why **ADR-42** exists.
- **Promotion beats the exact-type overload row.** `K_CUR > K_CUR2` resolves the `n,n` row, not
  `Y,Y`, because `r4currency → r4numDoub` is tried first — so **all six currency comparison rows are
  dead**, corroborating `EXPRESSIONS.md` §14 risk 8 from a second direction.
- **No `f4assign*` reaches `r4floatBin`.** The first `CDXEXPR` stored the ASCII text `"0.00"` in its
  `H` field; the type appears in exactly one assignment path in the library (`f4ass_f.c:99`). Left
  unfixed, the port's only `r4floatBin` gate would have asserted against text.

**And one contradiction the rejection dump caught on day one:** `DESIGN.md` §3 lists "a TRIM-family
result may not feed `SUBSTR`" among the parser's restrictions, on the authority of a source comment.
`SUBSTR(TRIM(K_TEXT),1,2)` **parses**. Recorded as unconfirmed rather than false, because the dump
parses with no tag context — and *that* is now a named gap: `e4tagExpr` (−510) can never appear until
a second rejection pass runs with a real `TAG4FILE`.

**Before it, 2026-08-27, step 009 closed** — both halves, with ADR-36 to ADR-41. §1 has what it
landed; [`SUMMARY.md`](claude/dev/009-performance-audit/SUMMARY.md) has what it cost. Three things
worth carrying: every gate passed while the step was wrong about where its time went **three times**,
and what found it was **counting, not timing**; ADR-35 generalises to *let the read be the refusal —
unless the value being checked sizes an allocation*; and restoring after a mutation check is done
from a checksummed copy, **never** from `git`.

**Two consequences of the 2026-08-19 renumbering, worth knowing before reading a `git log`:** the
older unpushed commits say `007-seek-by-value`, which was the folder's name when they were written —
their content is step 008's; and `007-audit-glm/REMEDIATION-PLAN.md` §2.2 and §2.3 are out of order,
because it planned to measure before `COLLATION` and the reverse happened.

## 3. Next

### `RELATE` — multi-table relations, cut into steps (ADR-89)

**Next is step 017**, navigating the tree: `top`, `bottom`, `skip` over the related set, its ends,
and a dropped row. Step 016's `SUMMARY.md`, "For the next step", says what it needs: `RelationLookup`
per row, the setters starting to invalidate, and a re-read of `RELATIONS.md` §5 and §4.1's passes with
`dir` ±1. Its corpus case should, like `RELPOS`, give every row a "kills" column before it is written.

Relations come into v1 and absorb expressions over several tables; step 014 (`EXPR-ALIAS`) was
abandoned before design, and [`specs/RELATIONS.md`](claude/specs/RELATIONS.md) is written. The cut
agreed with the user (2026-11-24), each step designed and planned first and gated by a new generator
case recording every table's position per row, forward and backward, with a `bitmapDisable` run for
full-scan equivalence:

| Step | What | Needs |
|---|---|---|
| [015](claude/dev/015-relation-tree/) — **done** 2026-12-10 | The tree and its API: `createSlave`, the setters and defaults, match length, the refusals; `ALIAS->FIELD` with the owning table in a field reference, and `SubtreeMatch` comparing it | — |
| [016](claude/dev/016-child-positioning/) — **done** 2026-12-10 | Positioning one slave from the master's current record: the key in the slave tag's form, exact and approx, by record number, the three actions on a miss (`doOne`/`doAll`) | 015 |
| 017 | Navigation over a tree without scans: top, bottom, skip, a dropped row, end and beginning blanks | 016 |
| 018 | A query over several tables: −710, the conjuncts' order, the master-only bitmap | 017 |
| 019 | The scan join: nested loops, siblings concatenated, backwards | 017 |
| 020 | Count | 018, 019 |
| 021 | Sort, in v1 at the user's call; sorted rows kept in memory, no temporary file (§12 of the spec) | 019 |

Out of scope, proposed in the spec's §12: `relate4retain`, `relate4skipMaster`, `relate4sortSeek`, the
Win32 callbacks, `relate4lockAdd` (`LOCKING`). Decided with the user: backward movement needs no
`skipEnable` (ADR-90, which also records the single-table `Query`'s existing behaviour), and positioning
a slave selects the relation's tag on it, as the reference and VFP do (ADR-91). The sections of the spec
not yet re-read against the source (§13) are re-read by the step that builds on each.

### The counted query comparison — how much work does a query cost the reference?

(Planned as 013, then 014, then 015; moved on 2026-10-30 behind the coverage clean-up and
`EXPR-ALIAS`, and on 2026-11-24 behind `RELATE`. It takes a number when it starts.)

**`QUERY`'s performance has never been compared against the C library.** Step 009 measured seek and
walk — 1.36–1.43× slower per seek, **2.45× faster** on a walk — but it predates the optimizer, and its
own summary says as much: *"that matters most, because `QUERY` will drive it far harder than a walk
does."* Step 011's Gate C counts the port's reads against a **port-side** scan, so it proves the
optimizer optimizes and says nothing about how it compares.

**Do the counted comparison first, not the timed one.** It is nearly free, and counting is the metric
this project learned to trust: step 009's decisive finding came from counting reads and `Length`
queries, not from a stopwatch, and a read count is identical on every machine where a timing is not.

- **The mechanism already exists.** `dump-query.cpp` runs all 81 filters through a real `RELATE4`.
  Recording, per filter, how many records the reference **read** to answer it — and how many index
  blocks — makes the corpus compare *work* directly. One Windows trip; only the query dumps change.
- **What it would settle.** Gate C's exact numbers become comparable: a fully-mapped `Count` reads
  zero records here, and the reference claims the same (`relate4count` returns `f4flagCount`,
  r4relate.c:6780-6781) — that is a claim about the reference nothing has checked. And where the
  read counts match, any timing difference can only be per-read cost, which step 009 already
  characterised, so the timed comparison may not be needed at all.
- **How the C counts.** Step 009 used `GetProcessIoCounters`, which cannot see a metadata call —
  that is how the `Length`-per-read defect hid (ADR-35). For a per-filter figure the generator wants
  a counter it controls rather than a process-wide one.

**Then, only if the counts disagree, the timed arm.** `claude/dev/009-performance-audit/harness/` is
already built for this shape — query sets as *files*, read by both sides in the same order, with a
per-scenario checksum that makes "both did the same work" a property of the data. It times seven
scenarios and none of them is a query; adding a `relate4querySet` one plus the matching C# arm is
contained. `PERF10K` has the two tags it needs.

**Its own step, and its own method write-up**, the way step 009 earned its numbers — not a benchmark
bolted onto a closed step.

### The VFP oracle's further runs

The second `vfpfunc.prg` run is in the corpus (2026-11-14, step 013 7a-6), and the VM now runs
unattended through `test-files-generator/vfp/run-in-vm.ps1`. The runs ADR-44 authorises next are separate scripts, none written: code-page marks beyond
CodeBase's five constants, a VFP 9 `0x32` table with a memo, `V`/`Q`/`W` fields, native
auto-increment, a DBC backlink, and an insert-and-split tree with a non-empty free list — the last
two being ADR-11's, which is unblocked but still open.

### What is closed, and what each close left owed

**The coverage audit and the divergences — step 013, closed 2026-11-24.** The record is
[`SUMMARY.md`](claude/dev/013-coverage-audit/SUMMARY.md). Owed: **what a backwards `Skip` does from a
record the tag lacks whose key sorts above every key** — the port reports `Bof` and leaves the cursor
past the end, and the reference may step back onto the last entry (`tfile4go`, then
`tfile4skip(-1)`); found by a surviving mutant, wants reading the C and a generator case before any
change. And `Synchronize` ending a running search has no unit test, because it needs a second tag the
in-memory index image cannot build. The optimizer's five further ways to answer a term by a tag are in
`PORTING-PLAN.md` §2.3.

**`QUERY` — step 011, closed 2026-09-04.** The record is
[`SUMMARY.md`](claude/dev/011-query-optimizer/SUMMARY.md); risk **R12** is retired and the three
gates that retire it stay. Owed and named rather than skipped: the **filtered-tag refusal** cannot be
isolated by any dump, because every filtered tag in the corpus shares its field with a plain one that
is found first; and a **collated tag** can only be reached where no machine tag shadows it. Both want
a generator case, not a unit test standing in.

**`EXPR` — step 010, closed 2026-09-03.** [`SUMMARY.md`](claude/dev/010-expr/SUMMARY.md); **R5**
retired. Owed: the **Windows ANSI upper-case mapping**, which no corpus table can witness, and the
**second rejection pass with a real `TAG4FILE`**, without which `e4tagExpr` (−510) and the tag-only
alias refusals stay unobservable. The alias gap that step 011 exposed is **fixed** — a field may now
be qualified by the table's own name.

### What step 009 left on the table

None of it blocks anything, and all of it is measured rather than suspected:

- **The `byte[512]` per block read** (`IO/SourceReader.cs:33`) — ~10–20% of the 445 ns cached descent,
  and **the largest remaining item after the leaf scan**. Handing out a pinned slice of the cache's own
  window removes the allocation *and* the 14 ns per-window copy. It needs a lifetime rule, worked out in
  [`DESIGN.md`](claude/dev/009-performance-audit/DESIGN.md)'s Open questions and deliberately left
  undecided (ADR-36's consequence).
- **Eviction has never been exercised by a realistic workload.** `PERF10K` is ~1 788 windows against a
  2 048-window pool, so **nothing was ever evicted**. Under a forced small pool a walk is worse than no
  cache at all — the cache-hostile shape by definition — which points at a *missing* mechanism, scan
  resistance and read-ahead (`opt4fileReadSpBuffer`), not a wrong policy. Judging simple against
  faithful needs the second `IBlockResidency` **and** a workload larger than a real pool (ADR-39).
- **`Seek(string)` on a non-character tag reinterprets instead of refusing**, and unparseable text
  becomes the key of zero — a wrong record set with no exception
  ([`DEFECT-seek-string-on-a-non-character-tag.md`](claude/dev/009-performance-audit/DEFECT-seek-string-on-a-non-character-tag.md)).
  Left for its own step because it is a behaviour change and 009's gate was that nothing a file decodes
  to may change.
- **One unexplained movement, recorded rather than smoothed over.** Cached `Go`+`Skip` went 117.5 →
  135.4 ns across sub-step 8, same session, uncached control unmoved, on an arm that never calls
  `NodeReader`.
- **P6 and P7 are still unjudged**; both need a duplicate-heavy corpus tag.

### One open decision, and it is not blocking

**Whether `LOCKING` moves ahead of `WRITE`** in `PORTING-PLAN.md` §5. In stand-alone shared mode a read
lock *is* a write lock (`LOCKING-TRANSACTIONS.md` §1.2), so a locking reader really does exclude
writers — which would make `WhenExclusive` start caching and make `LOCKING` valuable **before** `WRITE`
for the first time. That is a change to §5's priorities to decide rather than assume.

**So the coupling cannot be forgotten**, `PORTING-PLAN.md` §5 carries a **cross-capability obligation**
table: what `WRITE`, `LOCKING` and `TRANS` each owe the block cache, with the C citations, plus a
pointer from each capability's own section and from risk **R6**. A capability is not done until its row
there is done — because nobody starting `WRITE` in six months will read a closed audit's design folder.

### The standing rules this pass established

**Correctness first, and no optimization without a measurement and a gate that still passes** — and the
gate is on the *speed-up itself*, not only on correctness (ADR-40), because every other gate in step 009
passes on a cache that is perfectly correct and never hits.

**Warm up by wall clock, never by pass count.** The audit's own first RAM-backed measurement was 4×
wrong because five passes never gave the JIT time to reach tier-1. The standing check: *a figure that
moves when only its position moves is measuring the runtime, not the code.*

### The corpus spot-check pass

Largely spent: FPT `numChars` = payload-only (witnessed for all 153 entries, step 003), **CDX
interior-node big-endian record number and child pointer** and **the `t4dblToFox` sign rule including
`-0.0`** (witnessed in step 004, with the `GENERAL` head-and-tail layout). What is left of it is the
263-byte reserved area.

**Twelve corpus gaps** remain named in `PORTING-PLAN.md` §6.3, wanting generator cases rather than unit
tests standing in for them.
