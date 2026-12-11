# CodeBase.NET

A modern, fully-managed **C#/.NET port of the CodeBase database engine** — read and write
Visual FoxPro-compatible `DBF` tables, `CDX` compound indexes, and `FPT` memo files
**byte-for-byte**, with no native dependencies.

> **Status: reading works, writing does not.** Tables, memo files and CDX indexes can be opened and
> read, and a table can be navigated in an index tag's order. Nothing writes yet, and the query
> optimizer — the reason the project exists — is still ahead. See [`STATE.md`](STATE.md).

## What it is

[CodeBase](https://github.com/MPSystemsServices/CodeBase-for-DBF) is a mature C library by Sequiter,
Inc. (~117k lines) implementing the xBase / dBASE family of database files, with full DBF, CDX index
and FPT memo support. Formerly proprietary, it was **released as open source under the LGPL v3 in
2018** and is published at that repository by M-P Systems Services, Inc. under agreement with
Sequiter. This project re-implements the **stand-alone, Visual FoxPro-compatible** subset of that
engine as idiomatic C#, so that .NET applications can work with legacy xBase data — and so that files
written by this library are openable and correctly navigable by Visual FoxPro and by the original C
library, and vice versa.

"Byte-for-byte" is the whole point. Index key ordering and CDX leaf compression must reproduce the
exact stored bytes, not merely an equivalent result. This is a rewrite in the spirit of the
original — **not** a P/Invoke wrapper and **not** a mechanical transliteration of the C.

## Why it exists

Byte-compatibility is the foundation, not the goal. The library's main value is its **bitmap query
optimizer**: Rushmore-style filter decomposition that answers a query by seeking index tags and
combining record-number sets, instead of scanning the table. Everything in the read path exists to
make that possible.

Its correctness rule outranks its speed — a wrong record set is far worse than a slow one, so any
filter term that cannot be proven safe to optimize falls back to scanning, and every case is checked
against a brute-force full scan.

## Scope

**In scope (v1):**
- Stand-alone operation, single-process and multi-user file locking; no client/server.
- Visual FoxPro DBF format (version bytes `0x30`/`0x31`, plus FoxPro 2.x `0x03`/`0xF5`).
- VFP field types (`C N F D L M B I Y T G`, and the `_NullFlags` null bitmap).
- CDX compound indexes, including the bit-packed leaf compression.
- FPT memo files.
- The xBase expression engine needed to create and maintain indexes.
- **The bitmap query optimizer.**
- Byte-range locking, transactions and logging.

**Out of scope:**
- Client/server.
- MDX (dBASE IV) and NTX (Clipper) index formats.
- OLE-DB extension types, reporting, encryption, compression, Palm/CE.

Multi-table joins and DBT memo are possible later; see
[the porting plan](claude/PORTING-PLAN.md) for the full scope and the priority of each capability.

## Differences from CodeBase

Where this library deliberately answers differently from the C library, each with the decision behind
it in [the decision record](claude/ARCHITECTURE-DECISIONS.md):

- **A tag keyed by `DATE()`, `TIME()` or `RECCOUNT()` is refused when selected** (ADR-73). Such a key
  is the clock or the table's size at the moment it was built, so it can never be found again; the C
  library opens the tag and maintains an index that disagrees with itself. The refusal names the
  function. A tag keyed by `RECNO()` is supported — a record's number is the same every time.
- **A tag keyed through the date picture — `DTOC` or `CTOD` in its expression — is refused until
  `CodeBaseEngine.ExpressionOptions` is set** (ADR-42, ADR-74). The index does not record which
  picture built its keys, and two pictures of one length key the same date differently, so the C
  library reads such a tag under whatever picture it was compiled with. Set the options to the
  picture the index was built with — `ExpressionOptions.CodeBase` for the C library's default build —
  and the tag is used.
- **A table whose records CodeBase compressed is refused when opened** (ADR-56). That is CodeBase's
  whole-table compression — `d4compress`, or a table created with compressed data — which Visual
  FoxPro cannot read either, and which even CodeBase opens read-only. Copy it to an uncompressed
  table with CodeBase first. Compressed memo entries in an ordinary table are read (ADR-55).
- **`STR()` of a `W` field narrows by the table's code page, not the machine's** (ADR-77). CodeBase
  converts the UTF-16 text with Windows' ANSI code page, so its answer — and every key built from it —
  depends on the computer. This library uses the code page the table's text is in and reproduces
  Windows' best-fit mapping, so the two agree on a Windows machine whose ANSI code page is the table's.
- **A tag collated `CB00004` is refused when the index is opened** (ADR-84). That is the collation
  CodeBase reads from three tables (`coll4inf`, `collate4`, `compres4`) on its user's own disk; no
  index carries them. CodeBase's other collations — Croatian, Spanish, Avaya, and GENERAL by name,
  `CB00002` to `CB00010` — are read and sought.
- **A `GENERAL` index is weighed as Visual FoxPro weighs it** (ADR-86), on every code page VFP has
  GENERAL on — 437, 620, 850, 852, 857, 861, 865, 895, 1250, 1252, 1254, 10000 and 10029. CodeBase
  has it on three of them and refuses cp1250. On **cp850** the two disagree about thorn (`þ`, `Þ`),
  which VFP expands to TH: a `GENERAL` cp850 index that CodeBase wrote can miss a seek for a value
  with thorn in it.
- **Visual FoxPro's named collations are read** — CZECH, DUTCH, GERMAN, GREEK, HUNGARY, ICELAND,
  NORDAN, POLISH, RUSSIAN, SLOVAK, SPANISH, SWEFIN, TURKISH, UNIQWT — on each code page VFP builds
  them on (ADR-87, ADR-88), contractions such as Czech CH and Hungarian DZS included. CodeBase refuses
  every one. A name on a code page VFP itself refuses is refused here too.
- **`SeekPrefix` on a collated `W` or `O` tag finds what begins with the prefix** (ADR-85). CodeBase,
  given a value shorter than the key, searches zero bytes and lands on the tag's first key. Whole
  values, and every key, are CodeBase's.
- **A `W` field on a Visual FoxPro 9 table (`0x32`) is refused** (ADR-76). There it is VFP 9's Blob;
  CodeBase reads it as its own UTF-16 string and gets it wrong. Elsewhere `W` and `O` are read, and
  their unassigned tail is U+2000, which is what CodeBase writes there — not a space.
- **A query returns exactly the records a full scan of its filter returns** (ADR-53, ADR-59). CodeBase's
  optimizer gets two kinds of filter wrong, and this library copies neither. One is a range whose
  constant is written first, inside a larger expression: `K_INT > 0 .AND. 4 > K_NUM` returns records
  disjoint from CodeBase's own scan. The other is any filter it answers through a collated tag
  (`GENERAL` or another sort sequence), whose keys are not in the byte order a filter compares in.
  Here a collated tag never answers a query; its term is checked record by record — the same records,
  more slowly. Filtered and unique tags, negations and an `.OR.` with a side no tag answers are
  scanned, as in CodeBase; integer, currency and datetime tags, which CodeBase never uses, are used
  once `CodeBaseEngine.QueryTagScope` is `AllSeekable`.
- **A null does not carry from one record to the next** (ADR-61). CodeBase leaves a computed term
  marked null after the first record where it was, so `.NOT.(QTY = 0)` is false on every record after
  the first null `QTY`. Here each record is evaluated as though the expression were compiled for it
  alone.
- **A query moves backwards without being asked to allow it** (ADR-90). CodeBase refuses
  `relate4skip` backwards unless `relate4skipEnable` was called (`relate4bottom` calls it); `Previous`
  and `Skip(-n)` here always move.
- **An alias that two other open tables answer to is refused** where an expression names it (ADR-89).
  CodeBase takes whichever of the two was opened first, so the same expression reads a different table
  depending on the order of opening. Two handles of one file both start with the file's name as their
  alias; give one of them another with `Table.Alias`.
- **A table's own name always means that table, and a new alias must be free** (ADR-92). In an
  expression over a table, its own alias — or its file's name, where no open table has that as its
  alias — names its own fields, whatever else is open. Setting `Table.Alias` to a name another open
  table of the engine has, in any case, or to anything but 1 to 32 letters, digits and underscores, is
  refused; CodeBase's `d4aliasSet` accepts either.
- **A relation by record number cannot be made a scan** (ADR-92). Setting `RelatedTable.Type` to
  `Scan` on a child with no tag is refused at once; CodeBase accepts it and then dereferences a null
  pointer when the relation moves.
- **`PositionChildren` positions children in the order they were added** (ADR-93). CodeBase's
  `relate4doAll` walks them in reverse, though its navigation walks them forward, so a child whose
  parent expression reads an earlier sibling's field was positioned from that sibling's old record.
- **A child left blank leaves its children blank** (ADR-93). CodeBase seeks them by the blank record's
  keys, so a grandchild of a child with no match could land on a record whose key is blank.
- **A relation through a tag over `ASCEND()` or `DESCEND()` of a string finds its record** (ADR-94).
  CodeBase seeks such a tag with the parent's value unconverted, so it never finds anything; here the
  value goes through the tag's transform, as `Seek` does, over its own length, so a parent shorter
  than the field is a prefix there as through a plain tag (ADR-95).
- **A negative record number from a parent is a miss** (ADR-94), handled by the child's
  missing-record action like zero. CodeBase raises `e4parm` there.
- **A relation by record number takes a number** (ADR-96), as in Visual FoxPro. An integer, a currency
  or any other number is the record number, where CodeBase reads an integer as zero and never finds a
  record; a character, date or logical expression is refused when the child is added, where CodeBase
  reads text by rules its source does not show. `VAL(field)` relates by the number a text field holds.
- **A query's `Bottom` that finds nothing sets `Eof`, in every path** (ADR-69). CodeBase returns end of
  file there too, but in two of its three paths leaves `relate4eof` false.
- **Visual FoxPro's functions are understood** (ADR-43) — `ABS`, `ROUND`, `MOD`, `SQRT`, `LOWER`, `AT`,
  `PROPER` and the rest — in filters and in tags Visual FoxPro wrote. CodeBase has none of them and
  refuses such an expression. They behave as in Visual FoxPro: `MOD` by zero and `SQRT` below zero
  raise `ExpressionEvaluationException` (ADR-81), and a null operand gives null (ADR-82).
- **Text is sought only in a character tag** (ADR-58). CodeBase silently converts text into the key
  of a numeric tag, and which text means which number is a question of culture. Here a numeric,
  integer, date, currency or datetime tag is sought by value — `Seek(double)`, `Seek(int)`,
  `Seek(DateOnly)`, `Seek(decimal)`, `Seek(DateTime)` — and `Seek(string)` on it is refused.
- **A `DESCEND` tag is sought by its plain text** (ADR-64). When a tag's whole expression is
  `ASCEND(x)` or `DESCEND(x)` of a string, the value sought goes through the transform its keys did, so
  `Seek("zebra")` finds `zebra`. CodeBase expects the complemented value, and under a collation finds
  nothing at all.
- **`UPPER` and `LOWER` change case by the table's code page**, not the machine's (ADR-65) — see
  [Requirements](#requirements).
- **A filter's string literals are encoded in the table's code page** (ADR-66), as a sought value is,
  so a filter can name any text the table holds; a character the code page cannot hold refuses the
  filter instead of becoming `?` and matching nothing.
- **A date picture with `YYYY` and no `C` writes the whole year** (ADR-71). CodeBase's Swedish and
  Finnish builds ship `YYYY-MM-DD` and write 15 June 1987 as `87YY-06-15`; here it is `1987-06-15`, and
  `CTOD` reads it back.
- **A `T` key is Visual FoxPro's** (ADR-78). CodeBase converts a datetime through a table that is
  VFP's conversion sampled around 2000 and one unit off on some seconds of other days; a seek here
  finds what VFP finds. And `GetDateTime` reads a `T` field to the whole second (ADR-79), since VFP
  stores about half its values a millisecond short of the second it means. CodeBase's own `7` field
  keeps its milliseconds and CodeBase's keys.

Where CodeBase and Visual FoxPro disagree about what an expression means, CodeBase's answer is kept,
because a filter's record set has to agree with the indexes the engine built (ADR-45, ADR-50). `=`
between strings compares as many characters as the shorter operand holds, so `"SM" = NAME` is true for
SMITH, which Visual FoxPro under `SET EXACT OFF` finds false; the same rule makes `"AAAA" > "AAA"` and
`"AAAA" <= "AAA"` both true. And dividing by zero gives zero.

## Requirements

.NET 8 or later. No native dependencies, no NuGet dependencies, and nothing platform-specific in the
library itself.

One thing the host application must do: DBF record text is stored in a legacy code page
(cp437/cp850/cp1252/cp1250), and .NET 8 does not provide those encodings until a provider is
registered. The library reads whatever you registered and never registers one itself, because doing
so would change `Encoding.GetEncoding` for every other component in your process. So if you read text
from a table, reference `System.Text.Encoding.CodePages` and call this once at start-up:

```csharp
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
```

Alternatively, set `CodeBaseEngine.DefaultEncoding` to an encoding you already hold — that covers
tables whose code-page byte is unmarked or unrecognized without any provider at all.

`UPPER` and `LOWER`, in filters and in index expressions, change case by the table's own code page —
the same answer on every machine, which neither CodeBase nor Visual FoxPro gives, since both follow
the host's ANSI code page. An unmarked table changes `a`–`z` only, as CodeBase does, unless you set
`DefaultEncoding`. One consequence: an index another engine built with `UPPER`/`LOWER` over non-ASCII
letters under a different mapping holds keys this library does not compute, and seeks or queries
through that tag can be wrong. Reindex such a tag. It cannot be detected from the file.

## Reading a table in index order

```csharp
using CodeBase.Net;
using CodeBase.Net.Dbf;

using CodeBaseEngine engine = new();
using Table table = engine.OpenTable("customers.dbf");

FieldDefinition name = table.Fields["NAME"];

// The production index opens with the table when its header declares one.
Tag byName = table.Tags["NAME"];

table.SelectTag(byName);

for (GoResult go = table.Top(); go == GoResult.Ok; )
{
    Console.WriteLine(table.GetString(name));

    if (table.Skip(1) != SkipResult.Moved)
        break;
}
```

`SelectTag` makes the tag the cursor's order: `Top`, `Bottom` and `Skip` then move through the index
instead of through record numbers, exactly as `d4tagSelect` does in the C library, and `Go` still means
a record number. Where a caller would rather not change the table's mode, the same walk is available
per call — `GoFirstIndexed(tag)`, `GoNextIndexed(tag)`, `GoLastIndexed(tag)`, `GoPreviousIndexed(tag)` —
and both forms share one cursor per tag, so a walk started with either continues with the other.

## Documentation

- [`FOR-DEVELOPERS.md`](FOR-DEVELOPERS.md) — building, testing, and contributing.
- [`claude/PORTING-PLAN.md`](claude/PORTING-PLAN.md) — scope, architecture, and what gets ported at
  what priority.
- [`claude/specs/`](claude/specs/) — nine source-cited specifications of the on-disk formats and the
  engine's behaviour, written from the original C source. Useful in their own right if you work with
  xBase files.
- [`STATE.md`](STATE.md) — current progress.

## Licence

Licensed under the **GNU General Public License v3** (see [`LICENSE`](LICENSE)).

The original [CodeBase](https://github.com/MPSystemsServices/CodeBase-for-DBF) library by Sequiter,
Inc. is distributed under the GNU Lesser General Public License v3; this port is a derivative work
relicensed under GPL v3 as permitted by the LGPL.
