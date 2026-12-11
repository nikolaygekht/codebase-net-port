# Architecture decisions

Why things are the way they are. Each entry records the **decision, what was rejected, and why** —
the part that is expensive to reconstruct and easy to relitigate.

This file holds *decisions*. It does not describe the architecture as it currently stands — that is
[`PORTING-PLAN.md`](PORTING-PLAN.md) §3–§4 — nor on-disk facts, which are [`specs/`](specs/).
A rule lives in the plan; the argument that produced it lives here.

**Conventions.** Newest last, never renumbered. Status is `accepted`, `open`, or `superseded by
ADR-NN`. An `open` entry is a decision we have consciously deferred, with what would settle it.
When a decision changes, add a new entry and mark the old one superseded — do not edit history.

---

## ADR-01 — The C library is a corpus generator, not a live oracle · accepted

**Context.** The original C library is the ground truth for every byte. Tests need that truth.

**Decision.** Consult it **offline**: it generates golden files into `net/corpus/`, the corpus is
checked in, and tests read the corpus. Building or testing CodeBase.NET never compiles or runs C.

**Rejected — making the C build a standing test dependency.** It would impose Windows + MSVC + x86
on every contributor and every CI run, to re-derive bytes that never change. Generating once and
checking in the result gives the same authority at a fraction of the friction, and makes the expected
bytes reviewable in a diff.

**Consequence.** Coverage is bounded by the cases the generator was taught. When an implementation
path turns out to be untested, the fix is a new generator case — never hand-written expected bytes.

## ADR-02 — The generator is Windows / MSVC / x86 / C++ · accepted

**Context.** A portable generator would be preferable.

**Decision.** Build the reference library as **C++**, **x86**, with **MSVC**, on Windows only.

**Not a preference — three hard constraints.** A Linux build is impossible from this source drop
(`S4UNIX` requires `p4port.h`, never shipped). The library requires C++ (`d4declar.h:563-571`
declares default arguments under `#ifdef __cplusplus` and call sites depend on them). The x64
(`S464BIT`) path has unresolved rot in the 64-bit file-offset layer.

**Consequence.** Only corpus *regeneration* needs Windows. ADR-01 keeps that off the critical path
for everyone else. Details in `test-files-generator/README.md`.

## ADR-03 — The bitmap query optimizer is the headline feature · accepted

**Context.** The optimizer began as a "later maybe"; byte-compatibility was framed as the goal.

**Decision.** Byte-compatibility is the *foundation*; the optimizer is the *point*. It is priority
**P1**, ahead of write support (P2), and needs only the read path — a query optimizer never writes.

**Consequence.** Its correctness rule outranks its performance: a wrong record set is far worse than
a slow one, so any term that cannot be proven safe to optimize falls back to scanning, and the
full-scan equivalence gate runs on every case, always (`PORTING-PLAN.md` §5 `QUERY`, risk R12).

## ADR-04 — No Visual FoxPro VM, for now · superseded by ADR-44

**Context.** VFP would be the better generator: it *is* the compatibility target, and CodeBase
demonstrably differs from it — `flags[8]`, `autoIncrementVal`, the `0x31` overloading, and a
VFP-incompatible auto-increment scheme.

**Decision.** Do not build one yet. Generate from CodeBase and keep every generated case in
genuine-VFP shape, labelling any case that deliberately exercises a CodeBase extension.

**Why.** VFP is not installed, would not start, and an XP VM is a large cost for a small number of
open questions.

**Revisit when** a *specific* question needs it, and batch them — see ADR-11. The natural point is
the `LOCKING` capability, which already flags live-VFP verification of the append path.

## ADR-05 — DotNetDBF is a cross-check, never a gate · accepted

**Decision.** `DotNetDBF` may be used to independently decode plain DBF field data; disagreement is
a useful signal. It never gates anything, and is never used for keys, indexes or memos.

**Why.** No CDX support at all, DBT rather than FPT memo, missing `Y`/`T`/`H`, and it defines `B` as
*binary* where VFP means *double* — so it can agree while meaning something different.

## ADR-06 — The corpus lives in `net/corpus/`, published by a script · accepted

**Decision.** Generated files land in the gitignored `test-files-generator/bin/out/`, and
`copy-corpus.bat` publishes them to `net/corpus/`, which is checked in.

**Why the two directories.** If tests read the generator's output directory, the generated tree and
the reviewed tree drift silently. Publishing is an explicit act that shows up in `git status`.

## ADR-07 — The DBF header date stamp is frozen, not masked · accepted

**Context.** DBF header bytes 1-3 are the date the file was last written, so regenerating the corpus
on another day would change three bytes in every file.

**Decision.** The generator overwrites those three bytes with a constant (2026-01-01) after closing
each table. The corpus is therefore byte-stable and regeneration produces no diff. This is the only
place the generator alters what the C library wrote.

**Rejected — masking the bytes in every comparison.** Weaker (it weakens every byte assertion, not
just this one) and it dirties the diff on every regeneration.

**Consequence.** The divergence still exists for the `WRITE` gates, where the port writes today's
date against a frozen corpus; there it is asserted explicitly rather than masked
(`PORTING-PLAN.md` §8).

## ADR-08 — dBase III memo is out of scope; FoxPro 2.x covers the legacy path · accepted

**Context.** A legacy-memo corpus case was wanted.

**Decision.** Use FoxPro 2.x (`0xF5` + `.FPT`, 10-byte ASCII memo reference) as the legacy-memo case.

**Why not genuine dBase III.** Version `0x83` + `.DBT` is `S4MNDX`-only (`DBF-FORMAT.md` §2.1) and
cannot be produced from the S4FOX build we compile; `.DBT` is also outside the port's stated scope.

**Consequence.** A second S4MNDX generator with dBase file and index support is wanted eventually,
but only after `QUERY` — it widens compatibility beyond the VFP target that justifies the port.

## ADR-09 — Trunk-based development · accepted

**Decision.** Work directly on `main`. No feature branches unless explicitly requested. Commit and
push only when asked.

## ADR-10 — Corpus tables carry no code page marker · superseded by ADR-18

**Context.** Every corpus table has `codePage` `0x00` (unmarked), because that is the CodeBase
default. Real VFP tables normally carry an LDID, which also decides the default index collation.

**Open.** Add a codepage-marked case before the port has to exercise the LDID→`Encoding` map
(`DBF-FORMAT.md` §8), or decide that unmarked is the only shape v1 supports.

## ADR-11 — Questions only a live VFP can settle · open

Deferred by ADR-04; batch them if a VM is ever built. **A VM now exists — ADR-44**, which authorises
these as item 4 of its run order. Still open: a VM being available is not the same as a script having
answered them.

- Does VFP distinguish tag `typeCode` `0x60` from `0xE0` as CodeBase does? (`CDX-FORMAT.md:672`)
- Should the port also implement VFP's *native* auto-increment (per-field descriptor bytes 19-23),
  which is incompatible with CodeBase's header-based scheme? (`DBF-FORMAT.md:359`)

## ADR-12 — MSVC toolchain is not pinned · open

`config.bat` takes whatever `vcvars32.bat` it finds first (this machine has MSVC 14.29 and 14.51; it
built clean on 14.51). Pin it for reproducibility, or keep it loose for convenience? Unresolved —
and low-stakes while ADR-01 keeps regeneration off the critical path.

## ADR-13 — Dump format: DBF/FPT half settled, index half open · superseded by ADR-24

**Settled and implemented** (`net/corpus/README.md`): raw header, on-disk field descriptors, the C
library's field view, and per-record raw bytes plus decoded values, with memo reference and contents.

**Still to design**, when CDX cases arrive: each tag's `(rawKeyBytes, recno)` walk, the `d4check`
result, and the standalone `value → key-bytes` table the `COLLATION` gate needs.

## ADR-14 — `CodeBase.Net`, with a capital B, everywhere · accepted

**Context.** The documents had drifted between `CodeBase.Net` (assembly, namespaces) and
`Codebase.Net` (solution file). Both spellings were in use before any code existed.

**Decision.** **`CodeBase.Net`** is the name, in one casing, everywhere it appears:

| Thing | Name |
|---|---|
| Solution | `net/CodeBase.Net.sln` |
| Library project, assembly, root namespace | `CodeBase.Net` |
| Test projects | `CodeBase.Net.Tests`, `CodeBase.Net.Golden`, `CodeBase.Net.Benchmarks` |
| SonarQube project key / name | `CodeBase.Net` / `CodeBase.NET` |

**Why.** The original product is *CodeBase* (Sequiter) — the capital B is theirs, and the port's
namespaces already used it. Settling one spelling before the solution exists costs nothing; settling
it afterwards means renaming projects, assemblies and a Sonar project with its history.

**Note.** The repository *directory* is `Codebase.Net`. Pre-existing, cosmetic, and not worth a
rename — it is not the assembly name and nothing references it.

## ADR-15 — API documentation is generated by docgen, so XML comments follow docgen's rules · accepted

**Context.** API help will be produced by Gehtsoft's **docgen** (`.claude/skills/docgen-skill`), whose
`cs2ds` extractor is not MSDN or DocFX. It understands a subset of the XML-doc tags and renders its
own BBCode; standard MSDN conventions applied blindly produce truncated briefs, inert links and
dropped emphasis.

**Decision.** Write every `///` comment to docgen's rules **from the first line of code**, not as a
later cleanup. The rules that bite (full set in the skill's `references/source-extraction.md`):

- the **first line of `<summary>` is the Brief** — one complete, standalone, plain-text sentence, on
  one line, never wrapped and with no inline markup; everything after it becomes the Details;
- **docgen BBCode, not XML formatting**: `[c]code[/c]`, `[i]`, `[b]` — `<c>` breaks the sentence
  across lines and `<i>`/`<b>` are dropped entirely;
- **`[clink=Fully.Qualified.Type]text[/clink]`, not `<see cref>`**, which renders inert or empty, and
  only ever in a detail paragraph;
- **no angle brackets or `->` arrows in prose**, not even escaped — write the words;
- **no `<remarks>`** — it is emitted nowhere and the content vanishes silently;
- never start a `///` line with `- ` or `* ` (it becomes a stray bullet);
- safe structural tags: `<summary>`, `<para>`, `<param>`, `<returns>`, `<exception cref>`, `<value>`.

**Why decide now.** Retrofitting these across a documented library is a mechanical but large edit,
and the failure mode is silent — the comments look fine in the IDE and only the generated help is
wrong. Costing nothing up front, it costs a sweep later.

**Rejected — write MSDN-style comments now, convert when docs are wired up.** The conversion is not
mechanical (briefs must be *rewritten* to fit one line, cross-references re-targeted), and nothing is
gained by deferring it.

**Consequence.** The library `.csproj` sets `GenerateDocumentationFile`. The docgen `doc/` project
itself is not built yet — it can be added whenever the public API stabilises, and the comments will
already be correct.

## ADR-16 — The dump format grows by optional tokens, never by new columns · accepted

**Context.** Adding the `VFPNULL` case (2026-08-09) meant the dump had to carry three new facts:
which fields are nullable, which are null in a given record, and the raw `_NullFlags` bitmap. The
obvious shape — a `nullable=` and `null=` column on every field line — would have rewritten all four
existing `.dump.txt` files, roughly 1 200 lines of churn, none of it a change in meaning.

**Decision.** New dump facts are emitted **only when they are true**. `nullable=1`, `null=1` and the
trailing `_NULLFLAGS` line appear on tables that have nullable fields and nowhere else. The four
pre-existing dumps regenerated **byte-identical**, verified before publishing.

**Why.** The corpus's value is that a diff is meaningful: a changed byte is either a bug or a
deliberate new fact. A format change that touches every file destroys that property for one commit,
which is exactly the commit where a real regression would hide. Optional tokens also keep the
absence informative — `[fields]` says `nullable=1`, so a record line without `null=1` unambiguously
means "nullable and not null".

**Rejected — always-emit columns.** More regular to parse, and a reader never has to know a token
can be absent. Not worth resetting the corpus's diffability, and the C# parser has to handle
optional trailing tokens anyway.

**Consequence.** The reader in `CodeBase.Net.Golden` parses trailing tokens as optional. This
convention binds the index half of the dump too (ADR-13) when CDX cases arrive.

## ADR-17 — Encoding providers are the host's to register, so the library has no dependencies · accepted

**Context.** DBF record text is stored in a code page named by the header's language-driver byte
(cp437/cp850/cp1252/cp1250, `DBF-FORMAT.md` §8). On .NET 8 those encodings are unavailable until
someone calls `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`. The library was
planned to reference `System.Text.Encoding.CodePages` and do that itself.

**Decision.** **The library never registers an encoding provider.** It calls
`Encoding.GetEncoding(int)` and uses whatever the host registered. The requirement is documented —
`README.md`, `FOR-DEVELOPERS.md`, and the XML docs on `Table.TextEncoding` and
`CodeBaseEngine.DefaultEncoding`. Two consequences:

- **`Table.TextEncoding` is lazy.** Resolving it at open would make a metadata-only read of a
  cp1252-marked table fail without a provider it never uses. Deferred, the failure comes from the
  call that actually needs an encoding.
- **`CodeBase.Net` ships with no NuGet dependencies at all.** `System.Text.Encoding.CodePages`
  becomes a test-project reference (the tests must register the provider to exercise decoding).

**Why.** Registering an encoding provider is a **process-wide side effect**. A library that performs
it on load changes `Encoding.GetEncoding` for every other component in the process, including code
that never touches this library — a decision its author never made and cannot see. Leaving it to
composition keeps the side effect where the application already owns such choices, and the cost is
one documented line of setup.

**Rejected — register it in a static constructor.** Convenient, and the failure mode it prevents is
real (a first `GetEncoding(437)` throwing far from the cause). But convenience does not justify
mutating global state on someone else's behalf, and the alternative is a documented one-liner.

**Rejected — keep the package reference unused, "just in case".** An unused dependency on the very
package this decision declines to use is a standing invitation to call `RegisterProvider` from
inside and quietly undo it.

**Companion.** The *fallback* encoding — for tables whose code-page byte is unmarked (`0x00`) or
unrecognized — is `CodeBaseEngine.DefaultEncoding`, defaulting to cp437 to match the C library's
treatment of unmarked files. A recognized marker always wins: the file is authoritative about
itself. Supersedes the dependency line in `PORTING-PLAN.md` §3.1 and `CLAUDE.md` §Technology stack,
both updated.

## ADR-18 — Two code-page-marked corpus cases, marked with bytes CodeBase itself will not set · accepted

**Context.** Closes ADR-10. Every corpus table left `codePage` at `0x00`, so `CodePageMap`'s real
branches had nothing behind them and a reader that ignored header byte 29 outright would have passed
the whole suite. Step 002 decodes record text, which is where the byte first matters.

**Decision.** Two cases, both version `0x30` with a memo: **`CP1251.DBF`** marked `0xC9` (Windows
Cyrillic, single-byte) and **`CP936.DBF`** marked `0x7A` (Simplified Chinese GBK, multi-byte). Both
carry text no ASCII-only reader could invent, in the record *and* in the memo. Neither byte is one
CodeBase's own setter accepts — `c4setCodePage` takes only cp0/437/850/1252/1250 (`c4set.c:727-745`)
— so the generator assigns `CODE4.codePage` directly, which `d4create` writes verbatim into the
header with no validation (`D4CREATE.C:1391`) and `d4open` reads straight back (`D4OPEN.C:2217`).

**Why two, and why these.** The single-byte and multi-byte halves fail differently, and only the
second is dangerous:

- **A single-byte page** is a pure interpretation question. `CP1251` sweeps `0x80-0xFF` whole across
  eight rows, including `0x98`, the one byte cp1251 leaves undefined — so what a reader makes of an
  undefined byte becomes a decision rather than an accident.
- **A multi-byte page breaks byte-wise reasoning.** GBK trail bytes are `0x40-0xFE`, overlapping
  ASCII: `CP936`'s `TRAIL` field holds characters whose second byte is `\`, `|`, `A`, `~`, `@`, so
  anything scanning a character field for a delimiter finds bytes that are not characters. And
  because a field width is a byte count, a character can be **cut in half at the field boundary**:
  the `CUT` field is seven bytes wide and is given eight, leaving a dangling lead byte as its last
  byte. Odd memo payload lengths do the same on the FPT path. This is what VFP itself produces.

**Why a byte the C library refuses to set.** VFP stamps `0xC9` and `0x7A` on real tables, and this
port has to read real tables. The alternative — using `0xC8`/cp1250, the only non-Western page
CodeBase blesses — would gate an enum value the port already names while leaving untested the case
that actually appears in the wild: a language driver the port has never heard of. Writing the byte
directly is not a divergence; it is the same store CodeBase performs, reached without its setter's
opinion.

**Rejected — cp1250 (`0xC8`) alone.** Cheapest, and it keeps the corpus inside the set the C library
understands. But it exercises no multi-byte behaviour at all, and multi-byte is where a decoder that
counts bytes as characters silently produces wrong text rather than an error.

**Rejected — Shift-JIS (`0x7B`) as the multi-byte case.** Equally sharp (its trail range also
overlaps ASCII) and a fine alternative. GBK was chosen for breadth of lead-byte range.

**Open — the port names neither byte yet.** `CodePage` holds exactly CodeBase's five values, so both
tables resolve to `CodePage.Unknown` and fall back to the default encoding. That is asserted, not
assumed (`TableMetadataGoldenTests`). Whether the enum grows to the standard VFP language-driver set
— and whether an unrecognized marker should keep falling back silently — belongs to **step 002**,
where text decoding first depends on the answer. The corpus now makes either choice testable.

## ADR-19 — The Visual FoxPro documentation is the authority for the code-page mark · accepted

**Context.** Closes the open item in ADR-18. Step 002 decodes record text, so it needs header byte 29
to resolve to an encoding. `original/source/` cannot answer: `d4defs.h:1923-1933` names five constants
(cp0, cp437, cp850, cp1252, cp0004, cp1250), nothing in the C mentions `0xC9`, `0x7A` or "language
driver", the shipped manual never discusses code pages, and `original/examples/DATA/` carries only
`0x00` and `0x03`. Meanwhile `d4create` writes the byte verbatim and `d4open` reads it back unchecked,
so a file may carry any of 256 values — and real VFP files do.

**Decision.** **Visual FoxPro's documentation is the source of truth for mark → code page**, and it
is the only fact in `claude/specs/` that is not cited to `FILE.C:line`. The 26 marks it defines are
reproduced in `DBF-FORMAT.md` §8.1 with both source URLs: [Table File
Structure](https://learn.microsoft.com/en-us/previous-versions/visualstudio/foxpro/aa975386(v=vs.71))
for the field and [Code Pages Supported by Visual
FoxPro](https://learn.microsoft.com/en-us/previous-versions/visualstudio/foxpro/aa975345(v=vs.71))
for the values. CodeBase's five constants remain documented as *what the engine does with the byte* —
which collations it can build, which values its setters accept — never as what the format permits.

**Why VFP and not CodeBase.** `CLAUDE.md` states the target: byte-for-byte Visual FoxPro
compatibility, with CodeBase as the reference implementation we can execute. Where the two disagree
about **the format**, VFP is the format. CodeBase's list is the subset one C library chose to
interpret, and treating it as the format's definition would silently misread ordinary Cyrillic and
CJK tables — the files this port most needs to read correctly.

**`0x04` resolved in VFP's favour.** CodeBase calls it `cp0004`, "unknown codepage 4, potentially for
backwards support" (`d4defs.h:1930-1931`), and refuses it for GENERAL collation (`i4init.c:404`). VFP
documents it as 10000, Standard Macintosh. It resolves to 10000. CodeBase's own comment declines to
claim knowledge, so there is no real conflict of authorities — only a gap and a fact.

**Rejected — CodeBase's five values only.** Self-consistent, fully source-cited, and wrong about the
world: `0xC9` and `0x7A` would fall back to cp437 and produce mojibake from correctly marked files,
and `0x04` would stay unnamed.

**Rejected — the wider "xBase" mark table in circulation.** Per-language OEM blocks at `0x08`-`0x37`,
plus `0x4D`-`0x50`, `0x57`-`0x59`, `0x86`-`0x88`, `0xCC`; roughly fifty marks, many-to-one onto the
same code pages. It is not VFP's table, no authority we can name defines it, and its many-to-one shape
would push a lossy normalization into the write path. Anything outside VFP's 26 is an **unrecognized
mark**, which is a defined outcome, not a failure.

**Consequences for step 002.**

- **Three outcomes, not two.** Unrecognized mark / recognized mark whose code page .NET cannot supply
  / recognized and available. Verified on .NET 8 with `System.Text.Encoding.CodePages` registered: 24
  of the 26 resolve, while **620 (Mazovia) and 895 (Kamenicky) throw `NotSupportedException`** — they
  are not Windows code pages. `CodePageMap` currently collapses the first two together.
- **The raw byte stays authoritative.** `Table.CodePageByte` is what round-trips; a resolved code page
  is derived and must never be written back in its place.
- **`CodePage`'s shape is now a design question, not an open fact.** Its members are marks, its names
  describe code pages, and it currently mixes CodeBase's `Reserved = 0x04` in with them. Settle it in
  step 002's `DESIGN.md`.
- **Decoding is not collation, and collation is not reachable.** For a GENERAL tag CodeBase handles
  only cp1252/cp0/cp437/cp850, errors on cp1250/cp0004, and silently sets nothing for anything else
  (`i4init.c:377-404`), with translation tables declared for 1252 and 437 alone
  (`d4declar.h:3007-3009`). A 1251 or 936 table's index keys therefore have **no reference behaviour
  to port and no gate available** — a `COLLATION` scope limit to record when that capability opens,
  and a reason to keep text decoding and key building in different types.

## ADR-20 — `CodePage` names the marks; `Table.CodePageNumber` reports the number · accepted

**Context.** ADR-19 settled *what* the marks mean and left the API shape open; ADR-18's "the port names
neither byte yet" is closed by this entry. The trigger was finding that `Table.TextEncoding` already
shipped wrong answers: `CodePageMap.EncodingFor` hard-coded four numbers, so 22 of the 26 documented
marks silently fell back to cp437. The spec and the code disagreed, so by `CLAUDE.md` the code had the
bug — this is a correction to step 001's output, not step 002 scope, and needs no `DESIGN.md` gate.

**Decision.** Three rungs, byte → code page → encoding, each usable on its own:

- **`CodePage`** keeps naming the format's closed set, extended from 6 members to all 26 marks plus
  `Unmarked` and `Unknown`. A member's *value* is the mark, so `Cp1251 = 0xC9`; `Reserved = 0x04`
  became `Cp10000` (ADR-19). An enum is the right shape because the set is closed and documented, and
  it survives in generated help as the list of legal marks.
- **`Table.CodePageNumber`** is new: `int?`, the number a caller passes on to an encoding. Null covers
  both an unmarked table and an unrecognized mark; `CodePage` tells those two apart. It needs no
  encoding provider and answers even for the two marks .NET cannot supply an encoding for, because a
  code page number is *shape*, not text (ADR-17).
- **`Table.CodePageByte`** stays the value that round-trips. A resolved code page is derived and is
  never written back in its place.

**Rejected — drop the enum, expose the byte and the number only.** Genuinely simpler, and `Cp1251` does
duplicate what `1251` already says. Rejected because the mark set is a closed documented vocabulary
worth naming in the public surface and in generated docs, and because `Unmarked` versus unrecognized
reads better as two named values than as `byte == 0` versus `number is null`.

**Consequence.** `Lookup`'s failure message now distinguishes the two marks whose code page no provider
supplies — 620 Mazovia and 895 Kamenicky are FoxPro-era DOS pages Windows never defined, so "register
a provider" is not the fix and the message says so. `CodePageMapTests` gates all 26 marks, their
one-to-one-ness, the `0x04` resolution, and that resolving a number never touches an encoding.

**Open — the unmarked default rests on a weaker footing than ADR-17 claims.** ADR-17 justifies
`UnmarkedCodePage = 437` as matching "the C library's treatment of unmarked files", but the only place
the C library actually interprets `cp0` treats it as **Windows ANSI**: `i4init.c:387`, "code page 0
uses windows ansi by default", for GENERAL collation. There is no transcoding path to compare against
because the engine transcodes nothing, so neither 437 nor 1252 is *witnessed* for text. Settle it in
step 002, where the default first shows through in a decoded string.

## ADR-21 — Text decoding recovers what it can, and an unmarked table is cp437 · accepted

**Context.** Step 002 decodes a character field for the first time, and three questions it cannot avoid
were all standing on defaults nobody chose. ADR-20 left the unmarked default open. The two code-page
corpus cases (ADR-18) made `Encoding`'s inherited behaviour visible: a GBK character cut in half by a
field boundary — `CP936.CUT` is `C(7)` given eight bytes, so it ends on a dangling lead byte in every
one of its 32 records — silently becomes U+FFFD, and a byte the code page leaves undefined (`0x98` in
`CP1251.SWEEP`) passes through to U+0098. And the dump records a character field's raw bytes with no
decoded string, so the C library is silent on what the field should *read* as.

**Decision.** Four parts, all settled here rather than by `Encoding`'s defaults.

- **An unmarked or unrecognized table decodes as cp437.** `CodeBaseEngine.DefaultEncoding` keeps the
  ADR-17 default and ADR-20's open item is closed in its favour. `i4init.c:387`'s "code page 0 uses
  windows ansi by default" is a **collation** default for a GENERAL tag, not a text default; it decides
  which translation table builds an index key, and the engine still transcodes nothing. A recognized
  marker always wins — the file is authoritative about itself (ADR-17).
- **Decoding recovers as much text as the code page allows, and never throws.** A truncated
  multi-byte character yields its complete characters plus **U+FFFD** for the dangling byte, and a
  byte the code page leaves undefined yields whatever that code page maps it to rather than an error.
  A caller who must tell data from damage reads `GetRawBytes`, which is in the public surface for
  exactly this. **The replacement character is asked for explicitly** — `Encoding.GetEncoding(n,
  EncoderFallback.ExceptionFallback, new DecoderReplacementFallback("�"))` — and this is a
  correction to what an earlier note claimed: .NET's default for the legacy code pages is an
  *internal best-fit* fallback that yields **`?`**, and `DecoderFallback.ReplacementFallback` is also
  `?`, not U+FFFD. Verified by running it. A question mark is indistinguishable from one the file
  holds, which defeats the point of marking damage at all; and taking the provider's default would
  make the behaviour depend on which provider the host registered, which ADR-17 puts outside our
  control. The encoder fallback throws because this library only reads.
- **The gate asserts decoded text, not only bytes.** Character fields are compared as strings decoded
  through the table's code page, on top of the raw-byte comparison the dump supports. The expected
  strings come from the generator's own documented input (`DEV_APPROACH.md` §4), because the dump has
  none — `Привет, мир`, `Компьютеры`, `中文测试`, `乗亅丄亊丂俓`.
- **`GetString` returns the field's full declared width, trailing blanks included.** This is what
  `f4str` does — it copies `field->len` bytes and null-terminates, with no trimming anywhere, and there
  is no `f4trim` in this source drop (`F4STR.C:206-243`). So `CP936.TEXT`, a `C(20)` holding four
  characters, reads as `中文测试` followed by twelve spaces. **Whether to offer automatic trimming as an
  opt-in is deferred to an evaluation sub-step** (`002/PLAN.md` step 8a), not decided here.

**Why.** A DBF field width is a **byte** count, not a character count, so `C(8)` in cp936 holds eight
bytes — at most four characters — and the C library truncates at the byte boundary with no regard for
where a character ends. Half characters are therefore not a corruption case but an ordinary one, which
is why the corpus pins them down in every record rather than in one. Refusing such a field would make a
whole table unreadable over one truncated character the file has held for decades; returning `中文测`
plus a marker keeps the row usable and loses nothing that `GetRawBytes` cannot recover.

**Rejected — throwing on a malformed sequence** (`DecoderExceptionFallback`). It converts a data
condition into a control-flow event on the hottest read path, and the caller cannot see the good half
of the field even though the bytes are right there.

**Rejected — dropping the dangling byte silently.** Same recovered text, no marker, and the loss is
then undetectable without re-reading the bytes.

**Rejected — cp1252 for unmarked tables.** The only C-side evidence for it is a collation default
(above), and changing the documented default of `CodeBaseEngine.DefaultEncoding` on that footing would
trade one unwitnessed number for another while breaking anyone who already set it.

**Rejected — trimming trailing blanks in `GetString`.** It reads better for the `C` field that holds a
name, and it is what most callers want. Rejected as the *unconditional* behaviour because padding is
information the file actually holds: trimming is one `TrimEnd()` at the call site, while un-trimming is
impossible, and a reader that silently discards bytes is the wrong default for a library whose whole
premise is reproducing what the file says. Deferred, not dismissed — see step 8a.

**Consequence.** Closes ADR-20's open item and `002-dbf-records-and-fields/DESIGN.md` Q3-Q6. The gate
asserts the padded form regardless of how the trimming evaluation lands, because the padded form is
what the bytes are.

## ADR-22 — Trimming a character field stays at the call site, but not as `TrimEnd()` · accepted

**Context.** ADR-21 settled that `GetString` returns the field's full declared width, blanks
included, because that is what `f4str` returns and because un-trimming is impossible. It deferred the
separate question of whether the library should *offer* trimming, as step 002's sub-step 8a. Almost
every caller reading a `C` field holding a name or a code wants it trimmed, so the question is not
whether trimming happens but where.

**Decision.** **No trimming mode, and no trimmed accessor for now.** `GetString` is the only string
accessor and it returns the padded width. What this evaluation adds is a documented warning rather
than an API: the obvious call-site fix, `GetString(f).TrimEnd()`, is **subtly wrong**, and the XML
docs on `GetString` say so. Callers should write `TrimEnd(' ')`.

**Why not a `TrimTrailingBlanks` mode** on the engine or the table. It is the same objection Decision 4
of step 002 raised against porting `errGo`: a library-wide switch makes every call site ambiguous
about what it returns, and the ambiguity is worst exactly where it matters, in code that reads a field
far from wherever the flag was set. Two tables opened by the same engine would answer differently for
the same bytes, and a helper function taking a `Table` could not know which it had.

**Why not a `GetTrimmedString` accessor**, which has none of the mode's problems and was the leading
candidate. Rejected **for now**, on the ground rule that speculative API is not added ahead of a
caller: it is two lines whenever it is wanted, nothing in the port needs it, and adding a second
string accessor before there is a consumer commits the public surface to a distinction that may want
different edges later — trailing blanks only, or leading too, or the memo path as well. Revisit when
the first real caller appears; the cost of adding it then is the same as the cost of adding it now,
and by then its edges will be known.

**The trap worth documenting.** `string.TrimEnd()` with no argument trims *all* trailing whitespace,
including tabs, carriage returns and newlines. A DBF character field is padded with spaces
specifically, and a tab or a newline at the end of one is **data** — a fixed-width field is a
perfectly ordinary place to store a line of text. So the naive fix silently deletes content for
exactly the callers most likely to reach for it. `TrimEnd(' ')` is right; `TrimEnd()` is a data-loss
bug that no test in this repository would catch, because the corpus pads with spaces only.

**Consequence.** Closes step 002's sub-step 8a. No public surface changes; the `GetString`
documentation gains the warning. If a `GetTrimmedString` is added later it must trim `' '` only, and
this entry is the reason.

## ADR-23 — Compressed memo entries are refused until the corpus can gate them · superseded by ADR-55

**Context.** An FPT entry declares a type; type 3 means the payload is compressed. It is a CodeBase
extension — `code4memoCompress`'s own comment says "note that those memo files are then incompatible
with FoxPro" (m4memo.c:31-32) and `d4data.h:4296` records the type as a 2002 addition. Step 003 had
to decide what a reader does when it meets one.

**Decision.** **Refuse, with a message that explains rather than merely rejects.** `MemoReader`
throws on type 3, names the field, the record and the block, and says whether the table was created
with the extension enabled — `FeatureFlags.MayHaveCompressedMemos` is parsed from DBF `flags[1]` at
open (D4OPEN.C:2193-2195), so the two cases read differently: "the table was created with compressed
memos enabled, so others are likely" versus "the table does not declare compressed memos, so this
entry is unexpected".

**Why — and what the reason is *not*.** Three things were run together in an earlier draft and are
kept apart here, because the wrong one was doing the work:

- **"zlib is not in the source drop"** — true and irrelevant. Reading needs no dependency at all:
  `System.IO.Compression.ZLibStream` is in the base class library, so ADR-17's no-dependency rule is
  untouched. Adding zlib to the generator is ordinary work.
- **"the stream format is unknown"** — no longer true. `source/zlib.h` is in the drop (v1.1.4) and
  the sibling compressor that survived, `connect4lowCompress`/`connect4lowUncompress`
  (c4conlow.c:69-152), uses zlib's high-level `compress2()`/`uncompress()`, which are RFC 1950
  wrapped rather than raw deflate. The entry layout is 4-byte native-endian uncompressed length then
  the stream (m4file.c:199-212), and the trailing flag on `c4compress` that produces the prefix is
  `1` at the memo call site and `0` everywhere else.
- **"no corpus case exists"** — true, and the actual reason. Every one of the 153 non-empty entries
  in the corpus is type 1, because the generator compiles with `S4OFF_COMPRESS`. An inflate path
  with nothing to check it against is a decoder no test can contradict, which `DEV_APPROACH.md` §4
  rules out.

**Rejected — treating "CodeBase-only" as a reason to skip it.** An earlier draft argued that type 3
is not worth supporting because no Visual FoxPro file will hold one. That is backwards for this
project and the argument is recorded so it is not made twice: this is a port *of CodeBase*,
`CLAUDE.md` requires that files the original C library writes are read correctly here, and the
likely user is migrating an existing CodeBase application. If that application ever called
`code4memoCompress`, its memo files hold type-3 entries and refusing them refuses the data the user
came for. Being CodeBase-only argues *for* support.

**Rejected — inflating now and gating later.** It would very likely work, and "very likely" is not a
gate. A file from a `S4COMPRESS_QUICKLZ` build (D4all.h:126) would also inflate to nonsense rather
than to an error, because nothing in the entry records which algorithm wrote it.

**Open — what would close this.** A `CORPUS` step: add zlib to the generator, reconstruct the
`c4compress` wrapper from the layout the reader pins down, and add a case with `code4memoCompress`
enabled and a payload longer than one block (writing is opt-in *and* only fires above one block,
m4file.c:734-743). Once that case exists the reader is a few lines over `ZLibStream`. The
recommendation is to do it as its own step; it was deliberately kept out of 003 so that step stayed
one subsystem wide.

## ADR-24 — The index half of the dump is a sibling file, not new sections · accepted

**Context.** ADR-13 settled the DBF/FPT half of `<NAME>.dump.txt` — raw header, on-disk descriptors,
the C library's field view, per-record bytes and decoded values, memo reference and contents — and
left the index half to be designed when CDX cases arrived. Step 004 brings them.

**Decision.** The index half lives in **`<NAME>.cdx.dump.txt`** (`<NAME>.idx.dump.txt` for a
single-tag file), a sibling of the table's dump rather than more sections inside it. It carries the
file-level header, the tag-directory entries, and per tag: the header fields, the `(key bytes, record
number)` sequence in navigation order, and every block's structure — attribute, key count, siblings,
the leaf bit widths and masks, and **each leaf entry's stored duplicate and trail counts**. The
`d4check` result is recorded in it. The DBF/FPT half of ADR-13 stands unchanged; this entry supersedes
only its open half.

**Rejected — extending `<NAME>.dump.txt` with `[tags]`/`[keys]` sections.** Three reasons. The two
halves are produced by different generator code over different library APIs, and a file per
concern keeps a regression in one from rewriting the other's bytes. A deep table's index dump is
larger than its record dump, and mixing them makes both unreviewable in a diff — legibility in review
is the whole reason the dump is text. And the strict section reader (`CorpusDump` refuses a section
it has never heard of, so a hole cannot pass as success) stays simpler with one reader per file shape.

**Rejected — dumping the index by re-reading the bytes**, as the DBF header half legitimately does.
A DBF header is a few shifts and an or; a bit-packed leaf is the highest-risk decode in the port
(R1), and a generator that interprets it would be grading our own homework — our writer and our
reader agreeing with each other and with nothing else. Every value in the index dump therefore comes
from the C library's own structures: keys from `tfile4key`/`tfile4recNo`, block structure from the
live `B4BLOCK` at `tfile4block(t4)`, per-entry counts from the library's own `x4dupCnt`/`x4trailCnt`
macros (d4declar.h:1807-1854).

**Consequence.** ADR-16 still governs growth: the sections gain optional tokens, never new columns.
Step 005 adds a seek section the same way.

## ADR-25 — The single-tag `.IDX` corpus case is derived from a single-tag `.CDX` · accepted

**Context.** Reading a compact single-tag index file is in scope (`PORTING-PLAN.md` §2.1): CodeBase
reads one — a tag header at file offset 0 with `typeCode < 0x40`, the tag named after the file
(u4namePiece, i4index.c:1694, 1814-1825) — and a CodeBase application that called
`i4open("X.IDX")` has these files. But the library **cannot write one**: `i4create` always builds a
compound file with a tag directory at `typeCode = 0xE0` (i4create.c:847). So there is no way to have
the reference implementation generate the case, and `original/examples/DATA/` contains no `.IDX` at
all (and is never a gate).

**Decision.** The generator builds `IDXONE.CDX` with exactly **one** tag and derives `IDXONE.IDX`
from it with the smallest edit that exists: **copy the 1024-byte tag header from offset 1024 to
offset 0, and clear the compound bit** (`typeCode` 0x60 → 0x20). Nothing else moves. Node numbers are
byte offsets, so leaving every tree block where it is keeps `root`, both sibling pointers and every
child pointer valid; the old header copy at offset 1024 becomes unreferenced space, which the format
tolerates because freed blocks are ordinary. The C library then **opens the derived file and writes the
dump from it**, and both files stay in the corpus, so the same tree is read through both shapes and the
sequences must agree.

**Correction, found while executing this step.** The paragraph above originally had `d4check` certify
the derived file. It cannot — and **no** single-tag file can be checked by it, whoever wrote it.
`i4checkBlocks` flags the two blocks of the tag directory's header (i4check.c:889-894) and then walks
the tag list flagging each tag's header (i4check.c:905-914); in a single-tag file the tag list *is*
`{tagIndex}` (i4index.c:1824) and its header is at node 0, so the flag is already set and it returns
`e4index`. The witness is therefore the other half of the plan, which is the stronger one for what the
derivation actually claims: the generator walks `IDXONE.cdx` and `IDXONE.IDX` side by side and requires
the same key and record number at every one of the 300 steps. `d4check` has already certified the
`.cdx`, whose tree blocks these are byte for byte, so what is left to prove is only that the header at
offset 0 with the compound bit cleared reads as one tag over that same tree — which an identical walk
proves exactly. Recorded as a format fact in `CDX-FORMAT.md` §2.1.

**Why this is honest.** Generation authority and verification authority are different things. The
bytes of every tree block are the C library's, unmodified; the derivation asserts exactly one claim —
that the compound bit is what distinguishes the two shapes — and the reference implementation then
reads the result and is held to agreeing with itself about it. Compare the alternative, which is a
corpus case with no verification at all.

**Rejected — hand-assembling an `.IDX` from `CDX-FORMAT.md`.** That is the self-consistent
misunderstanding `DEV_APPROACH.md` §4 exists to prevent, and it would also have to rewrite every node
number in the file.

**Rejected — leaving `.IDX` out of scope.** It is the same S4FOX format through a different entry
point; support costs one strategy resolved at open. Non-compact FoxPro 2.x `.IDX` files remain out —
their flags byte carries neither 0x20 nor 0x40, so `typeCode < 32` and the C library refuses them
too (i4index.c:1706).

**Consequence.** The derivation is generator code with a comment, not a checked-in patched file, so
regeneration reproduces it. It is listed for external live-VFP confirmation under ADR-11.

## ADR-26 — The key pad character is supplied to the CDX reader until `EXPR` exists · accepted

**Narrowed by ADR-27**, which limits everything below to *machine-collated* tags: a non-empty
`sortSeq` fixes the pad character at `'\0'` on its own, so only machine collation is ambiguous.

**Context.** Reconstructing a stored key needs the byte its trail count stands for: `' '` for a
machine-collated character key, `'\0'` for numeric, date, currency and collated keys
(i4init.c:557-602). **The file does not store it, and — for a machine-collated tag — it is not
derivable from the header.** The C
library knows because it parses the key expression and asks its type (`expr4type`); the header holds
the expression *text* and no type at all. `CDX-READ` is otherwise reachable without the expression
engine, because keys are read rather than recomputed.

**Decision.** The CDX reader takes the pad character as an **input**: a `PadCharacterResolver`
delegate supplied at open. The tag directory uses the known fact `' '` (i4init.c:520-525). Golden
tests pass the `pChar` the corpus dump records — a value produced by the reference implementation,
used as test *input*, which `DEV_APPROACH.md` §4 permits. When `EXPR` lands, the resolver is
implemented over the expression's type and a test asserts the derived value equals the dump's for
every corpus tag; only then does the reader become self-sufficient.

**Rejected — inferring the key type from `keyLen`.** 8 bytes means numeric except when a character
field is 8 wide. A wrong pad character corrupts the padded tail of every key in the tag, silently,
and breaks comparison rather than parsing — the failure class this project cares most about.

**Rejected — exposing keys as significant bytes plus a trail count and letting callers pad.** It
pushes a format detail onto every caller and makes the corpus gate compare something that is not a
key.

**Consequence.** `CDX-READ` cannot be called *complete* until `EXPR` supplies the resolver; step 004
closes the decode, not the dependency. `PORTING-PLAN.md` §5 records it under `CDX-READ`'s "needs".

## ADR-27 — Collated tags are read without collation tables; only machine-collated tags need a supplied pad character · accepted

**Context.** ADR-26 said the pad character a key's trail count stands for is "not derivable from the
header", and step 004's first draft refused any tag whose `sortSeq` was not machine collation, on the
grounds that `COLLATION` owns the tables. Both statements conflated **generating** a key with
**reading** one.

**Decision.** Step 004 reads machine-collated **and GENERAL-collated** tags. What a reader actually
needs, all of it table-free:

- **Selecting the collation is a string compare and a code page.** `""` ⇒ machine; `"GENERAL"` ⇒
  cp1252 / cp437 / cp850 by **the data file's** code page (cp0 defaults to cp1252; cp1250 and cp0004
  are refused by the C library itself); `"CBnnnnn"` ⇒ a custom ordinal; anything else ⇒ `e4index`
  (i4init.c:372-418).
- **A non-machine collation fixes the pad character at `'\0'`** (i4init.c:596-604). ADR-26's problem
  therefore exists *only* for machine collation, where it is `' '` for a character key and `'\0'` for
  numeric, date and currency keys. This entry narrows ADR-26 to that case; the resolver seam and the
  `EXPR` dependency are unchanged for it.
- **Traversal compares nothing.** The tables exist to turn a *search value* into key bytes, which is
  step 005's seek, and to re-derive a key from a field value, which is the `COLLATION` gate.

**Why do it now rather than later.** `KEY-COLLATION.md` §3.7 records that the GENERAL head+tail key
layout is **verified from source only** — not one of the 33 shipped sample CDX files carries a
`GENERAL` `sortSeq`, so nothing in the repository has ever confirmed it against real bytes (R11). A
generated case closes that gap and gates three things machine collation cannot reach: the head/tail
layout itself, `keyLen = 2 × the field width` (`keySizeCharPerCharAdd`, i4create.c:1040) — so `keyLen`
stops tracking a field's width, which a reader could otherwise assume forever — and `pChar = '\0'` on
a **character** tag, which is precisely what a wrong pad-character assumption corrupts. The cost is
one 32-record table with the same field indexed twice: the GENERAL arrays are already compiled into
the generator (`i4conv.c:309` includes `coll4arr.c`; cp1252, cp437 and cp850 have static arrays).

**Rejected — refusing every non-machine `sortSeq` until `COLLATION` lands.** It would have left the
port unable to open ordinary VFP indexes (GENERAL is VFP's default collation for a marked table) for
no technical reason, and left the spec's least-verified section unverified for longer.

**Still refused:** `"CBnnnnn"` custom collations, whose tables are disk-loaded
(`collate4test` is `MUST4LOAD_ARRAY`, i4conv.c:363-365) so no corpus case can gate them; and any
`sortSeq` the C library rejects, reproducing i4init.c:418 with the collation named.

**Consequence.** Seeking a *collated* tag still needs `COLLATION`, because the search value must be
translated before it is compared, and the descending-seek key increment is collation-dependent
(I4TAG.C:2092-2151). Step 005 states that boundary explicitly rather than discovering it.

## ADR-28 — A tag's key type comes from the table's field descriptors when its expression is a bare field name · accepted

**Context.** ADR-26 established that a machine-collated tag has to be *told* the byte its trailing-pad
counts stand for, because a tag header records the key expression's *text* and not its type, and said
`EXPR` would answer it. Step 006 wires a tag to a table, and at that point the answer is available from
somewhere much smaller than an expression engine: the table's own field descriptors.

**Decision.** When a tag's expression is, after trimming, **the name of a field of the table it belongs
to** — matched case-insensitively, as the C library upper-cases field names on open — that field's type
*is* the key's type, and the pad byte follows from the C library's own mapping (i4init.c:557-604):
`' '` for a character key under machine collation, `'\0'` for a character key under any other collation
and for every numeric, currency, date and datetime key. Anything else — a name that matches no field, a
composite expression such as `UPPER(NAME)` or `STR(ID)+CITY` — is **refused when the tag is first
used**, naming the expression, and waits for `EXPR`. In practice that means the pad byte is resolved
lazily, on the first `SelectTag` or `…Indexed` call naming the tag, and never at open.

**Why this is exact and not a heuristic.** The rule is not "guess the type from the expression"; it is
"if the expression is a field reference, the type is that field's". That is what `expr4parseLow`
computes for the same input, by a much longer route. All 18 corpus tags are of this shape, as are the
overwhelming majority of the 56 tags in the shipped `original/examples/DATA/` samples — indexes on a
bare field are what applications write.

**Refused at selection, not at open.** One tag with an expression this port cannot type must not make
the whole table unopenable, and the C library agrees by construction: it does not care about a tag
until something asks it to. So `OpenTable` succeeds, `Tags` lists every tag the file holds, and only
`SelectTag` on an unresolvable one fails.

**Rejected — inferring the type from `keyLen`.** Eight bytes means a numeric key except when a character
field is eight wide, and four means an integer except when a character field is four wide. A wrong pad
byte corrupts the padded tail of every key in the tag, silently, and breaks comparison rather than
parsing — the failure class this project cares most about.

**Rejected — waiting for `EXPR`.** It would leave the port unable to navigate by index at all, for the
sake of tag shapes no corpus case holds, and `EXPR` is a substantially larger subsystem than the step
that needs this.

**Consequence.** ADR-26's resolver seam stays, and this is its first real implementation; a test may
still supply a pad byte directly, which is what the internal 004 and 005 gates do. When `EXPR` lands it
replaces the refusal branch only, and a test then asserts that the derived type agrees with this rule
for every corpus tag — the two must never disagree where both apply.

---

## ADR-29 — A selected tag skips like `d4skip`; the four `…Indexed` methods position like `d4top` · accepted

**Context.** Step 006 gives tag-order navigation two surfaces: `Top`/`Bottom`/`Skip` with a tag
selected, and `GoFirstIndexed`/`GoLastIndexed`/`GoNextIndexed`/`GoPreviousIndexed`, which name the tag
per call. They share one cursor per tag and visit the same records in the same order. They disagree on
one thing: what a move that could not be made leaves behind.

**Decision.** `Skip` reproduces `d4skip`'s tag path exactly (CDX-FORMAT.md §7.1): a backward skip that
runs out of entries **stops on the tag's first record, which stays readable**, and reports only the
beginning; a forward one ends past the last record; a skip of zero stays put without consulting the tag.
The four `…Indexed` methods are **positioning calls**: a move that cannot be made reports `NoRecord` and
leaves the cursor past the end with both flags, the way `Top` and `Bottom` do on an empty table.

**Why the difference is deliberate.** It is the difference the port already has between `Skip` and `Go`,
and each shape suits its caller. A skip is relative, so ending up against a boundary with the boundary
record still readable is useful and is what the C library does. `GoNextIndexed` is a positioning call
used as a loop condition — `for (go = GoFirstIndexed(t); go == Ok; go = GoNextIndexed(t))` — and a
"failed" move that left a readable record on the boundary would either loop forever or need the caller
to compare record numbers to notice. Reporting no record ends the loop and cannot be misread.

**Rejected — one shape for both.** Making the four skip-shaped costs the loop termination above.
Making `Skip` position-shaped would diverge from `d4skip` on a behaviour a caller can see, for symmetry
that no caller asked for.

**Consequence.** The gate walks the whole corpus through *both* surfaces and requires the record
sequences to be identical, which is the part that must never drift. The flag difference at the ends is
tested per surface, and stated in the XML docs of the methods that have it.

---

## ADR-30 — Stepping in a tag's order from a record the tag does not list is refused, not answered · superseded by ADR-34

**Context.** `d4skip` re-derives the current record's key through the tag's expression and seeks with it
before stepping (d4skip.c:1245-1275), so it can carry on from the nearest key even when the record has
no entry of its own — which happens on a filtered tag, on a unique tag, and whenever another process
removed the key. Without `EXPR` this port cannot derive that key; it can only look for the record
itself, by walking the tag.

**Decision.** When the record the cursor is on has no entry in the selected tag, tag-order stepping
**throws** `ErrorCode.NotSupported`, naming the record, the tag and the expression that would have to be
evaluated. It does not report end of file.

**Rejected — answering end of file.** It is a plausible-looking wrong answer: the caller gets a record
set that silently omits everything after the gap, with nothing saying why. "A wrong record set is far
worse than a slow one" cuts the same way for navigation as for the optimizer.

**Rejected — walking the tag for the *nearest* key instead of the exact record.** Landing "near" a
record needs the record's key, which is the thing that is missing; comparing records by number would
give an order the tag does not have.

**Consequence.** A filtered or unique tag is fully walkable — every record it lists is reachable from
`Top` or `GoFirstIndexed` — and only mixing `Go(n)` to a record *outside* the tag with a tag-order step
is refused. `EXPR` removes the restriction by supplying the key, and the refusal branch is the only
thing it replaces.

---

## ADR-31 — `Table.HasProductionIndex` stays removed; `HasIndex` is the only index question a caller can ask · accepted

**Context.** Step 006 deleted `Table.HasProductionIndex`, a public property that reported the header's
production-index bit (`hasMdxMemo & 0x01`, `DbfHeader.cs:114`). It was designed in step 001
(`001-dbf-open-and-header/DESIGN.md:89`) before the index actually opened. The deletion was made
without an ADR and was carried as an open judgement call. The 002–005 audit did not reach it; this
closes it either way.

**Decision.** The removal stands. `Table.HasIndex` (`Table.cs:116`, `opened.Index is not null`) is the
public surface, and it reports the opened file rather than the header's claim about one.

**Why.** The two could never disagree. A header that declares a production index whose file is missing
is an error at open, so by the time a caller holds a `Table` the bit and the open file agree by
construction. Two properties that are provably equal are one property and a question about which to
trust. The one that reports a fact about the object the caller holds is the one to keep.

**Rejected — deprecate rather than delete.** `[Obsolete]` buys a migration path for callers, and there
are none: the property had no test and no caller, and nothing in this library is released or pushed.
A deprecation cycle for a property nobody ever called is ceremony.

**Rejected — keep it as the header's raw claim.** It would be honest only if a caller could act on the
difference, and there is no state in which the difference exists.

**Consequence.** The header bit is now not publicly reachable at all: `DbfHeader` is `internal`
(`DbfHeader.cs:16`) and nothing re-exposes it. That is accepted — the bit's only meaning to a caller is
"is there an index", which `HasIndex` answers more truthfully. If `WRITE` ever needs to set the bit
without opening the index, it does so through the internal header, not a public property.

---

## ADR-32 — The `'7'` datetime-with-milliseconds type is out of scope, and its code goes with it · accepted

**Context.** `FieldResolver.ReadableTypes` (`FieldResolver.cs:33-34`) omits `'7'`, so a table carrying
one cannot be opened, while `FieldValueDecoder` and `FoxDateTime` carry live `'7'` branches — a natural
width entry (`FieldValueDecoder.cs:33`), a refuse-as-number entry (`:62`), a type guard (`:199`), and
`FoxDateTime.ToText`'s `includeMilliseconds` parameter with its two branches (`FoxDateTime.cs:72,94,102`).
The 002–005 audit raised the asymmetry (E1) and proposed admitting the type, on the grounds that "the
decoder is ready" and that a real FoxPro 2.x table would otherwise be refused.

**Decision.** `'7'` is **out of scope**. Remove the dead branches, the `includeMilliseconds` parameter,
the unit test that exercises the millisecond path
(`FoxDateTimeAndCurrencyTests.ToText_KeepsTheMillisecondsForTheVariantThatHasThem`), and the
`field.Type == '7'` sub-expression in `RecordGoldenTests.cs:161`, which can never evaluate true. The
refusal at open stays and is the honest statement of support.

**Why — the scope already said so.** `PORTING-PLAN.md` §2.1 lists the in-scope field types as
`C, N, F, D, L, M, G, I, B, Y, T, H` plus `'0'`. `'7'` is not among them. `FieldResolver` implements
the declared scope correctly; it is the decoder branches that were never in it.

**Why — the audit's two premises are both wrong.** *"A real FoxPro 2.x table would be refused"*: it
cannot happen. `'7'` is a CodeBase extension (`D4CREATE.C:1572-1574`, `DBF-FORMAT.md` §5) admitted only
when `version >= 0x30` compared **signed** (`DBF-FORMAT.md` §2.1), and every FoxPro 2.x version byte is
`0x80` or above, so it compares below `0x30` and the C library denies the type itself. *"The decoder is
ready"*: it is not. `BlankRecord.ZeroBlankTypes` is `['I','Y','T','B','X','Z']` and omits `'7'`, while
`f4blank` zero-fills `r4dateTimeMilli` (`original/source/f4field.c:145`). Admitting `'7'` today would
blank it to eight spaces where the C library writes eight zeros — a wrong byte, not a missing feature.

**Why — nothing can gate it.** No corpus case has a `'7'` column and the generator has no case that
would produce one. Admitting the type means admitting an ungated read path, against the rule that every
capability is gated against the C library's own view.

**Rejected — admit `'7'` and add a corpus case.** That is a defensible future step: teach the generator
a `'7'` column, fix `BlankRecord`, gate the text rendering. It is not this step, and it widens v1 scope
past `PORTING-PLAN.md` §2.1 for a type Visual FoxPro never writes — and VFP compatibility, not CodeBase
feature parity, is what the port is for.

**Rejected — leave the dead branches in place as groundwork.** Dead code behind a refusal reads as
support to anyone auditing the type list; the 002–005 audit read it exactly that way and filed it as a
gap. The branches are three lines and a parameter; they cost more as a false signal than they save.

**Consequence.** `'7'` moves to `PORTING-PLAN.md` §2.3 (LATER maybe) beside the other CodeBase-only
extensions, and `FoxDateTime` renders `'T'` only — rounding at 500 ms, which is the sole behaviour the
corpus witnesses. If `'7'` is ever wanted, this ADR is superseded and the work is: generator case,
`BlankRecord`, `ReadableTypes`, and the text path back.

---

## ADR-33 — Dates before AD 1 are out of scope; year zero is a malformed field, reproduced not supported · accepted

**Context.** The 002-005 audit raised (E3) that `FoxDate.DayOfYear` computes year 0 as a leap year while
the comment directly above it says year 0 is 1 BC and is not one. Reading `D4DATE.C` settled what the C
library does and exposed a scope question the port had never stated: what, if anything, does this library
promise about dates before AD 1?

**What the C library does.** `c4ymdDoY` (D4DATE.C:324) computes the leap flag as
`((year%4 == 0) && (year%100 != 0)) || (year%400 == 0)`, which for year 0 takes the `%400` branch and
yields 1. This is load-bearing rather than incidental: `c4ytoj(0)` returns -366, so year 0 runs 366 days,
and `-366 + 366 + 1721425` lands exactly on `JULIAN4ADJUSTMENT`, documented as 0000/12/31. A common year
zero would move every date from AD 1 onward by one day and require the constant to be 1721424. The
comment above the line (D4DATE.C:323) claims the opposite and was never applied; the same author's
sibling fix that same day, the negative-year correction in `c4ytoj`, was.

**Decision.** Dates before AD 1 are **out of scope** (`PORTING-PLAN.md` §2.2). The port makes no promise
about BC semantics, adds no corpus case, and gates nothing. It continues to reproduce the C library's
arithmetic exactly, including year 0 as leap, because that arithmetic is what every stored date key was
built from. `FoxDate.ToDate` keeps returning null for year below 1, and the code comments now say why.

**Why this costs nothing.** A stored date cannot be BC. `date4long` accepts ASCII digits and spaces only
(D4DATE.C:670-699), so there is no sign character and no year below zero is representable in the eight
bytes. `DayOfYear`'s `year < 0` guard is defensive and unreachable from any stored field, and
`c4ytoj`'s negative-year correction is exercised by exactly one input in practice: year 0, where
`yr = -1`. Scoping BC out therefore removes no capability a real file could ask for.

**Why year zero still has to work.** It is not a date; it is what a **malformed field decodes to**. A
space counts as a zero digit in the conversion, so a blank year, or a partial write such as `"    0229"`,
comes out as year 0 with whatever month and day follow. Refusing it would diverge from the C library on
input a real file can contain, and the resulting Julian number feeds a date tag's index key — so getting
it wrong is a wrong record set, which the project's ground rule ranks worse than anything else here.

**Rejected — "fix" year zero to a common year.** It would break `JULIAN4ADJUSTMENT`, shift every date
from AD 1 onward by a day, and make every date index key disagree with the C library and with Visual
FoxPro. Compatibility means reproducing exact bytes, not equivalent behaviour, and this is the clearest
case of it in the date code.

**Rejected — refuse year zero at decode.** Cleaner-looking and wrong for the same reason: the C library
answers, so this port answers identically.

**Rejected — arguing the calendar.** Whether year 0 "is" 1 BC is a numbering convention, not a fact about
the world. Historical BC/AD reckoning has no year 0 at all; astronomical numbering and ISO 8601 define
0 = 1 BC so that arithmetic can cross the boundary. The C library's constants commit to the astronomical
convention while its comment argues from the historical one, which is how the discrepancy arose. The port
does not adjudicate it -- it reproduces the constants and records the ambiguity.

**Consequence.** `DBF-FORMAT.md` §6.3 gains the leap-year fact, the un-applied-comment note and the
"no stored date can be BC" statement, all cited. `FoxDate`'s class summary states the scope limit, and
the two inline comments that were wrong now say what the code actually does and why. The audit's E3 is
closed as **the code is correct and the comment was wrong**, not as a defect fixed.

---

## ADR-34 — Stepping from a record the tag does not list carries on from the nearest key · accepted

**Supersedes ADR-30**, whose premise stopped being true in step 008.

**Context.** ADR-30 refused this step on the grounds that "without `EXPR` this port cannot derive that
key; it can only look for the record itself, by walking the tag." Step 008 built that derivation:
`RecordKey.Write` produces the key a tag holds for a record, and `Synchronize` already calls it. The
refusal survived only because `Synchronize` asked `SeekExact` for the key *and* the record number, so
a record the tag omits missed. Nothing was waiting on the expression engine — ADR-28 already limits a
selectable tag to a bare field name, so the key was always derivable.

**Decision.** When the tag does not list the record, derive its key, position on the **nearest entry
in byte order**, and step from there — which is what the C library does (`d4skip.c:1248-1274`). A
filtered or unique tag omits records for ordinary reasons, so this is a normal path, not a corrupt
one. The step count owes one fewer, because landing on the nearest entry has already covered the step
in one direction.

**Why the landing is in byte order and not the tag's.** `tfile4go` clears the descending flag before
seeking and restores it afterwards (`I4TAG.C:1285-1290`), so where a failed lookup leaves the cursor
does not depend on the tag's direction. The direction only decides which step was thereby taken:
forwards on an ascending tag, backwards on a descending one.

**One deliberate divergence, and it is a divergence rather than a reading.** The C adjusts both cases
by *subtracting* (`d4skip.c:1262-1272`). On a descending tag that makes a negative count larger, and
read with `tfile4dskip` negating the count for such a tag (`I4TAG.C:65-88`), it steps further away
from the entry just landed on instead of stopping there. This port moves the count toward zero in
both cases: the ascending half then matches the reference exactly, and the descending half matches
the order the tag stores.

**Rejected — transcribing the C literally.** It produces a record set that skips an entry on a
descending filtered tag, and "a wrong record set is far worse than a slow one" outranks fidelity to a
line whose surrounding context could not be reconciled. The disagreement is recorded in the code and
here rather than smoothed over.

**What would settle it:** a descending filtered tag in the corpus with the skips the C library itself
takes recorded beside its keys. The dump already has a `[seeks]` section, so the shape exists; the
generator would need to be taught to walk and record. Until then the divergence is stated, not hidden.

**Consequence.** `Table.NotInTag` is gone and no navigation path refuses any more. `CDX-READ` owes
`EXPR` exactly one thing: typing a key expression that is not a bare field name (ADR-28).

## ADR-35 — A block read is bounds-checked by failing, not by asking the file its length first · accepted

**Context.** `NodeReader.ReadAt` refused a node past the end of the file by comparing against
`source.Length` before reading. That reads well and it cost 87% of a cached index descent.
`IRandomAccessSource.Length` is not a field: `FileRandomAccessSource` answers it with
`RandomAccess.GetLength(handle)`, a metadata syscall, and `CachingRandomAccessSource` forwards it
straight through because the block cache caches *reads*. So a four-level descent made **four metadata
syscalls with the cache fully warm** — on the one path the cache exists to make syscall-free — at
~850 ns each on NTFS. Measured three ways in
[`results-length-syscall.txt`](dev/009-performance-audit/results-length-syscall.txt).

The audit could not have found it. It counted syscalls with `GetProcessIoCounters`, which counts
reads; a `GetLength` is not a read, so its "5 reads per character seek" was complete and still missed
four calls per descent. The cost surfaced instead as the unexplained "a cache hit costs ~730 ns" in
`results-before-closing.txt` §1, where the cache was wrongly the prime suspect.

**Decision.** Drop the check. Read, and let a read that cannot be satisfied be the refusal —
`SourceReader` already raises `ShortReadException` for exactly that, and `ReadAt`'s `catch` asks
`source.Length` *there*, where a syscall costs nothing because the call is already throwing. The
message keeps the node, the offset and the file's length, and gains what actually arrived.

**This is the reference's own design.** `tfile4blockRead` computes the position and reads
(`i4tag.c:185`) with no length check anywhere, because a read that comes up short already reports
itself (`file4readError`, `f4file.c:2141`). The eager check was a port addition, not a port of
anything.

**Rejected — caching the length in `CachingRandomAccessSource`.** The obvious fix, and worse in two
ways. It would help only `BlockCacheMode.Always`, leaving the shipped default (`WhenExclusive`, which
today caches nothing) paying four metadata syscalls on top of its four reads; the measured 1.60×
improvement to the **uncached** seek would not have happened. And it would raise a staleness question
— the file is opened `FileShare.ReadWrite`, so a remembered length can be wrong, and a stale one
refuses a node another process just appended, turning data into an error. Not asking is never wrong.

**Rejected — keeping the check and reading the length once per `NodeReader`.** Same staleness
question, and it would apply with the cache off, where nothing has opted into anything.

**What it was worth**, same session, BenchmarkDotNet, Ryzen 9 9950X: cached seek `C(20)`
3 885 → **732 ns**, uncached 9 024 → **5 637 ns**, the index descent 3 927 → **445 ns**. The block
cache's hit path is **14 ns per window**, not the 730 it was accused of, and the audit's predicted
**11.6×** for the cache is met for the first time — it had stood at 2.13× since sub-step 5.

**Consequence for the safety argument, stated plainly because it is the reason to hesitate.** The
refusal is now one step later: a corrupt node number is caught when its bytes fail to arrive rather
than before the attempt. Nothing is padded — a short read has never been allowed to become zeros
(`ShortReadException`) — and no test changed to accommodate this, which is the evidence that the
guarantee is the same. Removing the translating `catch` reddens **four** tests, up from one before,
because the short-read path is now the only path and more cases run through it.

**Applied at the other two sites the same day**, each measured separately:

- **`NodeReader.BlockCount`**, consulted per leaf-chain crossing. Here the bound *cannot* go — it is
  007-audit-glm's cycle guard, and a run of empty blocks is legitimate and can be long, so a constant
  will not do. What moved is **when** it is asked: deferred until a run passes 64 blocks, then read
  once. Cached walk 156 → 111 ns.
- **`MemoReader`**, twice per read. The header check goes outright. **The payload check stays**, and
  that exception is the useful part of this ADR: its length comes out of the file and it *sizes an
  allocation*, so leaving it to the read would let a corrupt header claiming half a gigabyte allocate
  half a gigabyte before failing. The file is asked only above 64 KB, where the syscall is worth
  paying. Memo read 3 329 → 343 ns — **the memo path was 90% metadata syscall**, and nothing had ever
  measured it.

**The rule this generalises to**, since it is the part worth remembering: *let the read be the
refusal — unless the value being checked sizes an allocation.* A fixed-size read can fail safely; one
whose length the file supplies cannot.

## ADR-36 — The block cache decorates `IRandomAccessSource`, and one pool serves the whole engine · accepted

**Context.** Step 009's audit priced a block cache at **11.6×** on a seek and **23.4×** on a walk, and
the obvious place to put one is `NodeReader` — the index is where the tree descent reads, and an index
cache needs to know nothing about records.

**It is the wrong place, and the audit's own counting says so.** A tag walk issues **1.044 reads per
record, of which 1.000 is the record itself** and 0.044 is a leaf. An index-only cache would leave the
walk essentially untouched, and the walk is the 23.4× — the biggest number in the audit, and the one
`QUERY` depends on, because a bitmap build seeks one end of a range and then *walks*.

**Decision.** The cache is a **decorator on `IRandomAccessSource`**, composed in through
`IRandomAccessSourceFactory`. `RecordReader`, `NodeReader` and `MemoReader` already read through that
one interface, so all three are served and **nothing in `Cdx/` or `Dbf/` changed shape to get it**.

**This is where the reference caches.** `file4readInternal` (`f4file.c:2017-2093`) branches on
`f4->doBuffer` *below* both the index and the DBF code, so `opt4fileRead` serves tag blocks and record
bytes out of the same pool. The port's layering is the same layering.

**And the pool is engine-wide, not per file** — one budget across a table's data, index and memo, as
`CODE4` does. A per-file pool would give a table with three files three budgets, and would make the
budget a function of how many companion files a table happens to have rather than of how much memory
the caller meant to spend.

**Rejected — a cache inside `NodeReader`.** Simpler, narrower, needs no policy, and it buys the
smaller half of the win. It is the alternative a reader will re-propose, which is why the read counts
are recorded here rather than only in the analysis.

**Rejected — the window map living in the per-file source.** The first cut did this and it was a
silent-corruption bug: a slot retired for one file was a slot another file still believed was its own,
so a hit served the wrong file's bytes. The map lives in the shared cache, where eviction removes its
key in the same breath — which is also where the reference keeps it.
`TwoFilesSharingAPoolAreNeverServedEachOthersBytes` runs it on a pool of one slot.

**Consequence.** DBF records are not block-aligned (`32 + headerLen + n × recordLength`), so a record
read routinely spans two windows and the decorator loops over the windows a request touches, exactly
as `opt4fileRead` does. A request larger than the whole pool falls through to the wrapped source
rather than evicting everything.

**What it delivered**, measured on `PERF10K`: `Go(n)`-then-`Skip(1)` 1 969 → **86 ns (23.0×)** against
the audit's predicted 23.4×.

**What it does not do**, and this is now the largest remaining item in the read path:
`IRandomAccessSource.Read` copies into a caller-owned span by contract — as does `opt4fileRead` — so
the `byte[512]` `SourceReader.ReadExactly` allocates per block read (`IO/SourceReader.cs:33`) survives
the cache. It was ~1.5% of a 3 927 ns cached descent and is ~10–20% of the 445 ns one ADR-35 left.
Handing out a pinned slice of the cache's own window instead removes that allocation *and* the 14 ns
per-window copy, and it is deliberately **not** built here: it needs a lifetime rule, because a
`LeafBlock` holds its block for life and a `TagCursor` holds blocks across calls. `DESIGN.md`'s Open
questions work that design out — rent-and-return with the window as the residency unit — and it is
recorded there as a plan rather than here as a decision, on purpose. **One correction belongs with it:
pins are counted.** Earlier in the step I wrote that rent/return needs no refcount because "the owner
is exactly one"; two cursors on one tag can sit on the same block, so it is a count — small, bounded
by parked readers, but a count.

## ADR-37 — The cache is optional, on the reference's three-valued policy, and defaults to caching nothing · accepted

**Context.** A cached block is stale the moment another process writes the file, and DBF files are
classically shared — `FileRandomAccessSource` opens `FileShare.ReadWrite` because these files are
normally open elsewhere. A stale block is a **wrong record set**, which this project's ground rule
puts above any slowness. So the cache needs a policy, and the reference already has one.

**Decision.** Port `OPT4OFF` / `OPT4EXCLUSIVE` / `OPT4ALL` as `BlockCacheMode.Off` /
`WhenExclusive` / `Always` on `CodeBaseEngine`, **defaulting to `WhenExclusive`** — which caches a
file only when it was opened excluding other writers:

```c
if ( optFlag == -1 )              /* OPT4EXCLUSIVE -- the shipped default */
   optFlag = ( file->lowAccessMode != OPEN4DENY_NONE ) ? 1 : 0 ;   /* f4opt.c:492-501 */
```

**`OPT4EXCLUSIVE` is a safety rule, not a convenience default.** Caching only what we have excluded
other writers from makes staleness *impossible* rather than merely unlikely. That is why the reference
ships that value, and **risk R6 names this exact hazard** — "read caching on unlocked files can mix
old/new bytes; default to no unsafe read-opt on shared files". This is R6's mitigation, ported rather
than invented.

**What it means today, stated plainly because it looks like a bug.** No file this port opens is
exclusive — an access mode is `LOCKING`'s to introduce — so **the shipped default caches nothing**, and
every benchmark and gate in step 009 had to ask for `Always` explicitly. That is not the default
failing; it is the default being the same guarantee the library gave before the cache existed. When
`LOCKING` adds deny modes, **the default starts caching by itself**, for the files where it is provably
safe, with no API change.

**The decision is per file at open time**, as in the C (`file4optimizeLow` runs from the open path), so
changing the mode affects files opened afterwards and not files already open. The property documents
that rather than leaving it to be discovered.

**The seam that answers "was it opened exclusive" is its own interface.** `IExclusiveAccess`, not a
third member on `IRandomAccessSource`: that interface is two members wide so a test can stand a byte
array in for a file in three lines, and a third member would be paid for by every fake in the suite
while mattering to exactly one caller. A source that does not implement it is treated as shared, which
is the safe answer — and a fake that *claims* to be exclusive is what makes the policy testable years
before `LOCKING` exists.

**Rejected — a boolean, on or off.** It loses the only interesting value. A caller who switches a
boolean on gets staleness on shared files with no way to say "cache where it is provably safe", and the
day `LOCKING` lands nothing starts working by itself.

**Rejected — defaulting to `Always` on the grounds that the library is read-only.** Read-only is this
port's state, not the file's: another process writing a DBF this library is reading is the ordinary
case, not the exotic one.

**Rejected — detecting other writers.** The reference does not, and it is not detectable. Its answer
is that **currency has always been the caller's responsibility, expressed through locks**, and the
cache inherits that contract — `d4refresh` (`D4FRESH.C:130-148`) recognises exactly three situations in
which a cached block is known good: we hold a write lock, we hold a read lock, or the file was not
opened shared.

**Consequence.** `Always` on a shared file can serve stale blocks, as `OPT4ALL` can, and this port has
no locks at all yet — so a caller choosing `Always` has no lock to make it safe and must be told so in
the property's own documentation. What makes it defensible meanwhile is the invalidation surface
(ADR-38). The C's per-read `opt->forceCurrent`, which makes a *hit* re-read from disk
(`o4opt.c:1575-1585`), waits for `LOCKING` along with the lock-driven trust branch — at which point the
rule generalises rather than changes: trust the cache while a lock is held or the file is non-shared,
refresh otherwise.

## ADR-38 — The invalidation surface ships with the cache, and a block lives in two places · accepted

**Context.** Without a way to discard what it holds, `Always` is a one-way door: a long-running reader
that chooses speed can never get currency back short of closing the table. That is a worse API than a
slow one. The C has the operations already, they need no locking, and they are cheap.

**Decision.** Ship them with the cache, not after it — `code4optSuspend` as
`CodeBaseEngine.DropCachedBlocks()`, `d4freeBlocks` (`d4index.c:29`) as `Table.DropCachedBlocks()`, and
`d4refresh` (`D4FRESH.C:130-175`) as `Table.Refresh()`. Underneath, `Invalidate` exists at four levels
— `BlockCache.Invalidate(owner)` and `InvalidateAll()`, `CachingRandomAccessSource.Invalidate()`, and
the two public methods — so `LOCKING-TRANSACTIONS.md` §3.7's **flush before unlock, invalidate after
lock** has something to call and **the cache does not get redesigned to accept it**. Building the seam
now costs nothing; discovering it later costs a rewrite of the thing whose failure mode is a wrong
record set.

**`Flush` is deliberately unbuilt.** Nothing is dirty in a read-only library, so a `Flush` today would
be a method whose body is a comment. It is the write path's first job, and `PORTING-PLAN.md` §5's
cross-capability obligation table is where that is recorded.

**And dropping blocks has two halves, which contradicts a document.** `ANALYSIS.md` §9 says this port
needs only one invalidation point because it "re-descends from the root every time". That was true when
a cursor held nothing between calls and **stopped being true when `TagCursor` began keeping its
block**. Blocks live in two places: the engine's pool, and the block a **parked tag cursor** is sitting
on — its own copy, because `NodeReader` allocates per read and the cache copies into it. Dropping only
the pool would leave an indexed walk on stale bytes while the record path read fresh ones, which is
worse than dropping neither. `Table.DropCachedBlocks()` therefore invalidates the pool *and* calls
`ForgetBlocks()` on every parked cursor. **The C has the same two levels** — `tfile4upToRoot` keeps a
per-tag path of `B4BLOCK`s above the cache, and `d4freeBlocks` exists to clear both. The analysis note
is wrong, the code is right, and this entry is where that is recorded.

**One deviation from the design, in `Refresh`.** `DESIGN.md` item 4 said it would reset the memo cache
for every memo field (`f4memoReset`). There is no such cache: `MemoReader` keeps no state between
calls, so there is nothing to reset. `Refresh` drops blocks, forgets the cursors' blocks, and re-reads
the current record in place. When a write path gives memo values somewhere to be held, that is where
resetting them belongs.

**Rejected — `Refresh()` skipping the work when nothing can have changed**, which is what the C does by
testing its locks. This library holds no locks, so it always does the work: slower and honest. That
branch arrives with `LOCKING` rather than being guessed at now.

**Consequence.** `Refresh()` is meaningful even with the cache off, because the record re-read is real
— but it is **not a promise of currency** and cannot be one until locking exists. It says "forget what
you saw"; another process may write between the call and the next read. The XML docs say exactly that.

## ADR-39 — Eviction is a pure class in the reference's priority order · accepted

**Context.** Eviction is the part of a cache that can be *wrong* rather than merely slow, and the
reference's policy is not one LRU: `OPT4` keeps five separate lists (`d4data.h:661-671`) and scans them
in a fixed order.

**Decision.** `BlockResidency` is a **pure class** behind `IBlockResidency` — the slots, their
priorities and five intrusive LRU lists, O(1) per operation, with no I/O and no clock — and the scan
order is taken verbatim from the reference: `other`, `dataLow`, `indexLow`, `dataHigh`, `indexHigh`,
which is `prio[0]`…`prio[4]` at **`D4OPT.C:324-328`**. (Found only by searching case-insensitively,
which is the mixed-case-filename trap `CLAUDE.md` warns about.)

**The order *is* the property**: a table scan cannot evict the index tree. A single LRU sized to a
working set fails exactly when `QUERY` needs it most — a full scan running beside thousands of tag
seeks. Pure means it can be driven exhaustively at memory speed, which is what a **20 000-operation
randomised run** at a fixed seed does, checking the invariants after every operation;
`ServingBlocksAllocatesNothing` requires 1000 claim/touch/release cycles to allocate exactly zero
bytes. Reversing the priority scan reddens exactly 3 tests; ignoring pins reddens 7, including the
randomised run, which found it unaided.

**Rejected — a single LRU.** See above; it is the failure mode the split exists to prevent.

**Rejected — a factory for `IBlockResidency`.** With one implementation that is the speculative half.
The constructor already takes the interface, which is all the seam a second implementation needs.

**Deferred, not written off — the reference's heuristics**: availability marking with its priority
counting, list normalisation by average length, hit-count and access-time scoring, dbfLo→dbfHi
promotion. They change which block is given up, never what a read returns. Since speed is the only
reason step 009 exists, "probably not worth it" is not a finding — the second implementation is planned
and the two get measured against each other, which is what `IBlockResidency` is for.

**What the measurements can and cannot say about it.** **Nothing in step 009 ever evicted anything**:
`PERF10K` is ~1 788 windows against a 2 048-block default pool, so every figure in the step was taken
with the whole working set resident. Shrinking the pool (`results-before-closing.txt` §3) showed that
**under pressure a walk is worse than no cache at all** — 1 151 ns at 512 blocks and 1 334 at 128,
against 1 074 uncached — while seeks keep gaining at 1.55× and 1.49× instead of 2.06×. That is not a
verdict on this policy: no recency policy survives a pure scan and the reference's heuristics would not
either. The priority split protects the index *from* a scan; nothing protects a scan from itself. It
points at a **missing mechanism** — scan resistance, and read-ahead for sequential runs
(`opt4fileReadSpBuffer`, which `ANALYSIS.md` §1 noted and this port did not take). Judging simple
against faithful still needs the second implementation *and* a workload larger than a realistic pool; a
small pool over a small file is not that.

## ADR-40 — The speed-up itself is gated, at 2×, and on read counts wherever a clock cannot carry it · accepted (amended by ADR-57)

**Context.** Every other gate in step 009 passes on a cache that is perfectly correct and **never
hits** — and so does a machine on which syscalls have become cheap enough that the whole optimization
is pointless. Those are the two states worth being told about, and no correctness test can see either.

**Decision.** `BlockCacheSpeedupTests` asserts the *improvement*, cache `Off` against `Always` on
`PERF10K`, at a **2× floor** — a tripwire well below the measured win, not a target. It is the first
performance gate in the project and the precedent `QUERY` will reuse when it has to prove a bitmap
beats a scan.

**Amended by what happened: the deterministic measures carry the weight, and the seek is gated on read
counts rather than on a clock.** The plan said reads, allocation *and* wall clock. Two things moved it:

- At sub-step 5 a cached seek was 2.13× an uncached one, so a 2× floor would have sat **inside noise of
  its own threshold**. The floor was not lowered — *what is measured* changed instead. A seek is gated
  on its **read count**, which is exact and unbounded because a cached seek storm reaches the file zero
  times, while the clock is applied to the walk and to `Go`+`Skip`, where the cache's win is large
  (7.4× and 23.0×).
- Then `FilesystemBenchmarks` measured the same reads on four filesystems, and **on ext4 the seek ratio
  was 1.80× — already under the floor** (`results-before-closing.txt` §4), because a hit costs the same
  59–74 ns everywhere while the read it avoids ranges from 400 ns on NVMe to 171 µs through the WSL 9p
  bridge. So retargeting the seek was not a convenience; it was necessary, and for a better reason than
  the one given at the time. (That 1.80× was measured *before* ADR-35 removed the metadata syscall and
  has not been re-taken on ext4; the point stands either way — the ratio is a property of the
  filesystem, not of the cache.)

**Rejected — lowering the floor when a timed assertion is close.** If a timed assertion flakes it gets
a trait and is opted out of; the threshold does not move, and the deterministic assertions keep the
regression cover. A gate that is tuned to pass is not a gate.

**Rejected — no performance gate at all**, on the reasoning that benchmarks belong in a benchmark
project. `net/benchmarks/` exists and is where the numbers are taken; what it cannot do is fail a build
when the optimization silently stops paying, which is the whole point.

**Consequence.** The timed assertions use best-of-N minima in both orderings and never an absolute
figure — which is also why the benchmark must be run natively on Windows and not through `/mnt/d`,
where the same seek costs 1.58 ms instead of 9.2 µs. The ratio is the only portable claim.

**Postscript worth recording, since it vindicates the design of the gate rather than the number.** The
seek's 2.13× was not the cache underperforming: ADR-35 found four metadata syscalls per descent, and a
cached seek went 3 885 → **732 ns**, taking the ratio to 7.7×. The gate that could not measure it with
a clock still held the line with a read count.

## ADR-41 — Concurrent use of a table is the caller's to serialise; the library locks only what has no protocol · accepted

**Context.** Before step 009 the library contained **no synchronisation of any kind** and had never
stated a threading contract — no locks, no `[ThreadStatic]`, not a sentence in any document. That costs
nothing while every buffer is per-call, and it stopped being free the moment the cache made a pool
shared across an engine (ADR-36).

**Decision — the contract is "not concurrently", not "one thread".** No two operations may run against
one `Table` at the same time; before an `await` on thread A and after it on thread B is fine, because
the task machinery supplies the barrier. Thread *affinity* is the one thing a modern API cannot ask
for — a continuation resumes on whatever pool thread is free — and this is exactly ADO.NET's contract
for `DbConnection` and `DbCommand`, and `Stream`'s. Nothing may therefore be thread-affine: renting a
buffer on one thread and returning it on another is normal under `async`, so no thread-local pools.

**And the split follows from what has a protocol and what does not:**

| state | synchronised by |
|---|---|
| a table's cursor, position and buffers | **the caller**, around its own unit of work — a contract, not code |
| residency and pools shared across an engine | **us**, internally, because each operation stands alone |

**Rejected — an internal lock per `Table` call.** Not merely insufficient: **harmful**. The cursor *is*
the protocol — `Seek(x)`, `SeekNext()`, `GetString(f)` mean something only because the position survives
between them — so a lock making each call atomic leaves the sequence wrong, with another thread's
`Seek` landing between the first two and every individual call behaving correctly. It would trade a
torn buffer, which is visible, for a wrong record set, which is this project's worst outcome by its own
ground rule.

**The library's first lock is inside `BlockCache`, and it closed a race that existed.** Engine-shared
residency has no cross-call semantics — "give me block X", "take block Y back" are self-contained — so a
lock there is both correct and sufficient. And it is needed: the contract above does not cover **two
tables of one engine queried in parallel**, which is an ordinary thing to do. Removing the lock makes
both `SharedCacheConcurrencyTests` fail in 462 ms, every time — the race was real, reachable and cheap
to provoke. It costs **~9 ns per cached window service**, an uncontended acquisition: 17% of a `Go`+`Skip`
pair, ~1% of a seek, invisible in a walk. Splitting it would not reduce that, because what was measured
is the acquisition and not serialisation, so it is recorded rather than optimised.

**And since the caller's half cannot be made safe, misuse is made loud.** `Table.Enter()` takes an
`Interlocked` claim on each of the 22 public entry points, so a second operation arriving while the
first is in flight **throws** instead of returning someone else's record. It is re-entrant for the
holding thread, because operations here legitimately call one another — `Refresh` calls
`DropCachedBlocks` — and it can miss a racer arriving in the same instant.

**It is a smoke alarm, not a fire door, and that has to be said in the docs or it will be read as
protection.** It earns its place only because of the ground rule: a missing caller lock otherwise
produces a wrong record set silently, with every individual call behaving correctly. The test that
makes "mid-flight" a place rather than a hope is a source that **blocks inside a read**, armed only
after the table is open, so the intruding thread arrives at a known point.

**Consequence.** The contract is stated in the public XML docs, and the source itself was never the
problem — `RandomAccess.Read` is positional and safe on one handle concurrently. What is unsafe is this
library's own mutable state: buffers, cursor position, pool.

---

## ADR-42 — The expression engine takes an explicit date policy, defaulting to invariant · accepted

**Context.** Step 010's corpus run found that what the reference calls a *language* is exactly two
settings, and that it takes both implicitly. The `dateFormat` picture comes from a compile-time
switch in `code4initLow` — `MM/DD/YY` by default and for `S4FRENCH`, `DD.MM.YY` for `S4GERMAN`,
`YYYY-MM-DD` for `S4SWEDISH`/`S4FINNISH`, `DD-MM-YYYY` for `S4NORWEGIAN` (`C4CODE.C:1126`). And when
the picture carries no century digits, `c4decode` reads the century **off the system clock**
(`GetLocalTime`, `D4DATE.C:580-601`). **No locale API appears anywhere in the source** — no
`GetLocaleInfo`, `setlocale` or `GetDateFormat` — so this is not localisation, it is two constants
and a clock read.

Witnessed in `CDXEXPR.expr.dump.txt`: with the default picture, `CTOD("01/15/00")` through
`CTOD("01/15/99")` **all** resolve to 20xx in a 2026 run, so no twentieth-century date is reachable
through `CTOD` at all; and `CTOD("01/15/2000")` is **2020**, because the 8-character picture consumes
only `01/15/20`. `STOD` takes `CCYYMMDD` and has no such dependence.

**Decision.** The engine takes an explicit `ExpressionOptions` — a picture and a century policy —
defaulting to a `CCYYMMDD` picture with **no** century inference, so the clock-dependent path is
unreachable unless a caller asks for it. Presets mirror the reference's five language builds. A
two-digit year with no configured century is **refused**, never guessed.

**Why.** It makes the non-deterministic path impossible by default rather than merely discouraged,
and it is the shape of ADR-17: no ambient, host-dependent state read implicitly. Someone who wants
CodeBase's behaviour opts in, and thereby accepts that `CTOD("01/15/99")` means 2099 today and 1999
in 2101.

**Consequence, and it is not fixable by a default.** `DTOC`'s key length *is* the picture length, so
the picture is byte-affecting for stored keys — but a tag header records only the **length**.
`MM/DD/YY` and `DD.MM.YY` are both 8 characters and give different bytes for the same date, so the
picture **cannot be recovered from the file**, and the computed-versus-stored key-length check that
`EXPRESSIONS.md` §9.1 relies on cannot detect a wrong choice. A German-built `DTOC` tag read under
any 8-character picture yields wrong keys of the right length, silently. Therefore a **tag** whose
expression is picture-dependent is **refused unless the picture is explicitly configured** — the
shape of ADR-28's refusal — while a **filter** simply uses the configured picture.

**Alternatives rejected.** *Replicate the reference's default silently* — it is ambiguous, clock-
dependent, and would put a date bug in the library that only fires in 2101. *Use .NET
`CultureInfo`* — the same objection as the collation tables (`CLAUDE.md`): a culture cannot reproduce
stored bytes, and the picture is not a culture.

---

## ADR-43 — Visual FoxPro's functions are supported, though CodeBase has none of them · accepted

**Context.** The reference has 35 named functions and **no arithmetic at all** — no `ABS`, `INT`,
`ROUND`, `MOD`, `MIN`, `MAX`, `SQRT`, `SIGN`, and no `LOWER`, `LEN`, `AT`, `ASC` or `REPLICATE`
(`EXPRESSIONS.md` §5.1, read off `v4functions` itself and gated by `CDXEXPR`'s `[vfp-only]` section,
where all thirteen are refused with `e4unrecFunction`). Its whole numeric surface is `+ - * / ** ^`.
It is a key-building vocabulary, not a general expression language.

But **VFP has them, and a CDX written by VFP stores its tag expression as text in the tag header.**
A VFP-built index can legitimately carry `LOWER(NAME)` or `ROUND(QTY,0)`.

**Decision.** Support them. Three tiers: free in a **filter**, where nothing is written; supported
when **reading** an existing tag; refused when **writing** a new one, which is `WRITE`'s call.

**Why it is not the superset the front-end rule forbids.** `DESIGN.md` §2b's "never accept a
superset" exists because a tag we *write* must be readable by the engines that will open it. That is
an argument about writing, and about VFP as the authority; a function VFP has is readable by VFP.
Refusing these is a hole in the stated compatibility target — "files VFP writes must be read
correctly here" — not a safeguard. Accepting `-FIELD`, which neither engine parses, is still
forbidden.

**Why it is cheap.** **Key length and key bytes follow the result *type*, never the function**: §9.1
switches on type and `expr4keyConvert` takes a key type. `ABS(X)` is `r4numDoub` → 8 bytes →
`t4dblToFox`, a route `CDXEXPR`'s `T_VAL` tag already gates. Only the *value* is new, and values are
C#-authored on axis A regardless.

**Where the risk actually is.** String-returning functions, whose parse-time result *length* is
per-function — `LOWER(C(20))` → 20, `REPLICATE("A",3)` → n × operand. The gate is the existing
computed-versus-stored key length check, which for a VFP-written tag reads "we parsed this the way
VFP did". Its blind spot, proved by the corpus: `T_NUM`, `T_DATE`, `T_VAL`, `T_CUR`, `T_TS` and
`T_DTIME` are `r4num`, `r4date`, `r4numDoub`, `r4currency` and `r4dateTime` and **all six have
`keyLen=8`**, while their transforms differ — so a wrong result *type* among those is invisible to a
length check. Start with functions whose result type is unambiguous; the arithmetic set is.

**Two rules.** On any name **both** engines define, CodeBase's behaviour is authoritative, because it
is the gated one. And every VFP-only row is marked as such in the function table, so row coverage
reports *oracle-gated*, *unreachable-by-construction* and *VFP-only* as three counts rather than
failing on rows no dump can reach.

**Open, and created by this decision.** For every name the two engines share, "match CodeBase" and
"match VFP" stop being obviously the same instruction. We witnessed CodeBase's `STR` rounding half
away from zero on the decimal digits; whether VFP's does the same is unknown, the corpus cannot
answer it, and ADR-04 defers the live VFP that could.

## ADR-44 — Visual FoxPro 9 is the second offline oracle, in its own frozen corner · accepted

**Context.** ADR-04 declined a VFP VM because "VFP is not installed, would not start, and an XP VM is
a large cost for a small number of open questions", and said to revisit **when a specific question
needs it, batched**. Both halves of that premise have changed. A VFP 9 VM is available and `.prg`
scripts can be run in it on request; and the questions are no longer few. ADR-43 supports functions
CodeBase refuses and leaves *their key lengths and values* with no oracle at all; `EXPRESSIONS.md`
§14 risk 1 says `c4dtoa45`'s behaviour must be recovered "empirically from VFP"; ADR-11 has been
parked on exactly this since the beginning; and `PORTING-PLAN.md` §2.3 parks `V`/`Q`/`W` on it.

**Decision.** Treat VFP 9 as a **second offline oracle under ADR-01's discipline**: it generates
files and text offline, the output is committed, and **nothing in the build ever runs it**. Its
scripts live in `test-files-generator/vfp/`, checked in beside the C generator; its output is
published by `copy-vfp-corpus.bat` into **`net/corpus/vfp/`**, a subdirectory, which
`Corpus.TableNames` does not see because it is not recursive — the same arrangement as `benchmark/`
and for the same reason: these tables have no C-written `<NAME>.dump.txt`, so a data-driven golden
test that swept them up would fail on their absence. Gates name them explicitly.

**What VFP is allowed to be an oracle for**, and the line: VFP can witness exactly two things — **a
value it computes** and **the bytes it writes**. It witnesses nothing about CodeBase's internals, so
the parse-rejection surface, the error codes and the compiled node arrays stay the C generator's,
and CodeBase extensions VFP cannot write (`0x31`, `keyLen > 240`, block sizes other than 512, the
`'7'` datetime, `c4compress` memo) are unreachable from here. ADR-23 stays open regardless of this VM.

**The order the runs are authorised in**, most valuable first, because each is a script and a case:

1. **A CDX with tags over the VFP-only functions** — ADR-43's one real risk, and the arithmetic set's
   only oracle. Written: `vfpfunc.prg`.
2. **Code-page marks beyond CodeBase's five constants** — `DBF-FORMAT.md` §8.1's 26-mark table is
   sourced to VFP's documentation (ADR-19) and witnessed at two marks.
3. **A VFP 9 `0x32` table with a memo** — §6.3's gap where `LegacyVariant.cs:10-15` reproduces a C
   library defect against no file.
4. `V`/`Q`/`W` fields, native auto-increment (ADR-11), a DBC backlink, an insert-and-split tree with
   a non-empty free list, and tag `typeCode` `0x60` vs `0xE0` (ADR-11).

**Two rules that keep a VFP artifact honest.**

*Provenance is recorded or the file is worthless.* Every script pins and dumps the `SET` state its
output depends on — `COLLATE`, `CENTURY`, `DATE`, `EXACT`, `NULL`, `DECIMALS` and the current code
page — plus `VERSION(1)`. `SET EXACT` is the subject of `010-expr/DESIGN.md` Decision 8 and the date
settings are ADR-42's; a dump that does not say which way they were set answers nothing.

*A shared name does not make VFP authoritative.* ADR-43 already settles that CodeBase's behaviour
governs what this port **writes**, because that is the gated one. What VFP adds is the ability to
**see the divergence**, and a divergence that affects **reading a VFP-written file** — a key length
our parser computes that the file does not have — is a defect in the port whichever engine we
prefer. That is why `vfpfunc.prg` carries `TRIM` and `STR` as probes and `UPPER` as a control.

**Rejected — putting VFP output in `net/corpus/` proper.** Those files are byte-identical on
regeneration, produced by one tool, and swept up automatically by name. VFP's are produced by a
different engine on a different machine, and their `.cdx` version counter can move between runs;
mixing them would either weaken the regeneration property or force every data-driven test to learn
about exceptions. A subdirectory costs one line in each gate that wants them.

**Rejected — having the C library dump a VFP-built CDX.** Opening a tag parses its expression
(`i4ntag.c:1390-1395`), so a tag over `LOWER(…)` fails to open and the existing dumper never sees it
— the very files this ADR exists to produce are the ones it cannot read. The artifact is therefore
the **file itself**, read by the port's own gated reader, with the text dump as provenance rather
than as the expectation.

**Consequence for ADR-04 and ADR-11.** ADR-04 is superseded. ADR-11 stays open, because a VM being
available is not the same as its questions being answered — but it is no longer blocked, and its two
questions are items 4 above.

## ADR-45 — Prefix `=` and division by zero replicate CodeBase; the oracle also corrects what the source says VFP does · accepted

**Context.** `010-expr/DESIGN.md` listed two behaviours the source documents as CodeBase-not-VFP and
called them decisions waiting on evidence, because both are record-set-affecting and silence decides
them either way:

- **Prefix `=` compares only the common prefix.** `e4parse.c:791-797` sets the comparison length
  `i1` to the **shorter** of the two operands, and `e4equal` is `!u4memcmp(left, right, i1)`
  (`e4functi.c:1007-1027`). So CodeBase makes `"AAAA" = "AAA"` and `"AAA" = "AAAA"` **both** true.
- **Division by zero yields `0.0`, not an error** (row 102, `e4functi.c:753-756`).

**Decision.** **Replicate CodeBase for both.** A `FOR` filter's semantics decide which records a tag
contains, and a stored index must agree with the engine that built it — a port that evaluated `=`
VFP's way would compute a different record set for a CDX this library itself wrote. Division by zero
follows the same reasoning and raises nothing.

**Consequence for `QUERY`.** `NAME = "SM"` is a **prefix range**, not an equality. The optimizer
decomposes it as a range constraint on the tag; decomposing it as equality would silently drop
`SMITH` and `SMITHSON`, which is the wrong-record-set failure the whole gate exists to prevent. This
is the rule `QUERY` leans on, and the reason it is an ADR and not a code comment.

**What the oracle corrected.** Sequiter's own note (`e4parse.c:59-62`) says that of the two, "only
the 2nd returns 'TRUE' in FoxPro" — the 2nd being `"AAA" = "AAAA"`. `EXPRESSIONS.md` §8 and
`DESIGN.md` Decision 8 both repeated it on that authority. **The first `vfpfunc.prg` run says the
opposite.** VFP 9, `SET EXACT OFF`, MACHINE collation:

```
"AAA"  = "AAAA"  ->  FALSE          "AAAA" = "AAA"   ->  TRUE
```

and with `SET EXACT ON` both are false. VFP compares until the end of the **right** operand, so the
match is the shorter-on-the-right case — which is also what VFP's own documentation says, and the
reverse of the comment. Whether the comment was always wrong or describes FoxPro 2.x, it cannot
describe the compatibility target, and the three documents are corrected to the witnessed direction.

The *decision* is unchanged — the divergence is the same size and the same shape, and CodeBase still
governs. What changes is which case diverges: CodeBase and VFP agree on `"AAAA" = "AAA"`, and differ
on `"AAA" = "AAAA"`, where CodeBase's prefix rule matches and VFP's right-operand rule does not.
This is the first thing the second oracle has overturned rather than confirmed, and it is exactly
ADR-44's stated reason for having one.

**Where this leaves ADR-43's shared names.** The same run carried `STR` and `TRIM` as probes with
`UPPER` as the control. `STR` **agrees**: VFP returns `3`, `-3`, `0.13` and `0.14` for the four
rounding probes, matching the C library's half-away-from-zero on the decimal digits, so ADR-43's
sharpest open question closes with no divergence to carry. `TRIM` differs in *padding* rather than
in value, which is a key-length question and belongs with the `.cdx` tag header, not here.

**Rejected — following VFP because a VFP-written file might contain `=`.** It could, and this port
will read it. But `=` inside a stored `FOR` filter is evaluated by whoever opens the table, and the
port cannot be two engines at once; the choice is which one it is consistently. ADR-43 already
settles that CodeBase governs behaviour and VFP governs bytes, and nothing here is a byte.

---

## ADR-46 — The optimizer's spec is written, and it leaves two decisions the port must make · closed by ADR-52 and ADR-53

**Date.** 2026-09-03.

**Context.** [`specs/QUERY-OPTIMIZER.md`](specs/QUERY-OPTIMIZER.md) retires risk R13: the optimizer
is now specified to the same `FILE.C:line` standard as the other seven, from `m4map.c`, `C4CONST.C`,
`r4log.c`, `R4RELATE.H`, `F4FLAG.H` and `e4expr.h`. Writing it surfaced two things that are not
spec facts but choices, and one that is neither.

**The first choice — which tags the port's optimizer may use.** `e4isTag` (r4log.c:64-255) skips a
tag unless it is unfiltered, not unique-or-candidate under the default `errDefaultUnique`, collated
`none` or `machine`, and of key type `r4double`, `r4charBin` or `r4memoBin`. So **CodeBase's
optimizer cannot use an integer, currency, datetime or `GENERAL` tag** — most of what steps 004-008
built and gated. Its stated reason for the type refusal (r4log.c:71-91) is that "the constant '6'
cannot be converted to an int which would be able to be looked up in the index file", which **is not
true of this port**: typed seek by `int`, `double` and `DateOnly` landed in step 008, gated on 3364
keys. Replicating the refusal buys a record set identical to CodeBase's for the same query, which is
the only thing a compatibility gate can compare. Extending makes the optimizer work on the tags this
port is best at, with no reference answer to check against — but the real check was never the
reference: it is the full-scan equivalence gate, which `PORTING-PLAN.md` §5 already makes
non-negotiable and always-on. Undecided, and it does not block the spec or step 010.

**The second choice — what to do with a defect that inverts a range.** At m4map.c:216, 243, 251 and
278 the reference writes `if ( tagPos = 1 && constPos == 0 )` — an **assignment**. C evaluates it as
`tagPos = (constPos == 0)` and tests the result, so the condition is `constPos == 0` alone and the
intended `tagPos == 1` half is discarded. The four sites are the operand-order reflections (`4 > K_NUM`
meaning `K_NUM < 4`), added deliberately under four `AS Feb 19/13` comments, so the intent is not in
doubt. The two readings agree whenever a comparison's operands are single nodes and diverge only for
a comparison nested inside a larger expression. **C# will not compile the letter of it**, so this
cannot be replicated by accident: the port must choose, and the recommendation in the spec (§10.1)
is to implement the intent and gate both operand orders inside an `.AND.`. Getting it wrong swaps
`lt` for `gt` and returns a **wrong record set**, which `CLAUDE.md` ranks above slowness — so this
is R12's most concrete instance and wants a corpus case before the code exists.

**And one thing that is not a choice: `EXPR` constrains `QUERY` more tightly than the plan said.**
`PORTING-PLAN.md` §5 listed `EXPR` among `QUERY`'s dependencies as though an evaluator were the
requirement. It is not. The optimizer never sees the filter text; it walks the compiled node array
and (a) identifies operators by **row-index range** over `v4functions` — `E4COMPARE_START..END` and
five sub-blocks, e4expr.h:155-157 — and (b) decides "is this subexpression some tag's key
expression?" by comparing two compiled node arrays **node-for-node**, including a `memcmp` over
`FIELD4` prefixes that `d4data.h:3602` orders a struct field to accommodate. Both are properties of
the representation step 010 is fixing right now at sub-steps 3 and 4. `DESIGN.md:294` already
preserves (a) by transcribing the table as data and gating resolved rows against the C's
`functionI`, but as a side effect of the resolution gate rather than by intent; (b) has no
counterpart yet — a typed AST has no `memcmp`, and the port must define structural equality over
nodes, deciding where §6's promotion wrappers sit in it. Recorded here so that sub-step 3 knows it
has a second consumer.

**Rejected — deferring the spec until `EXPR` was done.** The ordering argument runs the other way.
The spec's §3 is a contract *on* the expression engine's compiled form, and the cheapest moment to
satisfy a contract is while the thing it constrains is still being designed. Deferring would have
meant discovering (b) in step 011, after the resolution gate had frozen the node shape.

**Consequences.** R13 retired in `PORTING-PLAN.md` §6.2. §5's `QUERY` row now says what `EXPR` owes
it. The spec's §12 carries eight open questions; three want a generator case (a reflected comparison
nested in an `.AND.`, an `H`-field comparison, and an OR range) and one records that `bmf4OrOt` was
read for shape rather than transcribed. `ADR-11` and `ADR-23` are unaffected.

---

## ADR-47 — The scanner is table-driven, so the function table is transcribed before it · accepted

**Date.** 2026-09-03.

**Context.** [`dev/010-expr/PLAN.md`](dev/010-expr/PLAN.md) split step 010 with the lexer at sub-step
2 and the function table at sub-step 3. Porting the lexer showed the order is backwards. The
reference does not tokenize an operator and then look it up: `e4getOperator` hands the raw text to
`e4lookupInFunctionArray` with a length of −1, which **prefix-matches it against `v4functions` rows
36–106 in row order and returns the first match** (`e4parse.c:1195, 1226-1268`). Which of two
overlapping spellings wins is therefore a property of the table, not a longest-match rule: `>=` beats
`>` because row 60 precedes row 84, and `**` beats `*` because row 99 precedes row 100. The same is
true of `.T.`, `.NOT.` and the rest, over rows 30–35.

**Decision.** Sub-step 2 is **function table + lexer**, in that order; sub-step 3 is the parser. The
scanner holds no operator names of its own and calls `FunctionTable.FindByPrefix` for every one of
them. The transcription gate moves with the table and is now the step's first layer-4 gate.

**Rejected — a scanner with its own small operator list, reconciled with the table at sub-step 3.**
It is a second source of truth for exactly the fact `DESIGN.md` §2b says must have one, and it fails
in a way no test would catch: a list that agrees with the table today keeps agreeing after a
transcription slip, because both would be read from the same misreading.

**Rejected — a context-free scanner that maximally munches a class of operator characters and lets
the parser resolve it.** It is not the same language. Given `A <=> B` the reference matches `<=` at
row 68 and then refuses `>` as the start of a value; maximal munch yields `<=>` and refuses somewhere
else, with a different code. `DESIGN.md` §2b's "never accept a superset" rule cuts both ways —
refusing differently is as wrong as accepting differently.

**One transcription that looks like a bug and is kept.** `E4LAST_OPERATOR` is 106, two rows past the
last real operator, so `CHR` and `DEL` are matched where an *operator* is expected (`e4expr.h:154`).
Narrowing the band to 104 would make this port refuse text the reference accepts. Transcribed, and
`ExpressionLexerTests` pins it so nobody tidies it away.

**Consequences.** `PLAN.md`'s steps table and its first mutation now say sub-step 2.
`PORTING-PLAN.md` §5's `EXPR` row advances. The scanner takes two inputs the design had not named —
the set of table aliases a field may be qualified by, and whether the table holds long field names —
because both are read at scan time in the reference (`e4parse.c:2357-2417`); with no alias known, a
qualified name scans exactly as the reference scans it, which is why the default is empty rather than
a refusal. Three spec corrections came out of the same pass and are in
[`specs/EXPRESSIONS.md`](specs/EXPRESSIONS.md) §3 and §4.

## ADR-48 — An expression's type set is derived from what the reader admits, not chosen · accepted

**Context.** Step 010 had to decide which types the expression engine carries. Listing them invites
both errors at once: carrying a type nothing can produce, and collapsing two that look alike.

**Decision.** The set is a **closure, not a preference**. A value enters an expression through
exactly three doors — a field the reader opens, a literal the scanner builds, or a function's return
over those — so the set is fixed by `DBF-READ`'s `ReadableTypes` and by nothing this step decides.
It closes to **ten**, and `ExpressionValue` has exactly those cases. `r5wstr`, the OLE-DB structs,
the sized integers and `r4dateTimeMilli` are **unreachable rather than excluded**: their field types
are refused one layer below, so no expression can produce one and code for one would be dead.

**Why.** If `DBF-READ` ever widens, the closure recomputes and the engine grows by construction.
Deriving it also forced the two pairs into the open — `r4num`/`r4numDoub` and `r4date`/`r4dateDoub`
— which a careless design collapses. They are not exotic: they are two states of one ordinary field,
selected by what reads it, and §9.3 gives each half a **different key route**. Collapsing them is not
a scope reduction, it is a wrong key.

**Consequence.** The resolution gate's row coverage reports the unreachable rows as a declared list
with a reason — 39 of the 49 are exactly this closure's complement.

## ADR-49 — Key-legal and filter-legal are different sets, and a non-deterministic key is refused · accepted

**Context.** `DATE()`, `TIME()`, `RECNO()` and `RECCOUNT()` are legal in a filter and meaningless in
a stored key: a key built from the clock changes value every time it is evaluated, and one built from
the cursor's position depends on where the cursor was. The reference does not forbid them in a tag
expression; it simply produces a tag nobody can maintain.

**Decision.** A compiled expression knows whether it is **key-legal**, and a tag whose expression is
not is **refused when the tag is selected**, with a message naming which function made it so. The
same expression evaluates normally in a filter.

**Why.** This is a divergence from the reference and it is the safe direction: refusing is visible at
the moment a caller can act on it, while the reference's silence produces an index that disagrees
with itself between two runs. Naming the function is what makes it actionable — a caller who sees
`RECNO` knows what to change.

**Consequence.** No corpus case can gate it, because the generator would have to build a tag the
reference itself cannot maintain. It is asserted at layer 2 over a compile instead.

## ADR-50 — Prefix equality follows the reference, not Visual FoxPro · accepted

**Context.** `=` on strings compares only the common prefix (`u4memcmp` over `min(len(a),len(b))`),
so the reference says `"AAAA" = "AAA"` **and** `"AAA" = "AAAA"` are both true. Visual FoxPro with
`SET EXACT OFF` runs to the end of the **right** operand, so only the first is true. Witnessed in
`corpus/vfp/VFPFVAL.vfp.dump.txt`, and the reverse of what the source's own note at
`e4parse.c:59-62` claims.

**Decision.** Replicate the reference. Recorded as a divergence from the compatibility target rather
than as a bug in either.

**Why.** The stored keys in every corpus index were built by the reference, and a filter's record set
has to agree with the index it is read through. Following VFP here would make this port disagree with
the files it is reading.

**Consequence, and it is not symmetrical.** The same asymmetry appears in the ordering operators and
in the opposite direction from what anyone would guess: the width tie-break is set only on the two
**named head** rows, so `>` and `<` break a tie on width and `>=` and `<=` do not. `"AAAA" > "AAA"`
and `"AAAA" <= "AAA"` are both true. `EXPRESSIONS.md` §8 has the table; two records in the whole
corpus distinguish it.

## ADR-51 — The expression engine is internal, except the one setting a caller must be able to name · accepted

**Context.** Step 010's design said the engine would be internal and that the only visible change
would be `table.Tags["X"]` no longer throwing. ADR-42 then required the engine to take an explicit
date picture and century policy — which a caller has no way to supply through an internal type.

**Decision.** The engine stays internal. **`ExpressionOptions` is public**, and settable on
`CodeBaseEngine`; everything else — the parser, the resolver, the evaluator, the compiled form —
remains internal until `QUERY` needs a filter argument, which is that step's decision.

**Why.** Without it ADR-42's default is not a default but a wall: a tag over `CTOD` is refused and
nothing a caller can write will make it work. One small type with two properties and two presets is
the smallest surface that makes the policy sayable.

**Consequence.** Its documentation is now API documentation and follows docgen's rules, and the
default it advertises — infer no century — is the behaviour most callers will meet first.

## ADR-52 — The optimizer replicates CodeBase's tag refusals by default and widens by an explicit setting · accepted, collation half superseded by ADR-54

**Date.** 2026-09-04. Closes the first half of **ADR-46**.

**Context.** `e4isTag` (r4log.c:64-255) skips a tag entirely unless it is unfiltered, not
unique-or-candidate under the default `errDefaultUnique`, collated `none` or `machine`, and of key
type `r4double`, `r4charBin` or `r4memoBin` — so **CodeBase's optimizer cannot use an integer,
currency, datetime or `GENERAL` tag**, which is most of what steps 004-008 built and gated. Its
stated reason for the type refusal (r4log.c:71-91) is that "the constant `6` cannot be converted to
an int which would be able to be looked up in the index file". Step 008 converts exactly that, gated
on 3364 keys, so the reason does not hold here.

**Decision.** `CodeBaseEngine.QueryTagScope`, two values.

- **`Compatible`** — the default — replicates all four refusals exactly.
- **`AllSeekable`** widens the **type and collation** gates to every tag this port can seek.

The **filter and unique gates are not widened in either scope.** A filtered tag indexes a subset of
the table, so seeking it answers a different question; a `unique` tag stores one key per duplicate
group, so it cannot enumerate a range's records at all. Those two refusals are structural, not
conservatism, and CodeBase's reason for them is the port's reason too.

**Why a default that refuses more than the port can do.** The reference is only an oracle where both
sides used the same tags. Three of the four depths of step 011's gate — the per-node tag match, the
`fullyMapped` flag and the candidate bitset compared bit for bit — are meaningless on a tag CodeBase
would have skipped. Defaulting to `Compatible` keeps the strongest gate this project has pointed at
the code that most needs it.

**Why widen at all.** Refusing the integer, currency, datetime and `GENERAL` tags would make the
library's headline feature unusable on most of the corpus for a reason the port has already
disproved. And the widening is safe for the reason `PORTING-PLAN.md` §5 already relies on: the real
check was never the reference, it is the **full-scan equivalence gate**, which runs on every case in
both scopes and — unlike CodeBase's own version of it (r4log.c:756-768) — is not behind a debug flag.

**The collation refusal deserves its own note**, because it is the one with a real correctness
argument behind it: `GENERAL` tags are skipped because the residual comparison in `log4true` uses
`memcmp` order and a `GENERAL` tag does not, so results "could differ depending on if a tag was
available" (AS 04/26/00). That argument is inert here. Under the port's trust rule
(**ADR-53**) a term backed by a tag is never re-compared, and a term not backed by one never
consults the tag's order — so the two orders never meet in one answer.

**Rejected — widening by default.** It leaves three of the four gate depths with nothing to compare
against on precisely the tags this port is best at, which is where a decomposition bug is both most
likely and least visible.

**Rejected — replicating with no way out.** It makes the refusals permanent on the authority of a
comment the port has disproved, and there is no cost to the switch: both settings run the same
equivalence gate.

**Consequences.** `QueryTagScope` is the port's third public setting, after `ExpressionOptions`
(ADR-51) and the `BlockCache` pair (ADR-37). Step 011's gate runs Gate A in both scopes and Gate B in
`Compatible` only. `PORTING-PLAN.md` §5's `QUERY` row records the switch.

## ADR-53 — Two reference behaviours the port does not replicate: an assignment that inverts ranges, and a residual check that reads the wrong positions · accepted

**Date.** 2026-09-04. Closes the second half of ADR-46, and adds a second finding of the same family
that ADR-46 did not know about.

**Context — the first.** At m4map.c:216, 243, 251 and 278 the reference writes
`if ( tagPos = 1 && constPos == 0 )`. It is an **assignment**: C evaluates the condition as
`constPos == 0` alone, discards the intended `tagPos == 1` half, and clobbers `tagPos`, which is
never read again. The four sites are the operand-order reflections — `4 > K_NUM` meaning
`K_NUM < 4` — added deliberately under four `AS Feb 19/13` comments, so the intent is not in doubt.
The two readings agree whenever a comparison's operands are single nodes, and diverge only for a
comparison nested inside a larger expression. **C# will not compile the letter of it**, so this
cannot be inherited by accident.

**Decision.** The port implements the **intent**: reflect when the constant is the left operand. And
the corpus gets the case that tells the two apart — an `.AND.`-nested `4 > K_NUM` beside
`K_NUM < 4`, checked to return the same records. Getting it wrong swaps `lt` for `gt`, which is a
wrong record set and R12's most concrete instance, so it is gated rather than argued.

**Context — the second, found while designing step 011 and new since ADR-46.** `log4true`'s residual
rule is "trust a term to the bitmap exactly when `e4isTag` matched one of its operands"
(`QUERY-OPTIMIZER.md` §7.3), and the reference expresses it as
`(infoReportPtr-1)->tag == 0 && (infoReportPtr-2)->tag == 0` (r4log.c:770). **Those two positions are
not the operand roots.** `infoReportPtr-1` is always the right operand's root; `-2` is the node
before it, which is the *left* operand's root only when the right operand occupies a single node. For
a term whose left operand matched a tag and whose right operand is more than one node — say
`K_TEXT+K_CITY = UPPER("x")` — both positions read zero and the reference **re-evaluates a term its
own bitmap already answered**. Slower, never wrong.

**Decision.** The trust rule becomes a property of the query plan: **a term is trusted exactly when
decomposition produced a surviving leaf for it**, which is §11.5's own recommendation and which
trusts strictly more terms than the reference — only where the reference was being conservative by
accident of positional addressing.

**Why that is safe, stated rather than assumed.** Trusting a term is sound only if its leaf is exact
rather than a superset, and the two candidates for a superset both fail to be one. A **dropped
conjunct** widens the *branch* and not a leaf (m4map.c:117-121); it produced no leaf, so it is not
trusted, so it is re-evaluated — the rule handles it by construction. And the **partial-string
widening** turns out to be exact: `NAME > "SM"` on a `C(20)` field compares a 20-wide operand against
a 2-wide one, and `EXPRESSIONS.md` §8's tie-break — witnessed by the corpus in step 010 — makes
`"SM" + 18 blanks > "SM"` **true**, so the expression admits the whole `"SM…"` group that an exclusive
byte seek would have skipped and that `ge` restores exactly.

**And one thing that stops being an open question.** `QUERY-OPTIMIZER.md` §12 item 2 asked why only
two of the six operator branches widen a short string constant, and left open whether the asymmetry
was a second defect. Reading the four reflected branches together (m4map.c:211-283) answers it:
**the two branches that widen are exactly the two that write the `gt` slot, and they are the only two
that write it.** The other four write a slot where a short constant needs no adjustment. The
asymmetry is complete, not partial, and it is not a defect. §12 item 2 is resolved.

**Rejected — replicating the effective condition (`constPos == 0` alone).** It would mean choosing to
reproduce a typo, and the two readings differ only where the reference's answer is wrong. The port's
compatibility target is the bytes CodeBase writes and the records it returns for expressions it gets
right, not its defects — the same line ADR-33 drew when the C library's own comment was wrong about
year zero.

**Rejected — replicating `log4true`'s positional read.** It costs a residual evaluation per candidate
record on exactly the terms the bitmap already answered, to reproduce a slowdown.

**Consequences.** Both divergences are gated by step 011's Gate B depth 4 — the record sequence must
equal the reference's even though the port's residual filter ran on fewer terms — and by Gate A,
which needs no reference at all. `QUERY-OPTIMIZER.md` §10.1 already recommended the first; §7.3 and
§12 item 2 are updated with the second and the resolution. `PORTING-PLAN.md` §8's benign-divergence
list gains both.

## ADR-54 — A collated tag may never answer a query, and the full-scan gate is what found it · accepted (its account of the reference corrected by ADR-59)

**Date.** 2026-09-04. **Supersedes the collation half of [ADR-52](#adr-52); its type half stands.**

**Context.** ADR-52 gave `QueryTagScope.AllSeekable` two widenings: the key **type** gate, whose
stated reason in the reference does not hold here, and the **collation** gate. Its argument for the
second was that the reference refuses a collated tag because *its* residual comparison runs in byte
order and could disagree with the tag, and that "the argument is inert here, because a term backed by
a tag is never re-compared and a term not backed by one never consults the tag's order — so the two
orders never meet in one answer."

**That argument is wrong, and step 011's sub-step 8 proved it.** The two orders do not need to meet
in one answer. **A comparison in a filter is defined in byte order** — that is what evaluating it
does — while a collated tag stores its keys in another order, so answering the filter by seeking the
tag silently substitutes one for the other. And because a term answered by a tag is never checked
again, nothing puts back what the substitution dropped.

**The evidence, from `CDXCOLL` under `AllSeekable`.** The filter `K_TEXT > "M"` lost **six records** —
`alpha`, `cafe`, `café`, `Æther`, `æon` and `aeon`. Every one of them begins with a byte above `M`'s,
so the filter admits them; `GENERAL` collation sorts every one of them *below* `M`, so a range seek
of the collated tag started past them. A wrong record set, which `CLAUDE.md` ranks above slowness.

**Decision.** The collation gate is **structural**, alongside the filter and unique gates: a collated
tag is refused in **both** scopes. `AllSeekable` widens the key **type** gate only.

**Two things this also settles.**

- **The reference's refusal is right for its own stated reason**, and the reason is better than its
  comment suggests. It is not that a residual comparison *might* disagree with a tag; it is that the
  filter and the tag are in different orders and using the tag answers a different question.
- **`AllSeekable` needs a second, finer refusal that `Compatible` never reaches**: the constant must
  be expressible in the tag's key domain **exactly**. A fractional number against an integer tag has
  no exact key, and rounding it either way admits or drops the record on the boundary — `K_INT >= 2.5`
  is not `K_INT >= 2`. Such a term falls back to being checked per record. The reference has no
  equivalent because it never converts a constant into those domains at all.

**How it was found, which is the part worth carrying.** Every other gate in step 011 compares against
what the C library answered, and under `Compatible` a collated tag is refused — so no reference-backed
gate could see this at all. **Gate A computes its own expectation** by evaluating the same compiled
filter over every record, which is why it is the only check that can be pointed at tags the reference
would not use. `PORTING-PLAN.md` §5 already called it non-negotiable; it earned that here, on its
first run, twice — the collated defect and a key-domain conversion bug that wrote eight bytes of
double into a four-byte integer key.

**Rejected — keeping the collation widening behind a further opt-in.** There is no setting under which
returning fewer records than the filter names is what a caller wanted.

**Consequences.** `TagEligibility` refuses collation in both scopes and gains `CanExpress` for the
constant. `QUERY-OPTIMIZER.md` §3.4 and §11.1 are corrected. `CDXCOLL` joins the equivalence gate,
where it is the only table that can witness this, and it needs no generator run because its
expectation is a scan.

## ADR-55 — Compressed memo entries are read, decompressed, and refused when damaged · accepted

**Date.** 2026-10-29. **Supersedes [ADR-23](#adr-23).**

**Context.** ADR-23 refused type-3 entries because no corpus case could gate a decoder, and named
what would close it: zlib in the generator and a case with `code4memoCompress` on. Step 012 did that.
It also found ADR-23's premise half wrong: the wrapper did not need reconstructing. `c4compress` and
`c4uncompress` are in the drop (`C4CODE.C:400-470`, under `#ifdef S4COMPRESS`), and `FPT-MEMO.md`
§3.9's "bodies are not in this source drop" was a misreading.

**What the reference does, read and now witnessed.** Turning compression on at create makes the
table version `0x31` with `flags[1] = 1` (D4CREATE.C:1351-1355, 1424-1433). From then on an entry is
compressed when its payload is **longer than one block** (`m4file.c:744`), with no "only if
smaller": `CMPMEMO`'s 513 pseudo-random bytes are stored as 528. The payload is the uncompressed
length as a native `long` — little-endian on every Windows build — then a `compress2` stream at level
9 (`C4CODE.C:1560`), which is RFC 1950 zlib. Reading decompresses whatever says it is type 3, whether
or not the table declares the extension, ignores what `uncompress()` returns, and keeps reporting the
type as 3 (`m4file.c:207, 256, 268-282`).

**Decision.**

- **Read and decompress.** `MemoReader` inflates type 3 with the BCL's `ZLibStream` — no dependency,
  ADR-17 untouched — and every accessor sees the payload the writer was given. `GetMemoType` still
  answers `Compressed`, as the reference does.
- **Decompress regardless of the table's flag**, as the reference does. The flag no longer changes
  anything on the read path, so `MemoReader` stops taking it; `FeatureFlags.MayHaveCompressedMemos`
  stays, as a header fact.
- **Refuse every way the entry can disagree with itself**: too short for a prefix and a stream, a
  prefix above the reference's own `0x7FFFFFF0` guard (checked before allocating), a zlib header
  whose method or check value is wrong, a stream that ends before the declared length or runs past
  it, and a wrong Adler-32 trailer.

**Rejected — ignoring the result of the inflate, as the reference does.** It would hand back a
buffer of whatever had been written into it, and a wrong memo that reads as a right one is the worst
outcome a reader has. This is a divergence only on damaged files; on every entry the reference
writes, the two answers are the same bytes.

**Why the zlib header check matters.** A CodeBase built with `S4COMPRESS_QUICKLZ` (D4all.h:126)
writes the same type and the same prefix with a different algorithm. Without the header check its
entries would inflate to noise or to an exception from deep in the inflater; with it they are refused
with a message that names the likely cause.

**Corpus consequence.** The generator vendors **zlib 1.3.1** (`test-files-generator/third_party/zlib/`),
whose headers precede the drop's 1.1.4 ones. `CMPMEMO.fpt`'s compressed bytes are that version's
output; another zlib may compress differently, which would move `.fpt` bytes and never the dumps, since
the dump records memos decompressed. Turning `S4COMPRESS` on moved **no** byte of any other case.

**Not decided here — writing.** The port is read-only. When it writes, a compressed entry cannot be
byte-identical to the reference's unless it deflates exactly as zlib does, which .NET's deflate does
not promise; that is a question for the write path, not a reason to refuse reading.

## ADR-56 — Tables with compressed data are refused at open, and not supported · accepted

**Date.** 2026-10-29. Decided by the user.

**Context.** A version `0x31` table with `flags[2] = 1` stores its records compressed: CodeBase's
whole-file compression, written by `d4compress` or by creating with `compressedData` on. The header
is followed by an offset table in one of three formats, then the records in compressed blocks
(D4OPEN.C:2760 onward; `d4compress` output is opened read-only even by CodeBase). The port parsed the
flag into `FeatureFlags.HasCompressedData` and then ignored it, so such a table opened as though it
were plain and its compressed bytes would have been read as field values — found while closing
ADR-23.

**Decision.** **Not supported, and refused at open** with `NotSupported`, before the file length is
checked, since a compressed file is shorter than its records and that refusal would blame corruption.
The refusal applies only to `0x31`: the C library reads the flags on no other version
(D4OPEN.C:2152-2196), so a stray byte in a plain table is not a declaration.

**Why not support it.** It is a CodeBase-only extension that Visual FoxPro cannot read, switched on
explicitly and rarely; it is a storage layer of its own rather than an encoding of a field; and
writing it byte-identically would need zlib's exact output. Unlike compressed memo entries (ADR-55),
which sit inside an ordinary file and decompress in a few lines, it would reshape how every byte of
the table is located.

**If it is ever wanted.** A post-v1 capability. The generator already builds with `S4COMPRESS`, so a
corpus case is possible, and the port has the seam: a decompressing `IRandomAccessSource` beneath
the record reader would leave everything above it unchanged.

## ADR-57 — The suite is run in Release, and the timed gates skip themselves in Debug · accepted (amended by ADR-68)

**Date.** 2026-10-29. Amends [ADR-40](#adr-40): its floor stands, its evidence did not.

**Context.** `BlockCacheSpeedupTests.TheCacheMakesAWalkAtLeastTwiceAsFast` failed once in a full
native-Windows run. Measured on this machine, 1000-record passes: a cached tag walk is **2.35×**
faster than an uncached one in Debug and **~10×** in Release; Go+Skip 4.8× and ~17×. The same harness
against a worktree at step 009's close gives the same figures, so nothing regressed. ADR-40's support
for the timed walk, "7.4x Release, 11.6x Debug", was half wrong: 11.6× was the seek prediction
carried onto the wrong line, and no Debug walk had been measured. While the suite ran under WSL
through `/mnt/d` an uncached read cost ~170 µs, which hid the gap.

**Why Debug was the default.** Nobody chose it: `dotnet test` with no `-c` builds Debug, and the
documented command had none. Nothing depends on it — the library and tests hold no `Debug.Assert`
and no `#if DEBUG`.

**Decision.**

- **The suite is run with `-c Release`**, as documented in `FOR-DEVELOPERS.md`: it tests the build
  users get, and it is the build the timed gates were designed against.
- **The two timed assertions skip themselves** when the library carries a `DebuggableAttribute` with
  the JIT optimizer disabled, with a message saying to run in Release. The read-count gates are exact
  in any build and always run. **The 2× floor is not lowered.**
- `sonar.bat` stays on Debug, where inlining does not blur line coverage; the timed tests skip there
  and contribute no coverage worth having.
- **The timed tests run alone**, in an xUnit collection with parallelization disabled, which runs
  after the parallel collections have finished. Release alone was not enough: in a full parallel run
  Go+Skip once measured 1.91×, against ~4–17× by itself. With the collection, eight consecutive full
  Release runs passed. (The two test assemblies still run side by side; that has not shown up.)

**Rejected — making Release the default through `Directory.Build.props`.** It would make a plain
`dotnet test` do the right thing, at the cost of an IDE debugging session that silently runs
optimized code. Documenting the flag and making the one sensitive test refuse to mislead is enough.

**Rejected — lowering the floor or adding a Debug-specific floor.** A floor tuned to fit the build
measures the build. The timed gate exists for one signal — syscalls becoming cheap enough that the
cache stops paying — and only optimized code can show it.

**Seen, not decided.** In Release inside the xUnit host, cached Go+Skip sometimes measured 431 µs
against 100 µs standalone: the 300 ms wall-clock warm-up does not always reach tier-1 code there.
Alone, the ratio still clears the floor several times over; under the suite's own load it did not,
which is why the timed tests now run alone.

## ADR-58 — `Seek` takes the exact type: text is sought only in a character tag · accepted

**Date.** 2026-10-29. Decided in step 009's review of the defect; recorded here because it is a public
contract. Closes [`009-performance-audit/DEFECT-seek-string-on-a-non-character-tag.md`](dev/009-performance-audit/DEFECT-seek-string-on-a-non-character-tag.md).

**Context.** The typed overloads — `Seek(double)`, `Seek(int)`, `Seek(DateOnly)` and their
`SeekAtOrAfter`/`SeekAtOrBefore` siblings — already refused a tag of another kind. The text overloads
did not: on any tag that was not character they handed the caller's text to the code that builds a key
from a **record's stored bytes**. On a numeric tag unparseable text reads as zero, so the seek went to
the key for zero and reported Ok or NoRecord — a plausible wrong answer. Double, integer, currency,
date and datetime tags threw `ArgumentOutOfRangeException` or built garbage keys, depending on the
text's length.

**Decision.** `Seek(string)`, `SeekPrefix`, `SeekAtOrAfter(string)` and `SeekAtOrBefore(string)` take
**character tags only**, machine or collated. Any other kind is refused with `CodeBaseException`
(`Info`) naming the tag, its key kind and the overload that would have worked, **before** the tag's
search buffer is written, so the cursor does not move and a typed search already running survives.

**Consequence, accepted.** Currency, datetime, single-float and logical tags have no seek by value at
all for now: they have no typed overload, and text is no longer a back door into them (it never
worked). Adding `Seek(decimal)` and `Seek(DateTime)` is ordinary work when a caller needs it.

**Rejected — parsing the text into the tag's type.** Which text means which number or date is a
culture question (`1,5`, `01/02/03`) the library would have to answer for every caller, and the
reference's own conversion, `c4atod`, is not in the drop to copy. A caller who wants conversion writes
it, or uses an extension method outside the library's contract.

**Witness.** `SeekTypeGoldenTests` points every text overload at every one of the corpus's 41 tags and
takes the expected kind from the reference — the field's type in the table dump, the compiled type in
the expression dump, or the function table's return type for the one expression neither lists.
Restoring the old branch reddens exactly the 19 tags whose keys are not character.

## ADR-59 — The reference does answer queries with collated tags; the port's refusal is a divergence by decision · accepted

**Date.** 2026-10-29. Corrects the account of the reference in [ADR-54](#adr-54) and
`QUERY-OPTIMIZER.md` §3.4; ADR-54's decision stands.

**Context.** ADR-54 refused collated tags in both scopes and said the reference refuses them too, for
a reason "better than its comment suggests". Step 012 added `CDXCOLL`'s query dump and a case,
`QRYGATE`, with a lone GENERAL tag — expecting to watch the reference refuse it. It does not.

**What the reference does.** The refusal at r4log.c:114-120 is inside
`#if !defined( S4USE_GENERAL_TAGS_IN_RELATE )`, and `d4defs.h:669-673` defines that macro in every
S4FOX build that is not S4TESTING. So in every shipping build the refusal is compiled out and
`useGeneralTagsInRelate` is never read. The reference seeks the GENERAL tag for a filter it compares in
byte order and returns the wrong records: all six such filters in the corpus — four in `CDXCOLL`, two in `QRYGATE` — record `agree NO`
between its optimized answer and its own scan — `G_TEXT > "M"` returns 12 records of the 18 the
filter means, and `K_TEXT > "M"` on `CDXCOLL` loses the same six ADR-54 named.

**Decision.** The port keeps refusing collated tags in both scopes, as ADR-54 decided, and now says
so as what it is: **a deliberate divergence from the reference, in the direction of the right record
set**. `QueryTagScope.Compatible` therefore means "the reference's type, filter and unique refusals",
not "exactly the tags the reference would use".

**How the gates treat it.** A query the reference answered with a collated tag has no reference
decision the port can be compared with — and what it *would* have matched with the refusal in force
is not in the dump. So the decision gates (tag match, decomposition, candidate set, leaf evaluation,
residual) compare only the cases that used no collated tag; which cases those are is read from the
dumps (a matched tag whose index header names a sort sequence), never listed by hand. On the others,
`CollationDivergenceGoldenTests` checks what can be checked against the reference: the port takes no
collated tag, returns the reference's **scan**, and under a selected tag returns it in the order the
reference stored that tag's keys. `CDXCOLL` is in Gate A and in that class, and in no decision gate,
because every one of its filters reached `C_GEN` first.

**Rejected — matching the reference.** It returns records the filter does not select and drops ones it
does. `CLAUDE.md` ranks that above any compatibility argument, and the reference's own comment calls it
the problem the refusal was written to prevent.

**Also corrected.** `QUERY-OPTIMIZER.md` §3.4 cited `K_DUP = "CHERRY"` as the unique refusal's
evidence, but `T_DUP` sorts before `T_UNIQ` and the unique tag is never reached; `QRYGATE` is now the
evidence, and the first. Step 011's record said the filtered refusal could not be isolated; `T_FILT`
sorts before `T_NUM`, so `CDXBASE` isolated it all along.

## ADR-60 — `ub-mode`'s rules are adapted into the development approach, not installed as a skill · accepted

**Date.** 2026-10-30.

**Context.** Robert C. Martin's [`ub-mode`](https://github.com/unclebob/ub-mode) is an agent skill
of engineering rules — part process, part design discipline — paired with quality-gate tools
(`crapper`, `dryer`, `mutator`, `uml-viewer`) kept in neighbouring repositories. Many of its rules
are ones this project already follows; several are not stated anywhere here and are worth having.

**Decision.** The rules worth having are restated in `DEV_APPROACH.md`, in our words and in the
phase they belong to, with `ub-mode` cited once as their source. Where `ub-mode` and this project
disagree, this project's rule stands. Taken: redesign rather than bolt on, subtract before adding,
make the illegal state unwritable, parse once at the edge, do not silence the compiler, idempotent
operations, one writer for shared state (§3.4); test-first in execution and the "returns nothing"
check (§4); fix the cause and attack the premise (§6); commit messages saying why, what and how it
was proved (§7).

**Rejected — installing `ub-mode` as a skill beside `DEV_APPROACH.md`.** Two documents would both
claim to be the process, and they conflict: `ub-mode` pushes to the main line at the end of every
change, where this project commits and pushes only when asked; it cleans up worktrees, which this
project does not use. `ub-mode` also carries no licence, so copying its text verbatim into a GPL
repository is unclear, where restating ideas with attribution is not.

**Rejected — its tools as they stand.** `crapper`, `dryer` and `mutator` cover Clojure, Java, Go,
TypeScript, Rust and Python; none reads C#. `uml-viewer` is a Clojure application with no licence.
Duplication is already measured by the Sonar analysis.

**Taken instead — Microsoft's C# ports.** [`crap4csharp`](https://github.com/microsoft/crap4csharp)
and [`mutate4csharp`](https://github.com/microsoft/mutate4csharp), both CC0, port `crap4java` and
`mutate4java` from the same lineage as `ub-mode`. They are not vendored: `tools/fetch.bat` and
`tools/fetch.sh` clone them into `tools/`, which is gitignored for them, and build them;
`tools/README.md` says how to run them on this repository's layout. They are not packed as dotnet
tools — neither repository packs one, and the `crap4csharp` package on NuGet is a third party's,
unverified and not built from Microsoft's repository. They are not pinned to a commit either: every
fetch takes the latest, by decision, and prints the commit it built so a number can be traced.

**Rejected, for now — Stryker.NET.** The established .NET mutation tool, and it leaves sources alone,
where a clean `mutate4csharp` run writes a manifest comment into the file it mutated. Not taken
because `mutate4csharp` is the one paired with the rules adopted here; to revisit if the footer
proves unacceptable.

**Not yet — thresholds.** `crap4csharp` fails any member above a fixed 8.0; its first run here put
93 of 663 members above it, most of them code that only the Golden layer covers. No CRAP or mutation
threshold is a gate until the numbers have been studied, and `DEV_APPROACH.md` states none.

**Not taken, for now.** A glossary of domain terms: terms are defined where they are used, in
`specs/`, and a glossary would be one more document to keep true. "Keep a log" and "ship the
smallest edit" are already the step `STATE.md` and `CLAUDE.md`'s ground rules.

## ADR-61 — A null does not leak between records: the reference's sticky `isNull` is not replicated, and the corpus witnesses both readings · accepted

**Date.** 2026-10-30. Step 012, sub-step 4; `DESIGN.md` Decision 3.

**Context.** In the null-aware build every computed node sets its own `isNull` when an operand is
null (e4functi.c:334-337 for `+`, :2325-2327 for `<>`), and no path clears it; only the field
loaders reset theirs (`e4fieldCopy`, :608-616). One compiled `EXPR4` evaluated record after record
therefore reports a computed node null on every record after the first null one. That is invisible
in a value until a parent reads a computed child's flag — a comparison over `K_NNUM + 1`, or `.NOT.`
over a comparison — and then it is a different answer: in `CDXEXPR`, record 1 is null, so the
reference answers `K_NNUM + 1 > 0` and `.NOT.(K_NNUM = 0)` with false on all sixteen records.

**Decision.** The port evaluates every record as though the expression had been parsed for it
alone. A filter whose answer depends on which records were evaluated before it cannot be answered by
an optimizer that evaluates a subset: replicating it would make the full-scan equivalence gate
unsatisfiable, and would make one record's membership depend on the scan order.

**How the corpus holds both.** The generator evaluates every field expression twice — through one
`EXPR4` across the records, as before, and parsed afresh for each record — and writes a `fresh` line
wherever the two differ, the same move as step 011's depth 0. The port's value gate reads the fresh
value where there is one. A golden test pins **where** they differ: on `.NOT.(K_NNUM = 0)` and
`K_NNUM + 1 > 0`, at every non-null record after the first, and on none of the other 80 field
expressions. So the stickiness is a witnessed fact rather than a reading of the source, and an
expression that started to differ would fail the test instead of quietly moving the gate.

**And the defect it uncovered on the way.** `.NOT.` of a null operand is false and null in the
reference (`e4not`, :2247-2261); the port negated it, so `.NOT.(K_NNUM = 0)` held on every null
record and a filter meant to leave out the zeros returned the nulls as well — a wrong record set.
The decomposer never optimizes a negation (m4map.c:288-291), so the evaluator is the only path, and
it is fixed there.

**Not done.** No null filter is added to the query lists: the reference's own scan answer would be
the sticky one, so its record sets would disagree with the port by design and gate nothing.

## ADR-62 — Expressions over several open tables come into v1, ahead of relations and apart from them · superseded by ADR-89

**Date.** 2026-10-30. Decided by the user while step 012's tag-context parse was being planned.

**Context.** The reference resolves `ALIAS->FIELD` and `ALIAS.FIELD` against every table open in the
`CODE4` (`getData4fromName`, e4parse.c:2357-2380), and reads the field from that table's current
record. Relations depend on it — a relation's filter and sort are parsed against the master and name
the slaves' fields (r4relate.c:5130, :6036) — but the expression engine does not depend on
relations: whoever positions the other table decides the record. This port resolves only the
table's own name, so another table's alias is an unknown field (−210), and −510, the refusal of a
tag expression that names another open table (e4parse.c:2383-2387), is unreachable.

**Decision.** Expressions over several open tables become a capability of their own, `EXPR-ALIAS`
(`PORTING-PLAN.md` §5, P1), planned as step 014. Multi-table relations stay out of v1 (§2.3).

**Rejected — doing it only with relations, after v1.** It would keep −510 untestable until then,
and tie a parser-and-evaluator change to the join machinery, which is far larger and does not
need to come first.

**What it must not get wrong.** To a query over one table, a field of another is neither a constant
nor that table's field. A term reading one goes to the per-record check, never to a tag — or the
optimizer answers from an index for a value it never looked up (R12).

## ADR-63 — A tag is created the way `i4create` creates it, on every path; what `i4tagAdd` leaves out is not ported · accepted

**Date.** 2026-10-31. Decided by the user during step 012's sub-step 5a.

**Context.** The reference creates a tag in two places: with its index (`i4create`) and added to an
existing one (`i4tagAdd`). The second leaves out steps the first has (CDX-FORMAT.md §8.6). One of them
breaks files: when the expression holds `ASCEND`/`DESCEND` of a string and the collation is not
machine, `i4create` parses the expression again once the collation is set, and `i4tagAdd` does not. It
writes the length from the first parse, the expression resolves wider at open, and the reference
refuses its own file (E84901). The generator hit it with `DESCEND(K_TEXT)` under GENERAL. The others
lose a candidate tag's flag and skip the expression-size and logical-filter checks.

**Decision.** When this port writes indexes (`WRITE`, `PORTING-PLAN.md` §5), one routine creates a
tag for both paths, and it follows `i4create`: parse, choose the collation (machine for an expression
that is not collatable), then resolve **for the tag** — `TypeResolver.Resolve(parsed,
TagContext.For(collation))`, the call the open path makes — and take the key length from that.
Because create and open compute the length through one function, they cannot disagree; the
reference's defect needs two parses at two times, and this has one. A candidate tag gets 0x04; the
two size checks and the logical-filter check are made.

**What it costs.** A tag this port adds where the reference would have used `i4tagAdd` differs from
the reference's bytes where the reference is wrong: the key length of such a tag (and so every key),
and a candidate's `typeCode`. There is no reference file to match for the first — the reference's
own is unreadable — and the second is the value `i4create` writes for the same tag.

**Rejected — porting `i4tagAdd` as it stands.** It reproduces a file nothing can open.

**Rejected — patching `original/source/` so the generator's `i4tagAdd` is correct.** The corpus would
then witness our fix, not the reference, and every `FILE.C:line` citation below the edit would move.
The generator builds such tags through `i4create` instead (case `TAGGEN`), which is the reference's
own correct path. If a later step needs the file layout only an added tag has, a patch applied to a
copy in `test-files-generator/`, with its own ADR, is the route.

## ADR-64 — A tag whose whole expression is `ASCEND` or `DESCEND` of a string is sought through that transform · accepted

**Date.** 2026-10-31. Decided by the user during step 012's sub-step 5a.

**Context.** The reference seeks a character tag by converting the caller's value with the tag's
collation alone (i4init.c:582-614): the identity in machine order, the collation otherwise. A
`DESCEND` tag's keys are complemented, so in machine order the caller must pass `DESCEND(value)`, and
under GENERAL nothing finds them at all — the caller's `DESCEND()` runs outside the tag, without the
collation, and the result is then collated again (EXPRESSIONS.md §9.5). This port's `Table.Seek`
takes text, through which complemented bytes cannot be passed, so a `DESCEND` tag could not be
sought here either.

**Decision.** When a tag's expression is, as a whole, `ASCEND(x)` or `DESCEND(x)` with `x` a string,
the value sought goes through the same transform the key went through: padded to the operand's
width, collated when the tag's collation is not machine, complemented for `DESCEND`. A prefix seek
keeps the heads only, as a collated prefix seek does, then complements them. Seeking `"zebra"` finds
the record holding `zebra` in a `DESCEND(K_TEXT)` tag, in machine order and under GENERAL alike.
Where `ASCEND`/`DESCEND` is only part of the expression, the value does not map onto a key, and the
seek converts as it does today.

**No oracle, and what stands in.** The reference never answers this seek. The expectation is the
stored keys: every record's own value, transformed for the seek, must equal that record's key in
`TAGCTX.cdx` (machine) and `TAGGEN.cdx` (GENERAL), and the seek must land on it.

**What it changes.** A caller who, following CodeBase, passes an already-complemented value no longer
finds it; with text that was never possible here.

## ADR-65 — `UPPER` and `LOWER` change case by the table's own code page; an unmarked table by ASCII unless the host names its encoding · accepted

**Date.** 2026-10-29 (the rule, step 012's Decision 1), amended 2026-10-31 (unmarked tables). Decided
by the user.

**Context.** Neither reference gives a mapping worth copying. CodeBase, under CDX, uses Windows
`CharUpper` — the **host's** ANSI code page — for a table marked 1252 or 1250, and `c4upper`
otherwise (e4functi.c:2878-2911); in the default build `c4upper` is `_strupr_s`, which in the C
runtime's default locale changes `a`–`z` only (c4.c:1264-1293). Visual FoxPro maps through its
host's code page. Either way the answer depends on the machine, and in a cp1251 table
`UPPER("привет")` stays lower-case. The port mapped ASCII only, byte by byte — which in a
multi-byte table also changes a trail byte that happens to equal a letter, corrupting the character
(Shift-JIS Cyrillic `а` is `84 70`, and `70` is `p`).

**Decision.** Case is changed by the table's code page — the encoding its text is read with — using
Unicode's **invariant** mapping. A character is replaced only when its other case is a character of
that code page taking exactly as many bytes; otherwise it is left as it stands, because a value's
width is fixed. A single-byte code page gets a 256-entry table per direction; a multi-byte one is
walked a whole character at a time. The map is built on first use. A table that names no code page,
or one this library does not know, maps `a`–`z` only — as CodeBase does for it — unless the host
set `CodeBaseEngine.DefaultEncoding`, which states the encoding of its unmarked tables and then
decides.

**Why invariant and not a culture.** A code page does not name a language (cp1251 serves several),
and the only place a culture differs from the invariant mapping is the Turkic `i`, where following
it would change the key of an all-ASCII value.

**Why ASCII for an unmarked table** (the amendment). The design first mapped it by its read
encoding, cp437. But CodeBase writes unmarked tables by default and leaves their non-ASCII letters
alone, so an `UPPER` tag it built stores them unchanged, and mapping by cp437 would seek another
key. An unmarked table states no language, and `a`–`z` are right in every ASCII-compatible code page.

**No full oracle.** The expectation is the rule itself, rebuilt in a layer-1 test from each
encoding and Unicode for every code page the marks name. The Visual FoxPro oracle confirms the one
code page where its host and its table agree, 1251: `VFPFUNC.CDX`'s `T_UPPER`/`T_LOWER` keys are
rebuilt byte for byte, and `LOWER("AB1c" + CHR(201))` answers as Visual FoxPro did.

**What it costs.** An index another engine wrote with `UPPER`/`LOWER` over non-ASCII letters, under
a mapping other than this one, is unsupported: its stored keys disagree with what this library
computes, so a seek or a query through such a tag can be wrong. It cannot be detected — a CDX
carries no writer's mark — so it is documented (`Table.Query`, `Table.Seek`, `README.md`); the
remedy is to reindex. An index agrees when its keys are ASCII, when Visual FoxPro wrote it on a host
whose ANSI code page is the table's, when CodeBase wrote it for a 1252/1250 table on such a host, or
when CodeBase wrote it for an unmarked table and the host names no encoding for those.

**Rejected — transcribing case tables per code page by hand.** They would be typed-in bytes with no
oracle either; the rule derived from `Encoding` is the same answer, checkable.

**Rejected — following the host's ANSI code page, as both references do.** It makes the stored key
depend on the machine that wrote it.

## ADR-66 — A filter's string literals are encoded as the table's text is read · accepted

**Date.** 2026-10-31. Decided by the user during step 012's sub-step 6.

**Context.** The parser encodes a string literal through an encoding it is given, Latin1 by default,
because a tag's expression comes from a header of bytes and Latin1 carries each byte to one
character and back. `Table.CompileFilter` passed none, so a filter — text the caller wrote — had its
literals encoded as Latin1 too. On a cp1251 table `K_TEXT = "Йи"` compared bytes nobody stored, and a
character Latin1 cannot hold became `?` and matched nothing, silently. `Table.Seek(string)` already
encoded its value as the table's text is read.

**Decision.** A filter's literals are encoded with `Table.TextEncoding`, as `Seek` does. A filter
whose text is plain ASCII does not ask for the encoding, since ASCII is the same in every code page a
table can be marked with — so it still works on a table whose encoding is unavailable (620, 895, or
no provider registered). A literal holding a character the code page cannot represent refuses the
filter (`UnrecognizedValue`) rather than turning into `?`. A tag's expression is still read as
Latin1: it is bytes, not text.

**Rejected — leaving Latin1 and documenting it.** A filter is the main way to ask this library a
question, and in a non-Latin table it could not name a value.

## ADR-67 — Nothing is made public for tests; every public forwarding member gets a test that it forwards, and the target gets the rest · accepted

**Date.** 2026-10-31. Decided by the user while step 013 was being planned.

**Context.** Step 013's audit (finding F5) counted about forty members of the public API — `Table`,
`Tag`, `CodeBaseEngine` — at 0% unit coverage, nearly all one-line forwards to internal classes
that are tested at their own level. Only the golden suite calls the forwarding itself, so a forward
to the wrong place (the wrong field, the wrong overload, the wrong cursor) would be caught only if
some corpus gate happened to read through it.

**Decision.**

1. **Nothing becomes public for a test's sake.** A public member is found and used. Tests reach
   internal classes through `InternalsVisibleTo`, and a seam a test needs is `internal`.
2. **Every public member that forwards gets at least one test** proving it reaches the right place:
   a call through the public member whose observable result only the intended target produces. Not
   a `Verify` on a mock — the forwarding is proved by what comes back.
3. **Exhaustive coverage of what the target does belongs to the target's own tests**, not to the
   forwarding member's.

**Rejected — no test for a one-line forward.** Cheap, but a forward to the wrong target is a real
defect, and the golden suite proves it only by accident of what it reads.

**Rejected — repeating the target's tests through the public member.** It doubles the suite and
couples the public tests to every rule the target holds.

## ADR-68 — The unit-test project runs without tiered compilation, so the timed gates time optimized code · accepted

**Date.** 2026-10-31. Decided by the user during step 013. Amends [ADR-57](#adr-57): settles what it
recorded as *seen, not decided*.

**Context.** `BlockCacheSpeedupTests` kept failing now and then in Release, after ADR-57's
measures. ADR-57's remaining suspect was the second test assembly running beside the unit one. A
probe running the gate's own harness, five runs each way on an idle machine, 1000-record tag walk,
µs per pass, uncached timed first:

| | uncached | cached | ratio |
|---|---|---|---|
| tiered (the default) | ~1230 | ~460–475, once 644 | 2.6–2.7×, once **1.91×** |
| tiered compilation off | ~960 | ~110 | 8.5–8.8× |

Timed cached first, the tiered cached pass ranged from 92 to 199 µs (4.7–10×) and the untiered one
stayed at 110–111, once 174. A first series, taken while a mutation run's four workers were busy
beside it, gave the same picture, as did one with the golden suite running beside: tiered 2.3–2.9×,
untiered 6.8–9.0×. The neighbouring assembly costs little. The JIT tier costs everything: the uncached pass is mostly
file I/O, which code quality barely touches (1230 → 960), while the cached pass is managed code
alone, four times faster fully optimized (470 → 110). After the 300 ms wall-clock warm-up the cached
path is often still tier-0 code, so the ratio measures how far tier one has got, and sits at the 2×
floor. Whether a longer warm-up would converge to ~113 under tiering was not measured.

**Decision.** `CodeBase.Net.Tests` sets `<TieredCompilation>false</TieredCompilation>`: every method
is compiled fully optimized on first call, and the timed gates compare finished code. **The 2× floor
is not lowered**, and the timed tests keep their own non-parallel collection and their Release-only
skip (ADR-57). The golden project keeps the default: it times nothing.

**Cost.** The unit suite runs code without dynamic PGO, which tier one would add, and starts a little
slower. Neither affects what any test checks. A host application with tiering on reaches the same
optimized code later, and possibly better; the gate asks only whether the cache pays, which shows
the same either way.

**Rejected — a longer warm-up, or warming until the timing settles.** It is the heuristic that
already failed: how long tier one takes depends on the JIT's background queue and the rest of the
process, and a settle-detector adds its own threshold to tune.

**Rejected — a separate project for the timed tests.** Same isolation of the setting, at the price of
a sixth project, its Sonar entry and its packages, for two tests.

## ADR-69 — A query's top or bottom that finds nothing leaves it past the end, as the reference means to, in every path · accepted

**Date.** 2026-10-31. Decided by the user during step 013 ("check how the reference behaves, close
the holes and fix it").

**Context.** Step 013's mutation run over `Query.cs` left `Top`'s and `Bottom`'s flag resets
untested. Checking what they should be against the reference (`QUERY-OPTIMIZER.md` §7.5): a
`relate4top` that finds nothing returns `r4eof` with end of file set, and beginning of file only
when the table is empty; a `relate4bottom` that finds nothing returns `r4eof` too — not `r4bof` —
and the 01/28/00 fix moves the table to end of file so that `relate4eof` agrees, its beginning
flag left set by the backward skip. In two of its three paths the reference returns `r4eof` without
moving, so `relate4eof` reads false. The port set `Bof` alone after a failed `Bottom`, the mirror
image of `Top`, which nothing in the reference does.

**Decision.** A `Top` or `Bottom` that finds nothing sets `Eof`. `Bottom` sets `Bof` as well; `Top`
sets it only when the table holds no record, and clears it otherwise. Both return `NoRecord` and
leave `RecordNumber` at zero. This is the reference's intended behaviour, applied in every path —
the two where it returns `r4eof` with end of file unset are a defect, not replicated, as
ADR-53 and ADR-61 treat the reference's other defects.

**Compatibility cost.** None for a caller testing `Eof` after a top or a bottom, which is the
idiom the reference's comment protects. A caller of the reference who read `relate4eof` after a
failed record-order or tag-order bottom saw false; the port says true.

**Rejected — keeping the mirror (`Bottom` sets `Bof` only).** Symmetric, and what the port had,
but the reference says the opposite on purpose, and an `Eof` test after a bottom over an empty
result would report a record that is not there.

**Rejected — both flags on every empty result.** Simpler to state, but a `Top` over a non-empty
table with no match leaves the reference's beginning flag clear, and nothing argues for differing.

## ADR-70 — A unit test that runs past its time limit ends the test process · accepted

**Date.** 2026-11-01. Decided by the user during step 013: one watchdog over the whole unit-test
assembly, a per-test attribute that allows longer, and one second for every test without one.

**Context.** Re-running `mutate4csharp` over `Query.cs` left `CodeBase.Net.Tests.exe` processes
behind, their parents dead, each spinning cores until killed by hand — one per mutant that turned a
cursor step into an infinite loop. The tool times a run out and kills `dotnet test` with its process
tree, but the chain is `dotnet test`, `vstest.console`, `testhost`, the test executable, and the
last one escapes. Why exactly was not established. An xUnit `Timeout` does not help: it reports the
test and leaves the looping thread, and so the process, running. The same orphans most likely
explain the loaded machine behind the timing measurements of the session before.

**Decision.** `CodeBase.Net.Tests` carries an assembly-level `BeforeAfterTestAttribute`,
`RunTimeWatchdog`, which arms a timer before each test method and disarms it after. A timer that
fires writes the test's name to standard error and kills the process. The limit is one second;
`[MaxRunTime(seconds)]` on a test method raises it. Only the two timed `BlockCacheSpeedupTests`
carry it, at ten seconds (they run about 1.2 s). The watchdog stands down while a debugger is
attached. `TagCursorTests`' one `Timeout` is removed: it has the same hazard and the watchdog
covers it.

Measured on 2026-11-01, the slowest test without the attribute: 315 ms in Release, 277 ms in Debug,
540 ms in Debug under coverlet (`sonar.bat`'s run). Four Debug suites at once, twice, on 32 cores:
all green.

**Cost.** A test that is slow by design needs the attribute, and one that slows past a second on a
slow or loaded machine ends the run rather than merely passing late — the run then names it. Under
`dotnet test` the xUnit VSTest adapter waits 60 seconds after the process dies before reporting the
crash (`CrashDetectionSinkTimeout`, not configurable through run settings in 3.1.5), so a looping
mutant still costs the mutation tool its own timeout; it no longer leaves a process behind. The
test class's constructor is not timed.

**Rejected — `Environment.FailFast`.** The same exit with a stack trace, but each one goes through
Windows Error Reporting and leaves a report behind; a mutation run makes dozens. The stack of the
watchdog's own timer says nothing the message does not.

**Rejected — `[Fact(Timeout = …)]` per test.** Reports the loop and leaves it running.

**Rejected — a watcher in the mutation script that kills orphans.** Works only where it is
remembered, and leaves a developer's own hung run hung.

**Rejected — fixing `mutate4csharp`** (a Windows job object around the run). Not this repository's
code; the watchdog fixes the symptom for every runner.

## ADR-71 — A picture's four year letters are the whole year, with or without the century letters · accepted

**Date.** 2026-11-01. Decided by the user during step 013, sub-step 6.

**Context.** A date is written as text through the configured picture (`DTOC`, EXPRESSIONS.md §7.3).
The reference's Swedish and Finnish builds set the picture `YYYY-MM-DD` (C4CODE.C:1126-1140), and its
`c4encode` (c4.c:934-971) maps a picture onto the stored `CCYYMMDD` by letter: with no `C` in the
picture it skips the century digits, writes the two year digits into the first two `Y` positions,
and leaves the other two as the letters themselves — 15 June 1987 is `87YY-06-15`. The port wrote
the wrong digits instead: `8706-06-15`, the year's last two digits and then the month's. The port's own
reading of a date through a picture (`CTOD`) already takes `YYYY` as the whole year, so neither
wrote what it reads back.

**Decision.** With no century letter in the picture, one or two `Y` are the year within its century,
as in the reference; three or four are the year's last three or four digits, so `YYYY` is the whole
year exactly as `CCYY` is; more than four pad the year with leading zeros. A date written through a
picture reads back through it as the same day.

**Cost.** A `DTOC` key under such a picture is not the reference's bytes. Only the Swedish and
Finnish builds of the reference use one, and their output there is not a date anyone could read
back, so a file holding it is not one this library expects to meet; `DIVERGENCES.md` of step 013
lists it.

**Rejected — the reference's bytes.** Literal `YY` in a date is a defect, and replicating it would
make `DTOC` and `CTOD` disagree on the same picture.

**Rejected — refusing such a picture.** It is the picture two of the reference's own builds ship
with; the meaning is not in doubt.

## ADR-72 — Long field names are read, and the feature flags are read on version 0x31 only · accepted

**Date.** 2026-11-12. Decided by the user during step 013, sub-step 7a-1.

**Context.** CodeBase writes a table whose field names exceed ten characters in a layout of its own
(DBF-FORMAT.md §4.2): version `0x31`, `flags[4] = 1`, and each descriptor its last 21 bytes, a
two-byte length and the name. FoxPro cannot read it; the reference reads it, and expressions over it
may name fields longer than ten characters (e4parse.c:2404-2417). The port refused the layout outright,
with no ADR — the one refusal `DIVERGENCES.md` found undecided. It also reported the feature flags on
every version while the reference reads them on `0x31` only (D4OPEN.C:2150-2200), so a `0x30` table
with byte 16 set was refused as a long-name table; the compressed-data refusal escaped only because
`DbfOpener` checks the version a second time.

**Decision.** The layout is read: the descriptor run is walked as the reference walks it, ending at a
`0x0D` or two bytes before the region's end (D4OPEN.C:2709-2731), and both layouts decode their shared
21 bytes through one routine. The table's long-name flag reaches every expression compiled over it as
a required argument of `TableFieldMetadata`, so no compile path — filter, tag at open, tag cursor,
optimizer probe — can leave it at a default; a default is what had every path refusing long names. On
any version but `0x31`, all eight flag bytes are ignored. Gated by corpus cases `LONGNAME` (the layout,
its tags and queries) and `FLAGS30` (a `0x30` table with every flag byte set, which the reference
reads as ordinary).

**Consequence.** Reading only: the port writes no table yet. When `WRITE` comes, a name longer than ten
characters makes it write this layout as D4CREATE.C does — the caller's name as given, not
upper-cased, no 263-byte reserve, `0x0D 0x1A` at the end.

**Rejected — inferring the flag from the field names** (any name longer than ten characters). It needs
no plumbing, and differs from the reference only in the error code for a long name that matches no
field in a long-layout table whose names are all short. Rejected by the user in favour of the header's
flag, which is what the reference reads.

**Rejected — keeping the refusal.** The layout is the reference's own, documented and now witnessed;
refusing it refused tables the reference opens.

## ADR-73 — RECNO() may key a tag; DATE(), TIME() and RECCOUNT() may not · accepted

**Date.** 2026-11-12. Decided by the user during step 013, sub-step 7a-2. Supersedes ADR-49 in part.

**Context.** ADR-49 refused a tag whose expression reads `DATE()`, `TIME()`, `RECNO()` or
`RECCOUNT()`, on the ground that such a key could never be found again. For three of them that holds:
the clock and the table's size change, so a key rebuilt later is not the one stored. For `RECNO()` it
does not. The reference sets the record number to each record's own before it evaluates that record's
key (R4REINDX.C:387-391, r4reinde.c:762-767), and `RECNO()` reads it (E4FUNCTI.C:2509-2516), so a
record keys by its own number every time — `NAME + STR(RECNO(), 4)` is the usual way to make a name
tag unique.

**Decision.** `RECNO()` is key-legal; the other three stay refused when the tag is selected, naming
the function. A key rebuilt for a record — to land a tag on the table's current record — is evaluated
with that record's number, which travels with its buffer rather than in the context a cursor was built
with. Gated by corpus case `RECNOTAG`: every stored key rebuilt from its record, the seeks, and the
reference's own query answers, which use the `RECNO()` tag.

**Consequence.** The three refusals are a divergence a caller can meet, documented on
`Table.SelectTag` and in `README.md`.

**Found on the way, and fixed.** `RECNOTAG`'s `NAME + STR(RECNO(), 4)` is the corpus's first key with
pad bytes inside it, and it showed that a search value with trailing pad was compared over the whole
key length. The reference compares it over the length it was given, pad included
(b4block.c:2303-2325): `"beta   "` in a 14-byte tag finds `"beta         1"`, which the port missed.
Every earlier witness had a value as long as the key, where the two readings agree. CDX-FORMAT.md §7
is corrected.

**Rejected — refusing all four, as before.** It refused a tag the reference keys and maintains
correctly.

**Rejected — opening all four for walking by their stored keys.** Landing on the current record
rebuilds its key, which for the other three would not be the stored one; and the optimizer must never
answer a filter from them.

## ADR-74 — A tag keyed through the date picture is refused until a caller chooses the picture · accepted

**Date.** 2026-11-12. Decided by the user during step 013, sub-step 7a-3. Implements ADR-42.

**Context.** ADR-42 decided that a tag whose key passes through the date picture is refused unless the
picture is explicitly configured: the index records a key's length and not the picture, and two
pictures of one length (`MM/DD/YY`, `DD.MM.YY`) key the same date differently. Going through
`DIVERGENCES.md` found that the refusal was never written. `CDXEXPR`'s `T_DTOC`, keyed under
`MM/DD/YY`, was selected under the engine's default picture `CCYYMMDD` — eight characters too — and the
optimizer answered from its stored keys while the per-record check read through the default:
`DTOC(K_DATE) = "01/01/00"` counted 2 by the tag and 0 by the records. A wrong record set, unseen
because no query case filters on `DTOC` and every golden test over `T_DTOC` configured the picture.

**Decision.** A key expression with `DTOC` or `CTOD` anywhere in it is refused when the tag is
selected, naming the function and the setting, unless the engine's `ExpressionOptions` were chosen.
"Chosen" is a mark on the options object: an engine's untouched default is an internal instance with
`Invariant`'s values marked unchosen; every public instance and everything derived from one is chosen,
so a caller who assigns `ExpressionOptions.Invariant` on purpose has chosen it. `Table.QueryTags`
already leaves out a tag that cannot be selected, so the optimizer never uses such a tag under the
default either. Gated against the reference's own keys for `T_DTOC` in `CDXEXPR.cdx.dump.txt`.

**Consequence.** Under the default, such a tag cannot be used; a `DTOC` filter still works, by the
per-record check, under the default picture. A caller who sets the picture the tag was built with gets
the tag back. `README.md` lists it under "Differences from CodeBase".

**Rejected — a flag on the engine, passed down.** The options already reach `SeekConverter.For`; a
mark on them needs no new parameter on any path.

**Rejected — refusing only when the picture is the invariant one.** "Explicitly configured" is ADR-42's
word, and a caller may choose `CCYYMMDD` on purpose.

## ADR-75 — The `'7'` datetime-with-milliseconds type is read, evaluated and keyed · accepted

**Date.** 2026-11-12. Decided by the user during step 013, sub-step 7a-4. Supersedes ADR-32.

**Context.** `'7'` (`r4dateTimeMilli`) is a CodeBase field type that VFP never writes: the eight
bytes of `'T'` — Julian day and milliseconds since midnight — with the milliseconds kept where `'T'`
keeps whole seconds. ADR-32 put it out of scope because no corpus case could gate it and the decoder
was not ready. Going through `DIVERGENCES.md` the user decided a separate type deserves full support.
Investigating it found that the port's expression engine already knew the type
(`TimestampWithMilliseconds`, its comparison rows) but keyed it through the `'T'` transform, which
rounds the milliseconds away.

**Decision.** `'7'` is admitted on `version >= 0x30` with `'T'`'s rules (D4OPEN.C:2595-2632): blanks
to zeros, reads through the same public API as `'T'` — a `DateTime`, its milliseconds included —
loads into an expression by its own row (`E4FIELD_DTTIME_MILLI`) as `TimestampWithMilliseconds`, and
keys by `t4dateTimeToFoxMilli`: the milliseconds kept, the `flags4dateTime` decrement looked up by the
truncated second (i4conv.c:2292-2364). The public API grows no type. Gated by corpus case `DTMILLI`:
300 moments, every one of its 600 stored keys rebuilt byte for byte from its record.

**Consequence.** The reference compiles the millisecond branch on Windows; under `S4DATA_ALIGN` or
`S4BYTE_SWAP` it drops the milliseconds instead. The corpus is the Windows build's, and so is the port.

**Rejected — reading the field as `'T'`.** The value would lose its milliseconds and a tag over it
would be keyed differently from the stored keys, which a seek or a cursor landing would miss.

## ADR-76 — CodeBase's `'W'` and `'O'` UTF-16 fields are read, keyed and sought; `'W'` on `0x32` is VFP 9's Blob · accepted

**Date.** 2026-11-12. Decided by the user during step 013, sub-step 7a-5.

**Context.** CodeBase has two UTF-16 field types (d4defs.h:2795-2808): `r5wstr` `'W'`, the code units
at the field's width, and `r5wstrLen` `'O'`, the same followed by a `u16` count of characters that
nothing in the reference reads back. The port refused both as types it does not read. The user wanted
Unicode data storable and searchable. VFP 9 also writes `'W'`, meaning a Blob — a reference into the
memo file — on a `0x32` table; the reference reads every `'W'` as a wide string whatever the version
(D4OPEN.C:2555), so it would misread a VFP 9 Blob.

**Decision.**

1. `'W'` and `'O'` are read on every version the reference reads them on, except **`'W'` on a `0x32`
   table, which is refused as a Blob**. `'O'` is not a VFP type and is read on `0x32` too.
2. `GetString` returns the stored code units — an `'O'` field less its count — **unchanged**. A shorter
   assignment leaves the rest as CodeBase blanks it, `00 20` per pair (F4FIELD.C:92-108), which is
   U+2000 to a little-endian reader, not a space; it is returned as a `'C'` field's blanks are, and the
   documentation says what it is. The blank record writes the same pairs.
3. An expression loads either by its own row (`E4FIELD_WSTR`, `E4FIELD_WSTR_LEN`), `'O'` at its width
   less two (e4parse.c:397-418). Only the bare field and `STR()` of one (ADR-77) are evaluated;
   concatenation, `ASCEND` and `DESCEND` over a wide value are refused because the corpus does not
   witness them, and the reference has no row that compares one.
4. A machine-collated tag over either keys by swapping each code unit (`t4unicodeToMachine`,
   i4conv.c:588-602), pad NUL. Under any other collation the keys come from CodeBase's Unicode weight
   tables, which stay deferred: such a tag is refused when selected.
5. `Seek(string)` and the other text seeks on a wide tag take the text as UTF-16, swapped the same way;
   a whole-key seek pads with U+2000, so a record is found by the text that was assigned.
6. Reading a wide field as a number is refused. The reference refuses only to assign one
   (F4DOUBLE.C:119-140) and reads one as though its UTF-16 bytes were ASCII digits, which answers
   nothing.

Gated by corpus case `WSTR`: the stored bytes, all 104 keys of four tags rebuilt byte for byte, the
key-level seeks, a seek and a step from every record, and the expression dump's shapes and values.

**Rejected — trimming U+2000 in `GetString`.** It would also take a real U+2000 off the end of a value,
and it is an interpretation the C library does not make.

## ADR-77 — `STR()` of a wide field narrows by the table's code page, reproducing Windows' best-fit · accepted

**Date.** 2026-11-12. Decided by the user during step 013, sub-step 7a-5.

**Context.** The reference turns a `'W'` field into text with `WideCharToMultiByte(CP_ACP, 0, …)`
(e4functi.c:2694-2716): the **host's** ANSI code page, Windows' best-fit mapping, a question mark for
the rest, one byte per code unit over half the field's width. It is the only way a filter can compare a
wide field, since no row compares one directly. A sweep of the BMP comparing that call with .NET's
code-page encodings found them in agreement everywhere except 0 to 33 code points per single-byte code
page, all in General Punctuation and nearby (U+2000-U+2044, U+20A4, U+2236), which Windows best-fits
and .NET turns into `?`. On cp1251 the list includes U+2000 — the blank of every wide field.

**Decision.** `STR(<W field>)` narrows by the **table's** code page — the one its text is read in —
through .NET's encoding with its default best-fit, plus a generated supplement holding the code points
Windows best-fits and .NET does not (`WindowsBestFitSupplement`, written by
`test-files-generator/bestfit/` from Windows itself). One byte per code unit; each half of a surrogate
pair is a question mark, as Windows gives. A multi-byte code page is refused. `STR(K_W, n)` is the
reference's too — the width folds as a number's would and the operand then picks the wide row — and a
width past the field's characters is refused, since the reference would read the bytes after the field.
`STR()` of an `'O'` field fails its parameter type in both.

**Consequence.** On a Windows host whose ANSI code page is the table's, the port and the reference
agree, which the corpus witnesses: `WSTR` is cp1251 and was generated where the ANSI code page is 1251,
and its case refuses to run anywhere else. On any other host the reference's answer depends on the
machine and the port's does not. The supplement assumes .NET's tables; a test checks that every entry
is still one .NET maps to `?`.

**Rejected — the host's code page, as the reference.** A key built from it would change with the
machine that reads the index. **Rejected — refusing `STR(W)`.** It is the only comparison a filter can
make over a wide field.

## ADR-78 — A `'T'` key follows Visual FoxPro's conversion; the reference's bitmap is kept for `'7'` alone · accepted

**Date.** 2026-11-14. Decided by the user during step 013, sub-step 7a-7.

**Context.** The reference keys a datetime as `day + seconds / 86400` nudged down one unit in its
last byte wherever an 86 400-bit table says so (`t4dateTimeToFox`, i4conv.c:2209-2287), and its own
comment calls FoxPro's conversion undeciphered. The port copied the table and matched every key the
reference wrote, which proves the copy and nothing about Visual FoxPro. The VFP oracle (ADR-44, case
`VFPTIME`) asked VFP 9 itself: every second of 2000-01-01 and every 37th second of six days across
the three binades of the Julian day, 100 422 keys. **5 349 disagreed**, each by one unit in the last
byte, in both directions: none on 2000-01-01, 7 and 3 of 2 337 on 1900-01-01 and 2026-11-14, about
half below 2²¹ and above 2²². Testing candidate formulas against every key found the one that
reproduces all of them — `fl(fl(day × 86400 + s) × fl(1/86400))`, the moment in seconds times the
rounded reciprocal — and it also reproduces all 256 of the reference's own `CDXTIME` keys. The
reciprocal's error grows with the day, so the bitmap, which depends on the second alone, is the
formula sampled around 2000 (`KEY-COLLATION.md` §2.8).

**Decision.** A `'T'` key is computed by Visual FoxPro's formula and does not consult the bitmap.
The CodeBase `'7'` type keeps the reference's transform, bitmap included: Visual FoxPro has no such
type, so its key is whatever CodeBase writes (ADR-75).

**Consequence.** Every key Visual FoxPro writes, on every day, is rebuilt; a seek by value into a
VFP-written tag finds what VFP would. Against an index the reference wrote, the port differs only on
the seconds where the reference itself differs from VFP — none in the corpus — and there a seek
misses exactly as VFP's own would. The future writer (`WRITE`) inherits the formula, so what it writes
is what VFP writes. `KEY-COLLATION.md` §9 item 1 is closed.

**Rejected — the bitmap, as the reference.** It is right near 2000 and wrong by one unit elsewhere,
and a key one unit off is a seek that misses a record that is there: the wrong-record-set failure in
its plainest form, against the engine this library exists to be compatible with.
**Rejected — both, trying the other key on a miss.** Two keys for one value is a contract no caller
can reason about, and it would still write one of them.

## ADR-79 — `GetDateTime` reads a `'T'` field to the second · accepted

**Date.** 2026-11-14. Decided by the user during step 013, sub-step 7a-7.

**Context.** Visual FoxPro computes a datetime as a double of days and truncates it into the field's
milliseconds, so `DTOT(d) + n` lands as `n·1000 − 1` about half the time — 43 136 of `VFPTIME`'s
86 400 seconds of 2000-01-01. It shows each as the second it means, and so do the reference's text
form (F4FIELD.C:1868-1873) and every key, which round half up. `GetDateTime` returned the stored
count, so 10:00:00 written by VFP read as 09:59:59.999.

**Decision.** `GetDateTime` rounds a `'T'` field's milliseconds half up to the whole second. The
CodeBase `'7'` type keeps its milliseconds, which are its reason to exist (ADR-75).

**Consequence.** A `'T'` value reads as VFP shows it, and agrees with the key and the text a tag and
an expression build from it. A `'T'` field the reference wrote with a fraction — its own API can
store one — loses the fraction on reading, as it already did in every key and every rendering.

**Rejected — the stored count.** It is an artifact of VFP's arithmetic that no other path of either
engine treats as meaningful.

## ADR-80 — `Seek(decimal)` and `Seek(DateTime)`: a `T` moment rounds to the second, anything finer than a tag holds is refused · accepted

**Date.** 2026-11-14. Step 013, sub-step 7a-8; the overloads at the user's call, the rules below
proposed with them.

**Context.** ADR-58 left currency and datetime tags without a seek by value, to be added when a caller
needed one. Each new overload has to say what happens to a value finer than the tag's keys: a
`decimal` can carry more than a currency's four decimals, a `DateTime` carries ticks below the
second a `T` field holds and below the millisecond a `'7'` field holds.

**Decision.** `Seek`, `SeekAtOrAfter` and `SeekAtOrBefore` take a `decimal` on a currency tag and a
`DateTime` on a datetime tag, exact type as ADR-58 — not on numeric or date tags. The value goes
through the keys' own transform. A **`T`** moment is rounded half up to the second, because that is
the field's own domain: its key, its text and `GetDateTime` already round it (ADR-78, ADR-79). A
**currency with a fifth decimal** and a **`'7'` moment finer than a millisecond** are refused with
`CodeBaseException` (`Info`), before the search buffer is written, so the cursor and a running search
survive. `DateTime.Kind` is not looked at: a field holds wall-clock time with no zone.

**Consequence.** Every currency and datetime key in the corpus is reached by its record's own value,
including all 100 422 of `VFPTIME`. A caller seeking `DateTime.Now` in a `T` tag finds the second it
falls in; in a `'7'` tag it is told to truncate first.

**Rejected — rounding a currency or a `'7'` moment silently.** The key transform would cut the value,
and a positional seek would then report `Found` for a value no key equals. **Rejected — refusing a `T`
moment with milliseconds.** Every other path treats it as the second it rounds to, so a refusal would
make the seek the one place that disagrees, and `DateTime.Now` unusable.

## ADR-81 — `MOD` by zero and `SQRT` of a negative raise as Visual FoxPro does, and an expression evaluates only what VFP evaluates · accepted

**Date.** 2026-11-15. Step 013, sub-step 7a-9. Raising decided by the user on 2026-11-14; the
mechanism and the exception on 2026-11-15.

**Context.** Step 010 made `MOD` by zero and `SQRT` of a negative answer 0 and recorded, unwitnessed,
that VFP raises. `vfpband.prg` witnessed it (`VFPBAND.vfp.dump.txt`): error 1307 for any zero
divisor, error 61 for anything below zero, `SQRT(-0)` is 0. It also witnessed that VFP is **lazy**:
`IIF` evaluates only the branch it chose, `AND`/`OR` stop at the first operand that decides, left to
right, and `COUNT FOR K >= 0 AND SQRT(K) > 1` counts where `COUNT FOR SQRT(K) > 1` raises. The port's
evaluator walked the postfix array, computing every operand, and `ResidualFilter` checked a
conjunction's terms right to left — so the guards VFP users write would have raised. Neither
CodeBase function exists in CodeBase, so the reference has no error code for either.

**Decision.** `MOD` raises on a divisor that is zero and present; `SQRT` on an operand below zero and
present. The exception is a new public `ExpressionEvaluationException : CodeBaseException`, `Code` a
new `ErrorCode.Result` (−950, the reference's `e4result`, d4defs.h:2046), with a `VisualFoxProError`
property carrying 1307 or 61 and VFP's message. The evaluator **walks the tree**: `IIF` evaluates its
condition and then the chosen branch, `.AND.`/`.OR.` evaluate left to right and stop at the first
operand that decides under the rule they already applied; every other node evaluates all its
operands, left to right. `ResidualFilter` checks a conjunction's terms in written order.

**Consequence.** Every expression that does not raise answers exactly as before — the whole golden
suite is unchanged, and a `PERF10K` residual query costs the same (3.71–3.78 ms median, both). **The
port raises only where a VFP scan of the same filter would:** candidates satisfy every term a tag
answered, and the residual then evaluates the rest left to right, stopping at the first false, so
every (record, term) pair it evaluates a scan evaluates too. The converse is deliberately not so — a
tag can answer the guard and the raising term is never reached, as with VFP's Rushmore. A raise
surfaces from `Query`'s movement and `Count`, and from a tag's synchronisation only on a file VFP could
not have written (`INDEX ON` an expression that raises leaves no tag).

**Rejected — a deferred error value** that raises only on reaching the root: every kernel would have
to forward it, where the walk is one change in one place and evaluates exactly what VFP does.
**Rejected — raising eagerly** in the postfix walk: it turns VFP's guards into errors, a new
divergence. **Rejected — `ErrorCode.Overflow`** (`e4overflow`, "overflow while evaluating"): in this
port it already means the parse stack.

## ADR-82 — a null operand makes each of the functions Visual FoxPro adds answer null · accepted

**Date.** 2026-11-15. Step 013, sub-step 7a-9; the user's call, on a finding of its design.

**Context.** The thirteen functions of ADR-43 dropped a null operand's marking, so `ABS(K_NNUM) = 0`
held on a null record — read as zero — where VFP answers `.NULL.` and leaves the record out: a wrong
record set. `vfpband.prg` witnessed VFP's rule for every function and every argument position, and
`VFPBAND.CDX` holds the keys VFP writes for those nulls; the port rebuilt 24 of them wrong.

**Decision.** For every row of the VFP band, an absent operand makes the answer absent, zero or blank
of the function's type beneath, as the reference's own arithmetic does (e4functi.c:331-340). The one
witnessed exception: `MOD` tests its divisor first, so a present zero divisor raises (ADR-81) even
over an absent dividend.

**Consequence.** `VFPBAND`'s every key rebuilds from its record; a filter over one of these functions
leaves a null record out as VFP does. `PROPER`, joining the band in 7a-10, gets the rule with it.

## ADR-83 — `PROPER`: a word begins after white space only, told by the character on the table's code page · accepted

**Date.** 2026-11-15. Step 013, sub-step 7a-10; adding `PROPER` was the user's call of 2026-11-14.

**Context.** Visual FoxPro's `PROPER` upper-cases each word's first letter and lowers the rest; the
port refused it, so a VFP tag over it could not be used. What VFP takes for a word is not
documented. `vfpprop.prg` asked it (`VFPPROP.DBF` + `.CDX`, 292 values, every byte between two
letters): on its host's code page, 1251, **exactly `0x09`–`0x0D`, `0x20` and `0xA0` begin a word**,
and nothing else does — not an apostrophe, a hyphen, a full stop, a digit, a bracket or a zero byte
(`O'neil`, `Mary-jane`, `1st Place`, `Mcdonald`). Every other character is lowered by the code page.
VFP decides by the **byte**, through the **host's** code page, as it cases.

**Decision.** `PROPER` is a row of the VFP band, at the operand's width. A character begins a word
when it is the first, or the character before it is one of **U+0009–U+000D, U+0020, U+00A0** —
decoded through the **table's** code page, as ADR-65 already cases through it. The ASCII map, for an
unmarked table with no host encoding, has the six ASCII ones. ADR-82's null rule applies.

**Consequence.** All 292 of `VFPPROP`'s keys rebuild, and `VFPFUNC`'s `T_PROPER` is compared with
the other sixteen tags. On a code page other than the host's, the port and VFP can disagree about a
byte that is white space in one and a letter in the other (`0xA0` is `á` in cp437) — the same
disagreement ADR-65 accepted for casing, and for the same reason: the answer must not depend on the
machine.

**Rejected — .NET's `char.IsWhiteSpace`:** it takes in U+0085 and the U+2000 spaces, which VFP's
witness does not, and would tie the rule to a .NET table instead of the oracle. **Rejected — the
host's code page:** ADR-65.

## ADR-84 — CodeBase's `CBnnnnn` collations are read and sought, weighed by their ordinal; `CB00004` is refused · accepted

**Date.** 2026-11-15. Step 013, sub-step 7a-11; support and the refusal decided by the user on
2026-11-14 (`DIVERGENCES.md` §1).

**Context.** A tag header's collation name can be `CB` and five digits, CodeBase's own collations
(i4init.c:407-416), which the port refused at open. The digits are the `Collate4name` ordinal: 1
machine, 2/3/7 GENERAL cp1252/cp437/cp850 by name, 4 the collation read from three DBF tables on the
user's disk, 5/6 Croatian cp1250 (case-sensitive / not), 8 Avaya cp1252, 9/10 Spanish cp1252/cp850.
Four of them (5, 6, 9, 10) are **simple** one-for-one mappings (`t4convertSimpleChar`): the key is
the field's width, trailing blanks weighed, no tails, and a weight of 255 or below 16 is an ordinary
weight. CodeBase writes them for `sort4croatian`, `sort4croatianUpper`, `sort4spanish`, and for any
collation asked for by name that is not the table's GENERAL.

**Decision.** The port reads all but 4. **The weights follow the ordinal, not the table's code
page** — a `CB00009` tag is weighed with the cp1252 Spanish table on any table, because that is what
its keys hold; only `GENERAL` is chosen by the code page. The five tables are copied verbatim from
`COLL4ARR.C`, extracted by script. A simple collation is keyed one for one and sought by its prefix
translated as it stands, with neither GENERAL's tail suppression nor its scan for where the heads end
(D4SEEK.C:104-140). `CB00001` reads as machine order. `CB00004` is refused with `NotSupported`,
naming the disk tables; any other number, as the reference, with `Index`. No Unicode key under these
collations yet (7a-12). The query optimizer refuses them as it refuses every collated tag (ADR-54).

**Consequence.** Gated by the C generator's case `CBCOLL` — three tables, every byte 1–255 alone
under every ordinal but 1 and 4 — whose every key rebuilds and is found by its value and by a prefix.
A user who built `CB00004` tables can no longer open such an index here; they could not have with any
other reader either.

**Rejected — weighing a named collation by the table's code page,** as GENERAL is: it is not what the
reference does, and its keys would not rebuild. **Rejected — reading the disk tables:** the format is
understood (u4util.c:2570-2700), but nothing ships them, so nothing could gate a reader.

## ADR-85 — Collated Unicode keys are read and sought as the reference keys them; a prefix is sought by its heads · accepted

**Date.** 2026-11-15. Step 013, sub-step 7a-12; support decided by the user on 2026-11-14.

**Context.** A tag over CodeBase's `'W'` or `'O'` field can carry a collation; the port refused it
(ADR-76 read machine order only). The reference keys it (i4init.c:621-666) for the head-and-tail
collations only — a simple one over Unicode is "not implemented yet" and refused at open. Its table
(`collate4setupUnicodeFromChar`) gives code units 0–255 the byte table's entry **of the same number**,
whatever character that byte is in the code page, and every unit from 256 up its own value with no
tail; so U+009C expands to OE in cp1252 while the real œ, U+0153, does not. The transform
(`t4convertSubSortCompressUnicode`) writes 16-bit big-endian heads, then tails as `00 tt`, at twice
the value's bytes, dropping only trailing **U+0020** — the U+2000 CodeBase blanks a wide field with
is weighed. Seeking a shorter value goes through the partial-seek tail (D4SEEK.C:104-140), which ends
the heads at the first byte below 16; every Unicode head begins with a zero byte, so the reference
searches **zero bytes** and lands on the tag's first key.

**Decision.** The port keys such a tag as the reference does, from the byte tables it already has —
no 65 536-entry table is built — and refuses the simple collations as the reference does. A whole
value is sought padded with U+2000 to the field's width, as it is stored. **A prefix is sought by the
heads of its code units, without tails** — the meaningful prefix of every key that begins with those
characters — not by the reference's zero-length search.

**Consequence.** Gated by the C generator's case `WGEN` (cp1252; GENERAL, Avaya and GENERAL cp850 by
name over `W` and `O`; every unit 1–255 alone): every key rebuilds, and every record is found by its
assigned text and by a two-character prefix. `SeekPrefix` on such a tag answers what the caller
asked, where CodeBase's `d4seek` of a short value lands on the first key. A descending collated wide
tag is unwitnessed: the reference crashes dumping one (`case-wgen.cpp`), and the port reads it by the
same rules as any descending tag.

**Rejected — replicating the zero-length prefix search:** it answers nothing a caller could mean.
**Rejected — building the reference's 65 536-entry table:** it is the byte table plus the identity,
and computing it costs nothing.

## ADR-86 — GENERAL means Visual FoxPro's weights, recovered from VFP's own keys on every code page VFP has it on · accepted

**Date.** 2026-11-15. Step 013, sub-step 7a-13; trying it decided by the user on 2026-11-14, cp850 on
2026-11-15.

**Context.** CodeBase carries GENERAL's weights for cp1252, cp437 and cp850, refuses GENERAL on cp1250
and matches no branch on any other code page (i4init.c:378-405); the port refused all but the three.
A new oracle script, `vfpgen.prg`, ran Visual FoxPro 9 under each code page the port knows (through a
`config.fpw` `CODEPAGE=`) and wrote every byte alone, every byte beside two partners, and runs of
twelve, under one GENERAL tag. VFP has GENERAL on **thirteen**: 437, 620, 850, 852, 857, 861, 865,
895, 1250, 1252, 1254, 10000, 10029; on 737, 866, 874, 1251, 1253, 10006 and 10007 it refuses one
(error 1915), and 1255 and 1256 it would not run under. The key is CodeBase's layout. On cp1252 and
cp437 CodeBase's tables rebuild every key VFP wrote. On **cp850 they do not**: CodeBase's table keys
thorn (0xE7, 0xE8) as the head of T and a tail numbered as H's head, its expansion list having no TH,
where VFP expands thorn to the two heads T and H.

**Decision.** `GENERAL` is Visual FoxPro's name and means VFP's weights. On cp1252 and cp437 those are
CodeBase's tables; on the other eleven, cp850 included, tables **recovered from VFP's keys**: a byte's
heads and tails read from its pair with a partner — a byte whose own key shows a nonzero tail, the only
way to tell a tail of zero from none — and an expansion expressed as the pair of bytes it weighs as,
which puts every table in CodeBase's two-table form and through the transform the port already has.
`CB00007`, CodeBase's own name for GENERAL cp850, keeps CodeBase's table. The tables are generated by
the recovery, not typed, and the golden suite holds them equal to a fresh recovery from the corpus.

**Consequence.** Every key of every `VFPG` table rebuilds, thirteen code pages. A GENERAL index on
cp1250 opens, which CodeBase refuses. **A GENERAL index on cp850 that CodeBase wrote** keys thorn
otherwise, so a seek for a value with thorn in it can miss there; one VFP wrote is read exactly. VFP's
named collations (RUSSIAN, GREEK, CZECH and the rest) are not tried; GENERAL on the code pages VFP has
none on stays refused.

**Rejected — CodeBase's cp850 table for GENERAL:** the compatibility target is VFP, and VFP's keys do
not rebuild through it (the user's call, as ADR-78 for the `T` key). **Rejected — a richer table form
for recovered weights:** every expansion found is two ordinary letters' weights, so CodeBase's form
holds them all.

## ADR-87 — Visual FoxPro's named collations are recovered one at a time; RUSSIAN first · accepted

**Date.** 2026-11-15. Step 013, sub-step 7a-15; the user's call, after 7a-13 left the named
collations untried.

**Context.** Besides GENERAL, VFP has named collations (RUSSIAN, GREEK, CZECH, POLISH, …), each on
its own code pages, and writes the name in the tag header where GENERAL's goes. CodeBase refuses every
one at open. The obstacle 7a-13's method has is a **contraction** — two letters weighed as one, Czech
`ch`, Hungarian `cs` — which no single byte or byte-with-partner shows and CodeBase's table form cannot
hold. `vfpgen.prg` therefore gained the collation's name and an every-letter-beside-every-letter block.
RUSSIAN, on cp1251 and cp866: the same key layout as GENERAL; case folded; `Ё` a head of its own after
`Е`; no expansions; tails only on cp1251's `Ґ`/`ґ`; and **no contraction** — all 21 316 letter pairs on
cp1251 and 15 376 on cp866 rebuilt from the letters' own weights.

**Decision.** RUSSIAN is read on cp1251 and cp866, its weights recovered from VFP's keys into
CodeBase's form, a head-and-tail collation like GENERAL. Where a page has no nonzero tail at all
(cp866) the recovery needs no partner, a tail of zero and none keying alike. The corpus keeps the
small tables — every byte alone, beside partners, the runs — and not the letter pairs, whose 800 KB
proved one negative once; the result stands in this record and in `vfp/README.md`. A wide tag under
RUSSIAN is refused: VFP has no wide field to have keyed one with. Every other named collation stays
refused, by name, until recovered the same way.

**Consequence.** An index VFP built under RUSSIAN opens and is sought. A named collation that does
contract needs the transform extended before it can follow; the pairs block is how to find out.

**Rejected — keeping the letter pairs in the corpus:** they gate nothing the port implements while
there are no contractions, at forty times the size.

## ADR-88 — Every Visual FoxPro named collation is read; what CodeBase's table form cannot hold goes into weighed sequences · accepted

**Date.** 2026-11-15. Step 013, sub-step 7a-15, extended at the user's call. Supersedes ADR-87's "one
at a time"; its method stands.

**Context.** `vfpcoll.prg` asked VFP 9 for each of its fifteen collation names under every code page
the oracle runs: VFP builds a named collation on **51** (collation, code page) pairs and refuses the
rest. A first pass over the 49 not yet done, with every letter beside every letter, found two kinds of
weighing CodeBase's form — one head and one tail a byte, or an expansion into two other bytes — cannot
hold:

- **Contractions**, two or three bytes keyed as one head with one tail: CZECH and SLOVAK `CH`; SPANISH
  `CH` and `LL`; NORDAN `AA`; HUNGARY `CS DZ GY LY NY SZ TY ZS` and `DZS`, in every mix of case.
  Matched longest first, left to right: `CCS` keys as C then CS, `DDZS` as D then DZS. Every other
  letter pair of every other pair rebuilt from its letters.
- **Expansions no two characters spell**: SWEFIN's `Æ`/`æ` keys as A's and E's heads with one tail
  where A and E carry one each; DUTCH's `ÿ` on cp10000 as I and J with two tails where I has one and J none;
  UNIQWT's `ß` on cp850 as a head no byte has, twice.

UNIQWT has no tail anywhere; RUSSIAN on cp10007 has one tail-bearing byte.

**Decision.** All 51 pairs are read, each with weights recovered from VFP's keys, as RUSSIAN's were.
Beside the table and its expansions a named collation has **weighed sequences**: one to three bytes
keyed as up to two given heads and two given tails, eight bytes an entry (the length, three bytes, two
heads, two tails, `0xFF` for none). A contraction is two or three bytes with one head; an expansion no
pair spells is its one byte, whose table entry is then `0xFF 0xFF`. At each position the longest
sequence that matches is taken before the byte is weighed. CodeBase's form is kept wherever it fits.
The corpus keeps, per pair, every byte alone and beside two partners, the runs, and rows aimed at what
the first pass found (each sequence alone, beside the partners, doubled, and with its first byte
doubled) — about 1 MB for the 49 — not the letter pairs; the negative they proved stands here. The
golden gate finds its oracles from their dumps and counts them, 13 GENERAL and 51 named.

**Consequences.** An index VFP built under any of its collations opens and is sought, on the code pages
VFP builds it on; the rest are refused by name, as VFP refuses them. A partial seek weighs a contraction
it is given whole, so seeking `CH` under CZECH finds what VFP keyed as CH; a seek that ends in `C`
cannot know an `H` follows in the stored key, and finds what keys with C's head — not witnessed
against VFP's own `SEEK`. The first pass looked at letters beside letters only; a contraction with a
non-letter in it would not have shown.

**Rejected — recasting every expansion as explicit weights:** one form instead of two, but it rewrites
the tables CodeBase's arrays are ported verbatim into, for eleven bytes on six pairs that need it.
**Rejected — keeping the letter pairs in the corpus:** some 800 KB a table to prove a negative once.

---

## ADR-89 — Multi-table relations come into v1, and expressions over several tables come with them · accepted

**Date.** 2026-11-24. Decided by the user while step 014 (`EXPR-ALIAS`) was being designed.
**Supersedes [ADR-62](#adr-62).**

**Context.** ADR-62 put expressions over several open tables ahead of relations, as a capability of
their own, so that −510 would become testable and the parser change would not wait for the join
machinery. Designing step 014 found what that left out. The reference's query refuses a filter
naming a table outside its relation tree — `relate4verifyExpression` raises −710 (r4relate.c:4024-4052)
— and the user chose to refuse it the same way. A tag naming another table is refused with −510
(e4parse.c:2383-2387). The expression engine is internal (ADR-51). So without relations nothing a
caller can reach would ever evaluate another table's field: the step would have delivered other
refusal codes in place of today's −210, and code nothing runs.

**Decision.** Multi-table relations — `relate4createSlave` and the navigation and join machinery of
r4relate.c — move from `PORTING-PLAN.md` §2.3 into v1, as the capability `RELATE` (P1), and it absorbs
`EXPR-ALIAS`: resolving an alias among the open tables, reading another table's field from its current
record, the −510 and −710 refusals, and the optimizer's guarantee that a term reading another table's
field never reaches a tag. Its behaviour is first written down as `specs/RELATIONS.md` from the source,
as `QUERY-OPTIMIZER.md` was before step 011, and then cut into steps. Step 014 is abandoned before any
code; its folder keeps a `SUMMARY.md` saying why.

**Carried over from step 014's design, decided by the user the same day:**

- **A query whose filter names a table outside the relation is refused** with −710, as the reference
  refuses it.
- **An alias that two open tables share is refused as ambiguous** where an expression names it. The
  reference's shipping build takes the first table opened (C4CODE.C:2741), so the answer would depend
  on the order of opening; its `E4MISC` build raises, and this library does the same. A table's alias is
  the name it was opened by, without path or extension, blanks replaced by `_` (D4OPEN.C:785-787,
  d4data.c:127-142), and matched without regard to case (u4name.c:1229-1242); changing it
  (`d4aliasSet`) is not in scope until something needs it.

**And a latent risk to close with it.** `SubtreeMatch.SameField` decides that a filter's field is a
tag's field by name, type, width, decimals and offset, without the table, because one table per
expression made the table redundant. Once a field may belong to another table, a field of a second
handle on the same file — or of any table sharing a field's shape — would match the master's tag and
answer from an index for a value it never looked up. The reference checks the owning table
(r4log.c:176-190); so must this library, from the first step that resolves a foreign field.

**Rejected — `EXPR-ALIAS` alone, as ADR-62 planned:** see the context. **Rejected — accepting a query
over an unrelated table, as a divergence in the direction of more:** the user chose to match the
reference.

---

## ADR-90 — A query and a relation move backwards without being asked to allow it · accepted

**Date.** 2026-11-24. Decided by the user while `specs/RELATIONS.md` was being written.

**Context.** The reference refuses `relate4skip` backwards unless `relate4skipEnable` was called:
`e4relate`, E84417 (r4relate.c:4739-4743). `relate4bottom` turns backward skipping on itself, and
re-initialises the relation to do it (r4relate.c:804-808). A sorted relation read backwards without it
is refused the same way (r4relate.c:5341-5348). The reason is the sort engine, which hands out rows only
forward and needs a temporary file to go back (`RELATIONS.md` §9.3). The single-table `Query` ported in
step 011 has moved backwards freely from the start — `Previous`, `Skip(-n)` — and nothing recorded that
as a divergence; writing the relations spec found it.

**Decision.** Backward movement needs no permission, for a single-table query and for a relation alike.
There is no `skipEnable` in the API, and E84417 is never raised. A sorted relation keeps its rows so it
can move both ways (`RELATIONS.md` §12).

**Why.** The refusal guards a limitation of the reference's sort engine, not a meaning. Reproducing it
would make a caller ask for something the library can always give, and would add a mode in which the same
call succeeds or fails.

**Consequence.** A caller who relied on the reference raising E84417 for a backward skip gets a move
instead. `README.md`'s "Differences from CodeBase" says so.

**Rejected — reproducing `relate4skipEnable` and E84417:** see above.

---

## ADR-91 — Positioning a slave selects the relation's tag on it, as the reference does · accepted

**Date.** 2026-11-24. Decided by the user while `specs/RELATIONS.md` was being written.

**Context.** Each lookup of a slave calls `d4tagSelect(slave, dataTag)` (r4relate.c:2942): after its
relation positions it, the slave's selected tag is the relation's tag, or none for a relation by record
number. In Visual FoxPro a relation works through the child's controlling index, so there too the child
is ordered by the relation's index while the relation drives it.

**Decision.** The port reproduces it: positioning a slave selects the relation's tag on that table.

**Why.** It matches both the reference and Visual FoxPro, and a caller who moves a slave's cursor
after a relation positioned it gets the order both engines give.

**Rejected — leaving the slave's selection alone:** a cleaner separation, but an answer neither engine
gives for the same calls.


---

## ADR-92 — A table's alias can be changed, its own name always means itself, the API says parent and child, and a scan child needs a tag · accepted

**Date.** 2026-12-10. Decided by the user while step 015 (`015-relation-tree`) was being designed.

**Context.** ADR-89 refuses an alias that two open tables share wherever an expression names it, and a
table's alias is the stem of the name it was opened by. A self-join needs a second handle on the same
file (`RELATIONS.md` §2.2), so both handles carry the same alias and neither's fields could be named.
And step 011's own-name qualification (`CDXEXPR->K_NUM`) would start failing whenever a second handle
of that file is open. ADR-89 had deferred `d4aliasSet` "until something needs it"; this needs it.
Separately, the reference crashes on a scan relation without a tag (`RELATIONS.md` §11.1), and the
public API needed a vocabulary.

**Decision.**

- **`Table.Alias` can be set** (`d4aliasSet`). An alias already held by another open table of the same
  engine is refused when assigned, as is a name the scanner could never match. The default, the stem,
  may still collide between two handles of one file.
- **A table's own name always means that table** in an expression compiled over it, whatever else is
  open. The ambiguity refusal of ADR-89 applies only among the *other* open tables. (How a name is
  resolved beyond that, including when the own file stem answers, is step 015's design and not this
  decision: own alias, then the other aliases, then the own stem only where no alias matched.)
- **The public API says parent and child**, as Visual FoxPro's `SET RELATION` does. The specs and the
  ADRs keep CodeBase's master and slave.
- **Setting a child's type to scan without a tag is refused** at once, with `ErrorCode.Relate`. The
  reference has no answer to copy, only a null dereference.

**Why.** Renaming is what both CodeBase and Visual FoxPro offer for a self-join, and the
uniqueness-on-assignment rule keeps ADR-89's refusal from ever being the only way out. Own-name-wins
keeps shipped behaviour. A refusal at the setter makes the state that crashes the reference
impossible to write.

**Consequence.** A caller who opens one file twice must rename one handle before naming the other's
fields. `README.md`'s "Differences from CodeBase" lists the uniqueness check and the scan refusal.

**Rejected — ADR-89 literally (ambiguous even for the own name):** it breaks shipped behaviour when a
second handle is open. **Rejected — an alias fixed at open:** a second way to say the same thing, and
the reference's own call is a setter. **Rejected — refusing a tagless scan only when navigating:**
the error would surface far from its cause.

---

## ADR-93 — Positioning children: `Position` and `PositionChildren`, children in the order they were added, and a blank child's children blank too · accepted

**Date.** 2026-12-10. Decided by the user while step 016 (`016-child-positioning`) was being designed.

**Context.** CodeBase positions children from their parent's current record with `relate4doOne`
(one node) and `relate4doAll` (a node and everything below it) (`RELATIONS.md` §4.4). Two things it
does there are observable without any error.

- **`relate4doAll` walks the children in reverse.** It calls `relate4readRest(r, 0)`, whose passes
  use `l4prev` whenever the direction is not 1 (§4.1). Navigation (`top`, `skip`) walks them forward.
  So a child B whose parent expression reads a field of its sibling A is positioned from A's *old*
  record by `relate4doAll`, and from A's new one by navigation.
- **A child left blank does not blank its own children** (§11.5). They are looked up from the blank
  record and may match a record whose key is blank. The authors' own comment calls this undocumented
  (r4relate.c:2773-2781).

**Decision.**

- **The API.** `RelatedTable.Position()` positions one child from its parent's current record
  (`relate4doOne`). `RelationNode.PositionChildren()` positions every table below the node; on the
  `Relation` that is the whole tree (`relate4doAll`). Both return nothing: where a child landed is
  read on its `Table`. A miss under `Blank` leaves the child on a blank record past its end. A miss
  under `Skip` or `Terminate` raises.
- **Children are positioned in the order they were added**, in `PositionChildren` as in navigation.
- **A child left blank leaves its children blank too.** They are put on a blank record past their end
  and not looked up.

**Why.** Two orders for one tree make the same rows depend on which call produced them. A blank row
whose grandchild matched a blank key is data nobody asked for: a wrong record, the thing this library
refuses to return (CLAUDE.md, "a wrong record set is far worse than a slow one").

**Consequence.** Both differ from CodeBase, and only in the cases above. The step's corpus case
witnesses each, and `README.md`'s "Differences from CodeBase" says so.

**Rejected — CodeBase's reverse order, and its blank cascade:** see above. **Rejected — returning a
found-or-blank result:** the child's own state already says it, and a second answer could disagree
with it.

---

## ADR-94 — A relation seeks an `ASCEND`/`DESCEND` tag through its transform, and a negative record number is a miss · accepted

**Date.** 2026-12-10. Decided by the user from step 016's corpus case `RELPOS`, before its sub-step 3.

**Context.** Two answers of the reference, witnessed in `RELPOS.relate.dump.txt`.

- **An `ASCEND`/`DESCEND` tag.** For a tag whose expression is `ASCEND()` or `DESCEND()` of a string,
  `expr4keyConvertIndexStr` copies the parent's value into the seek key unchanged
  (`hasAscendOrDescend`, E4EXPR.C:674), while the tag's keys are complemented. A relation through a
  `DESCEND(CH_TEXT)` tag therefore finds nothing on any parent record (rows r15). ADR-64 already seeks
  such a tag through its transform.
- **A negative record number.** For a relation by record number whose parent expression gives one,
  `d4go` raises `e4parm` (−930) (rows r16.p5, r17.p5). Zero, and a number past the end, are an
  ordinary miss.

**Decision.**

- **The parent's value goes through the tag's transform**, as the tag's own keys did and as `Seek`
  does (ADR-64), so a relation through such a tag finds its record.
- **A negative record number is a miss like zero**, handled by the child's missing-record action.

**Why.** A relation that can never find anything is not a behaviour anyone depends on. A negative
number in a parent's field is data, not a caller's mistake, and the caller cannot avoid it; zero
already shows what such a value means to a relation.

**Consequence.** Rows r15 and r16.p5/r17.p5 are divergence tests. `README.md`'s "Differences from
CodeBase" says so.

**Rejected — CodeBase's raw copy, refusing such a tag, and raising on a negative number:** see above.

---

## ADR-95 — A parent shorter than an `ASCEND`/`DESCEND` tag's field is a prefix there, as it is through a plain tag · accepted

**Date.** 2026-12-10. Decided by the user at step 016's close.

**Context.** Through a plain tag, a parent expression shorter than the child's key is sought over its
own length, so it matches as a prefix: a three-character `bet` finds `beta` (`RELPOS` r5, the
reference's answer). ADR-94 seeks a tag over `ASCEND()`/`DESCEND()` of a string through its transform.
As first built, that transform padded a short parent to the field's width before converting it, so the
same `bet` through a `DESCEND()` tag found nothing (`RELPOS` r27). A realistic case: a child kept in
reverse order by `DESCEND(CUSTNAME)` for a Z-to-A listing, related from a parent field that holds a
shorter code or the first letters of the name. The reference cannot answer, since it never finds
anything through such a tag (ADR-94).

**Decision.** A parent value goes through the tag's transform over its own length, unpadded, so a short
parent is a prefix through an `ASCEND`/`DESCEND` tag exactly as it is through a plain one. A parent as
wide as the field keys as before.

**Why.** The same relation should find the same records whichever order the child's tag keeps them in.
The user asked that such a relation find its records.

**Consequence.** Through a `DESCEND()` tag, the first record of a prefix is the first in *that* tag's
order: `bet` finds `betamax` before `beta`. Rows r27 are a divergence test, like r15.

**Rejected — padding the parent to the field's width:** it finds nothing for a short parent, where a
plain tag finds a prefix.

---

## ADR-96 — A relation by record number takes a number: an integer is its record number, and text is refused · accepted

**Date.** 2026-12-10. Decided by the user from a Visual FoxPro probe (`test-files-generator/vfp/vfprelno.prg`,
`net/corpus/vfp/VFPRELNO.vfp.dump.txt`) at step 016's close.

**Context.** A relation without a tag goes to the record number its parent expression gives. CodeBase
reads that number with `expr4double` (E4EXPR.C:147-180):
- a numeric field's text and a character value through `c4atod`, whose body is not in the source
  drop, so what `12abc` gives is unknown;
- a date as its Julian day;
- **an integer, a currency, a logical and a datetime as 0**, so a relation over an `I` field never
  finds a record (`RELPOS` r18).

Visual FoxPro, asked the same:
- refuses a character expression into a table with no index when the relation is set (error 26,
  "Table has no index order set");
- goes to the record an integer names, as it does for a numeric field;
- treats 0, −1 and a number past the end as end of file;
- has `VAL()` read the leading number of text, so `VAL("12abc")` is 12.

**Decision.**

- **The expression must be a number.** `AddChild` without a tag refuses a parent expression whose
  result is not a number — character, date, logical, datetime, wide text — with `ErrorCode.Relate`,
  as Visual FoxPro refuses it. A caller who means the number in a text field writes `VAL(field)`,
  which reads its leading number as Visual FoxPro's does.
- **Every numeric type gives its value:** numeric text, a computed number, an integer, a currency, a
  float. Cut toward zero; out of range is a miss (ADR-94).

**Why.** A relation by record number over an integer field that never finds a record is not a
behaviour anyone wants. Guessing a number out of text, by rules nobody can see, is worse than refusing
it the way Visual FoxPro does.

**Consequence.** These are divergences from CodeBase:
- `RELPOS` r18 (an integer, which CodeBase never finds), r19 and `RELTREE` c21 (a character
  expression without a tag, which CodeBase accepts).

`README.md`'s "Differences from CodeBase" says so.

**Rejected:**
- **CodeBase's reading:** see above.
- **Reading text as `VAL` does:** a silent guess where Visual FoxPro refuses.
