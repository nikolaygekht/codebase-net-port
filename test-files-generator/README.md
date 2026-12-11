# test-files-generator

Generates golden test files for the CodeBase.NET port by driving the **original
Sequiter CodeBase C library** as a reference implementation.

The C# port is differential-tested against the files produced here. This
generator is a **developer tool, not a test dependency** — its output is
checked in, so building or running the C library is never required to build or
test CodeBase.NET. Run it only when the corpus needs new cases.

## Requirements

- Windows with **MSVC** (Visual Studio 2019 or later — verified on 19.51).
- The `original/source/` tree in this repository (read-only; never modified).
- **A Windows ANSI code page of 1251** for case `WSTR`, whose `STR()` values the reference computes
  through it; the case stops with an error on any other.

Nothing else. No Windows SDK OLE-DB headers, no 32-bit-only SDK. zlib is vendored
(below), so it needs no install.

## Usage

```bat
build-lib.bat            :: compile the CodeBase library  -> obj\codebase.lib
build-gen.bat            :: compile + link the generator  -> bin\testgen.exe
bin\testgen.exe          :: write test files              -> bin\out\
copy-corpus.bat          :: publish them                  -> ..\net\corpus\

build-lib.bat clean      :: force a full rebuild
build-gen.bat clean
bin\testgen.exe <dir>    :: write somewhere else
copy-corpus.bat <dir>    :: publish from somewhere else
```

`bin\out\` is gitignored; `..\net\corpus\` is the checked-in copy the C# tests read. Review
`git status` after publishing — `copy-corpus.bat` overwrites but never deletes, so a renamed
case leaves its old files behind.

`build-lib.bat` is incremental: it skips any source whose `.obj` already
exists. A full build is ~2 minutes; subsequent runs are instant.

### Pointing at your compiler

`config.bat` locates `vcvars32.bat`. It checks a list of common install paths,
then falls back to `vswhere`. To override without editing anything:

```bat
set CB_VCVARS=C:\Path\To\VC\Auxiliary\Build\vcvars32.bat
build-lib.bat
```

If your Visual Studio lives somewhere unusual, add it to the candidate list at
the top of `config.bat`.

## Layout

```
test-files-generator/
├─ config.bat          compiler location (the one thing you may need to edit)
├─ build-lib.bat       original/source  -> obj\codebase.lib
├─ build-gen.bat       src\*.cpp        -> bin\testgen.exe
├─ copy-corpus.bat     bin\out          -> ..\net\corpus
├─ src/
│  ├─ cb-config.h      build switches for the C library (see below)
│  ├─ main.cpp         entry point; runs each case in turn
│  ├─ cases.h          the case entry points
│  ├─ case-db3type.cpp one case per file, each owning its own test data
│  ├─ case-vfptype.cpp
│  ├─ case-f2xmemo.cpp
│  ├─ case-vfpmemo.cpp
│  ├─ case-vfpnull.cpp
│  ├─ case-cp1251.cpp
│  ├─ case-cp936.cpp
│  ├─ case-cdxbase.cpp
│  ├─ case-cdxdeep.cpp
│  ├─ case-cdxcoll.cpp
│  ├─ case-idxone.cpp
│  ├─ case-cmpmemo.cpp
│  ├─ case-qrygate.cpp
│  ├─ case-tagbad.cpp
│  ├─ case-tagctx.cpp
│  ├─ case-taggen.cpp
│  ├─ util.h/.cpp      shared: error reporting, byte-run assignment, frozen date
│  │                   stamp, close+dump tail, byte escaping
│  ├─ dump.h/.cpp      shared: the <NAME>.dump.txt writer
│  └─ dump-index.h/.cpp shared: the <NAME>.cdx.dump.txt writer
├─ third_party/zlib/   zlib 1.3.1, compiled into codebase.lib (see below)
├─ bestfit/            a C# tool writing the library's Windows best-fit supplement (its README)
├─ obj/                intermediates + per-file compile logs   [gitignored]
├─ bin/                testgen.exe, and bin\out\ default output [gitignored]
└─ vfp/                the VFP 9 oracle — a different engine, see below
```

**Utilities are shared; test data is not.** Each `case-*.cpp` keeps its own row
count, date and name lists, numeric edge cases and memo payload lengths, even
where two cases currently use the same values. That duplication is deliberate:
retuning one case's data can never move another case's bytes.

To add a case: write `src/case-<name>.cpp`, declare it in `src/cases.h`, and call
it from `main.cpp`. `build-gen.bat` compiles every `.cpp` in `src\`, so the build
needs no edit.

**`vfp/` is a second generator, and not this one.** Everything above is CodeBase. The scripts in
[`vfp/`](vfp/README.md) run in a **Visual FoxPro 9 VM** and produce the files CodeBase cannot write —
starting with an index whose tags use the thirteen functions CodeBase refuses, then a datetime index
VFP keyed itself, then those functions over nulls and where they raise, then `PROPER`'s words — into
`net/corpus/vfp/`,
which the data-driven golden tests do not sweep. It shares nothing with this build but the escaping
rules and the frozen date stamp, both reproduced there so the two dumps can be diffed. See ADR-44.

**Text outside ASCII is written as byte arrays, never as a source string
literal** — what a literal becomes depends on the compiler's source and
execution charsets, which is exactly the thing a code-page case must not leave
to chance. `util.h` has `TEXTBYTES` and `assignText` for that; each array carries
the text it encodes in a comment. Settings a case changes on the shared `CODE4`
(`compatibility`, `codePage`) are its own to restore: the code-page cases assign
`cb->codePage` directly, because `c4setCodePage` refuses the values they need,
and put it back to `cp0` immediately after `d4create`.

## Three things that are not obvious

**1. The C library must be compiled as C++, not C.** `d4declar.h:563-571`
declares default arguments under `#ifdef __cplusplus`, and call sites depend on
them (`d4lockFileInternal( data, 1 )` passes two of three parameters). Compiled
as C it fails immediately, with errors that look like unrelated configuration
rot. Hence `/TP`.

**2. `original/source` is never modified.** The shipped `D4all.h` is configured
for a DLL build with WinSock and zlib. Rather than patch it, `src/cb-config.h`
is force-included ahead of everything (`cl /FI`) and defines the `D4ALL_INC`
guard itself, so the shipped header expands to nothing and our switches win.
That also bypasses the block of `D4all.h` that picks a compression library, so
`cb-config.h` names `S4COMPRESS_ZLIB` itself; without one, `d4defs.h:556-557`
stops the build with `#error`.

**3. Build x86, not x64.** The library writes native structs to disk. The x86
build is clean; the x64 (`S464BIT`) path has unresolved rot in the 64-bit
file-offset layer (`file4longMod` undefined, `.dLong` accessed on a non-struct)
in six files. `config.bat` therefore selects `vcvars32.bat`.

Four source files are excluded from the build — `c4long.c`, `COLL4ARR.C` and
`e4str2.c` are `#include`d by other translation units rather than compiled
standalone, and `M4MEM2.C` is OLE-DB-only (its whole body is `#ifdef
OLEDB5BUILD`, and it needs `defs5.hpp`, which is absent from this source drop).

## zlib

CodeBase's compressed memo entries call zlib's `compress2`/`uncompress`, and the
drop ships only zlib's headers, at version 1.1.4. `third_party/zlib/` holds
**zlib 1.3.1**, from the `madler/zlib` v1.3.1 release tarball (SHA-256
`9a93b2b7dfdac77ceba5a558a580e74667dd6fede4585b91eefb60f03b72df23`, the value
zlib.net publishes), reduced to the core library: the ten `.c` files that
compression and decompression need, their headers, `LICENSE` and `README`. No
`gz*.c`, `infback.c`, build files or `contrib`. zlib's licence is permissive and
GPL-compatible.

`build-lib.bat` compiles it as C (`/TC`, without `cb-config.h`) into
`obj\zlib\` and archives it into `codebase.lib`, and puts its include path
**ahead of** `original\source`, so the library compiles against the headers of
the zlib it links rather than the drop's older ones.

**The version is part of the corpus.** `CMPMEMO.fpt` holds what this zlib's
deflate produced; another version may compress the same text differently. The
dumps record memos decompressed, so they would not move — only the `.fpt` would.
Switching compression on moved no byte of any other case (verified 2026-10-29).

## Determinism

Output is byte-stable: regenerating produces files identical to the checked-in
corpus. The one thing that would not be is the DBF header's "last update" stamp
(bytes 1-3), which is the system date — `freezeDateStamp` overwrites it with a
constant (2026-01-01) after each table is closed. That is the only place this
generator alters what the C library wrote.

## Current cases

Each corpus case writes `<NAME>.DBF` (+ `<NAME>.fpt` when it has memo fields)
and a `<NAME>.dump.txt` of expected header, descriptor and record values, read
back through the C library. 32 records each; rows 1-3 carry the edge cases. The
one **benchmark** case at the end of the table below is the exception: no dump,
and its own subdirectory.

| File | Version | Exercises |
|---|---|---|
| `DB3TYPE.DBF` | `0x03` | dBase III / FoxPro 2.x field set `C N D L`; no memo, no 263-byte reserved area |
| `VFPTYPE.DBF` | `0x30` | every non-memo VFP type — `C N F D L I B Y T`; 263-byte reserved area, integer/double/currency/datetime encodings |
| `F2XMEMO.DBF` | `0xF5` | FoxPro 2.x memo: the 10-byte ASCII in-record memo reference |
| `VFPMEMO.DBF` | `0x30` | VFP memo + binary types `M X G Z` (stored `M M G C`, flag `0x04`); 4-byte binary memo references; payloads straddling the 512-byte FPT block boundary |
| `VFPNULL.DBF` | `0x30` | nullable fields and the hidden `_NullFlags` descriptor: ten nullable fields interleaved with plain ones (so the null-bit ordinal is not the field index), a two-byte bitmap, and the memo/null interaction — see `net/corpus/README.md` |
| `CP1251.DBF` | `0x30` | a marked code page, single-byte: header byte 29 = `0xC9`; `0x80`-`0xFF` swept whole across records 1-8, high-byte text in the record and the memo, padded and exactly-filled character fields |
| `CP936.DBF` | `0x30` | a marked code page, multi-byte: header byte 29 = `0x7A`; GBK characters whose trail byte is an ASCII byte (`\`, `|`, `A`, `~`, `@`), and characters cut in half at a field boundary and at a memo length — see `net/corpus/README.md` |
| `CDXBASE.DBF` | `0x30` | the small index case: 32 records, ten tags, one block per tree — one tag per key shape (character, descending, duplicates, unique, sub-`0x20` bytes, numeric, double with `-0.0`, date, integer, filtered) |
| `CDXDEEP.DBF` | `0x30` | the multi-level index case: 600 records, four tags, one of them three levels deep. Depth comes from a wide incompressible key rather than from record count |
| `CDXTIME.DBF` | `0x30` | the datetime-key case: 256 datetimes over one `T` field, ascending and descending tags. Chosen so that about a third of the stored keys exercise the set half of `flags4dateTimeFlags` and the rest the clear half, plus the day's edges and the calendar's. Whole seconds only, because `f4assignDateTime` ignores a millisecond part for `T` |
| `CDXEXPR.DBF` | `0x30` | the expression case: 16 records, 22 tags, and the only `H` field in the corpus. Its records supply what a literal cannot say — the field-loader-only types and a null — because the function semantics are recorded over constants instead. Beside the usual dumps it writes `CDXEXPR.expr.dump.txt` (node arrays, constant and field values, rejections) through `dump-expr.cpp` — each field expression evaluated both through one compiled `EXPR4` and parsed afresh per record, with a `fresh` line wherever they differ (ADR-61), and a `[tag context]` section parsed with a real `TAG4FILE`, one of them `CDXCOLL`'s GENERAL tag, which is why `CDXCOLL` must be written first — and `FUNCTIONS.dump.txt` is written once from `main.cpp`. **Its expression lists are sized by function-table row coverage**: 144 of the 193 rows are reached by some expression and the remaining 49 are unreachable by construction, so adding a case here is how an uncovered row gets covered. Adding one changes only the expression dump — every other file regenerates byte-identical. Since step 011 it also carries **54 query filters** through `dump-query.cpp` |
| `CDXCOLL.DBF` | `0x30` | the collation case: cp1252, one `C(20)` field indexed both machine and `GENERAL`, so `keyLen` 20 and 40 and pad bytes `0x20` and `0x00` sit in one file |
| `IDXONE.DBF` | `0x30` | the single-tag case: a one-tag `.cdx` plus the `.IDX` derived from it, verified by walking both — see below |
| `CMPMEMO.DBF` | `0x31` | compressed memo entries: created with `code4memoCompress` on, so `flags[1] = 1`. 8 records; payloads of 0, 1, 511, **512** (the block size, stays type 1), **513** (first compressed), 4096, 66000 (a 17-bit length prefix), and pseudo-random binary that grows when compressed and is stored as type 3 anyway. Beside the usual dump it writes `CMPMEMO.memo.dump.txt`: each entry read back with decompression off — its block, stored type and stored length |
| `QRYGATE.DBF` | `0x30` | the query-refusal case: three tags the reference's optimizer is written to refuse — unique, filtered, GENERAL — each alone on its own field beside a control field with a plain tag, and 13 filters through `dump-query.cpp`. The GENERAL refusal is compiled out (`d4defs.h:669-673`), so the dump records the reference using that tag and getting it wrong (ADR-59) |
| `TAGCTX.DBF` | `0x30` | tags parsed in a tag's context, machine order: `T_MEMO` (a bare memo, resolved at 240), `T_NMEMO` (a nullable memo, 239 behind the null byte; rows 5 and 6 share their first 240 bytes), `T_TEXT`, `T_ASC` and `T_DESC` over `ASCEND`/`DESCEND(K_TEXT)`. Every tag by `i4create`. Six filters, three walked in a tag's order |
| `TAGGEN.DBF` | `0x30` | `ASCEND`/`DESCEND` of a string and memo under GENERAL, cp1252: `G_TEXT`, `G_ASC`, `G_DESC`, `G_MEMO`, `G_NMEMO` (a memo resolved at half the cap, 120, or 119 when nullable). **Built by `i4create`, not `i4tagAdd`**: `i4tagAdd` takes the key length before the collation is set (no re-parse, `i4add.c:746-760` against `i4create.c:1010-1025`), writes 20 for `DESCEND(K_TEXT)`, and the reference refuses its own file at open with −310. Three filters over `ID`, each walked in one tag's order |
| `TAGBAD.DBF` | `0x30` | that refused file, kept: `T_TEXT` by `i4create`, `G_DESC` over `DESCEND(K_TEXT)` added by `i4tagAdd` under GENERAL. The table is dumped with `autoOpen` off; `TAGBAD.open.dump.txt` records what `i4open` answered (`refused errorCode=-310`), and the case fails if the index ever opens |
| `LONGNAME.DBF` | `0x31` | CodeBase's long-field-name layout, chosen by `d4create` itself when a name passes ten characters (D4CREATE.C:869): mixed-case names stored as given, a 10- and an 11-character name, a nullable long-named date (so `_NullFlags` is in the layout), a long-named memo; four tags by `i4create` and five filters. `dump.cpp` prints this layout in the usual descriptor line, taking its branch only on `0x31` with `flags[4] = 1`, so every other dump is unchanged |
| `FLAGS30.DBF` | `0x30` | an ordinary table with a memo whose eight flag bytes are set to `1` after `d4close`, then dumped through `d4open`: the reference reads the flags on `0x31` only. Dumped by `dumpTable` after `finishUndumped`, because the bytes are set between the two |
| `RECNOTAG.DBF` | `0x30` | tags over `RECNO()`: `R_RECNO` over `RECNO()`, `R_NAMENO` over `NAME + STR(RECNO(), 4)`, both by `i4create`; ten records with names repeating, and three filters |
| `DTMILLI.DBF` | `0x30` | the `'7'` datetime with milliseconds, assigned as `CCYYMMDDHH:MM:SS.MMM`: 300 moments over four days, one blank; ascending and descending tags. `dump.cpp` prints `r4dateTimeMilli` through `f4dateTime` as it does `r4dateTime` |
| `WSTR.DBF` | `0x30` | the `'W'` and `'O'` UTF-16 fields, cp1251: 26 strings spelled as code units, four tags (two over `K_W`, one over `K_O`, one over `STR(K_W)`), an expression dump and six filters. **Needs the host's ANSI code page to be 1251** — `STR` of a wide field narrows by it — and stops with an error otherwise |
| `CBCP1250.DBF`, `CBCP1252.DBF`, `CBCP850.DBF` | `0x30` | case `CBCOLL` (`case-cbcoll.cpp`), CodeBase's `CBnnnnn` collations: one table per code page, a `C(12)` field with every byte 1–255 alone and some words, a machine tag by `i4create`, then each collated tag by `i4tagAdd` with `sort4croatian`, `sort4croatianUpper`, `sort4spanish`, or `CODE4.collateName` set around the call — `CB00002`, 3, 5–10, every ordinal but machine and the disk-loaded one |
| `RTPARENT.DBF`, `RTCHILD.DBF`, `RTGRAND.DBF` | `0x30` | case `RELTREE` (`case-reltree.cpp`), the relation tree: three small tables, `RTCHILD` with nine tags (one candidate over a nullable field, one GENERAL by `i4tagAdd` with the code page cp1252), and `RELTREE.relate.dump.txt` — `relate4createSlave`, `relate4matchLen`, the setters, `expr4parse` with aliases, a tag over another table on a scratch table in `<out>\scratch` that is deleted again, and `relate4querySet`. A second handle on `RTCHILD` is opened with `singleOpen = OPEN4DENY_NONE` and closed at once; the default refuses it (`D4OPEN.C:1526`). **Reset the error code before `relate4init`**: with an error pending it returns null, and `relate4querySet` on a null relation raises with no `CODE4` to read `errOff` from — a message box, and a run that hangs |
| `PPARENT.DBF`, `PCHILD.DBF`, `PGRAND.DBF`, `PSIB.DBF`, `PTHIRD.DBF` | `0x30` | case `RELPOS` (`case-relpos.cpp`), positioning a child: five small tables, `PCHILD` (cp1252) with eleven tags (a descending one, one over `DESCEND()`, one GENERAL by `i4tagAdd`, and three over wide `W`/`O` copies, one of them GENERAL with the character `collateName` set as in `WGEN`) and a deleted record, and `RELPOS.relate.dump.txt` — for 28 relations and 4 trees, each parent record: `expr4key`'s key, and what `relate4doOne`/`relate4doAll` returned with where every table landed. Each call starts from a known state (other tables on record 1, no tag), and the error code is reset after every call |
| `WGEN.DBF` | `0x30` | case `WGEN` (`case-wgen.cpp`), collated Unicode keys, cp1252: `W` and `O` fields, every code unit U+0001–U+00FF and some words, a machine tag by `i4create`, then `GENERAL`, Avaya and GENERAL cp850 tags by `i4tagAdd` — with the **character** `collateName` set around the call, because `i4tagAdd` reads that one for a wide tag (`i4add.c:746-750`). No descending collated tag: the reference dies with an access violation dumping one |

**A known intermittent crash.** Now and then a run dies with an access violation (0xC0000005)
while writing `LONGNAME.query.dump.txt`: the run stops there, that file is left empty, and no later
case is written. It was seen twice on 2026-12-10, each time with 83 files written. Every rerun was
clean and byte-identical. It looks like the reference reading uninitialised memory in a relation's
query or count (`specs/RELATIONS.md` §11.6 notes `relate4count` reading `isInitialized`
uninitialised). After a run, check that every expected file is there and none is empty, then rerun if
not.

One case is not a corpus case at all:

| File | Version | Exercises |
|---|---|---|
| `benchmark\PERF10K.DBF` | `0x30` | the **benchmark** case: 10 000 records, a `C(20)` tag four levels deep and an `N(12,2)` tag three levels deep. A workload, not an expectation — it writes into a `benchmark` subdirectory and has **no dump**, because nothing asserts against its bytes, only against how fast they are read. It is the table step 009's audit measured, so its shapes are fixed by that measurement. See `net/corpus/README.md` |

`casePerf10k` is the only case that calls `finishUndumped` rather than `finish`,
and the only one that writes outside the output directory's root. Both are
deliberate and the case file says why.

Verified on the generated bytes: `headerLen` = 32 + n×32 + 1 (+263 for `0x30`);
the 263 reserved bytes all zero; `flags[8]` and `autoIncrementVal` zero, so the
VFP files have genuine-VFP shape with no CodeBase extensions (except `CMPMEMO`,
which exists to carry one); no trailing
`0x1A`; FPT header `blockSize` = 512 big-endian, matching the specs.

Genuine dBase III memo (version `0x83` + `.DBT`) is **not** producible here — it
is `S4MNDX`-only (`DBF-FORMAT.md` §2.1) and `.DBT` is outside the port's scope.
`F2XMEMO` is the closest reachable legacy-memo case.

## Three things about the index cases

**Indexes are built by the bulk path, not key by key.** Each case appends every record first and calls
`i4create` afterwards, which is what VFP's `INDEX ON` and CodeBase's own create do
(`r4reindexWriteKeys`, `CDX-FORMAT.md` §8.5) and what packs leaves tight. A tree grown one key at a
time through insert-and-split has a looser shape; that belongs to `WRITE`, where splitting gets ported.
`CDXCOLL`'s second tag is the one exception — `i4tagAdd` puts it in an existing file, which is also why
its `signature` byte is `0x00` where the first tag's is `0x01`.

**And query cases, since step 011.** `dump-query.cpp` sets each filter on a real `RELATE4` and reads
what the optimizer decided out of `RELATE4`/`RELATION4`, which are public structs: the tag matched to
each compiled node, `fullyMapped`, the candidate bitset **before** any residual filtering, and the
records returned in both orders. Every filter is then run a **second** time with
`RELATION4.bitmapDisable` set, which disables the optimizer (`m4map.c:341`) and leaves the reference
evaluating the filter per record — so the dump carries the reference's own scan truth beside its
optimized answer, and says whether the two agree. Seven of the corpus's 98 filters disagree: one is the
reference demonstrating a known defect on itself, six are it answering with a GENERAL tag whose
refusal is compiled out (ADR-59). `QRYGATE` isolates the unique, filtered and GENERAL refusals,
`CDXCOLL` (four filters, added with no index change) shows the GENERAL tag reached first, `CDXBASE`
supplies the filtered and integer refusals, `CDXDEEP` the ranges that cross leaf
boundaries, `CDXEXPR` everything about expression tags. Filters are chosen to cover every row of
`QUERY-OPTIMIZER.md` §8, plus every shape the constraint algebra folds — which is what took `CDXEXPR`
from 43 to 54, because until then no filter joined two terms over one tag by an `.OR.` whose union is
a single constraint, and that half of the algebra was gated by hand-written tests alone. They **must
not read the clock**: a `CTOD` filter would record a record set
that changes with the year.

**The dumps carry seek cases too.** `dump-index.cpp` derives ten to twelve search values per tag from
that tag's own keys — the first, last and a middle key, the first key of a run of duplicates, a prefix, a
value between two keys, one below and one above everything, an empty one and an all-pad one — then records
what `tfile4seek` returned and where it left the cursor. For every tag whose key transform is the
identity (a machine-collated character tag that cannot be null, where value bytes *are* key bytes — a
nullable tag's seek puts the `0x80` indicator in front, `D4SEEK.C:47-57`) it also records
`d4seekN`-then-`d4seekNextN` runs as record sequences. Two traps: `tfile4seek` **writes through the key
pointer it is given** on a descending tag, so every case is seeked from a fresh copy; and the
**length-taking** forms of the seek calls are required, because `T_BIN`'s keys hold `0x00` and the string
forms would stop there.

**Two library calls cannot be used, and both are worth knowing.** `tfile4count` returns 1 for any
descending tag (it tops the tag, landing at the physical last key, then skips forward physically), so
`dump-index.cpp` counts by walking with the direction-aware `tfile4dskip` instead. And `d4check`
reports every single-tag file as corrupt, because its block accounting flags the tag directory's header
and then each tag's header, which in an `.IDX` is the same block. Both are cited in
`CDX-FORMAT.md` §2.1 and §7.

**`IDXONE.IDX` is derived, and then verified.** CodeBase cannot write a single-tag file, so
`case-idxone.cpp` copies the tag header from offset 1024 to offset 0 and clears the compound bit —
two edits, no block moved, every node number still valid. Since `d4check` will not vouch for the
result, the case walks `IDXONE.cdx` and `IDXONE.IDX` side by side and requires the same key and record
number at every step. See ADR-25.
