# Multi-table Relations — CodeBase (S4FOX / Visual FoxPro compatible)

**Scope.** This document specifies how CodeBase relates tables: the `RELATE4` tree a master and its
slaves form, how a slave is positioned when its master moves, the three relation types and the three
actions on a missing match, navigation over the related set (including the scan relation, which is a
join), a query whose filter reads several tables, counting, and sorting. It is written for the
`RELATE` capability (`PORTING-PLAN.md` §5, ADR-89). S4CLIENT, S4SERVER and S4OFF_* branches are
ignored; S4CLIPPER and S4MDX are noted only where the S4FOX path reads differently.

All facts cite `FILE:line` in `original/source`. File names are mixed-case (`r4relate.c`,
`R4RELATE.H`, `r4log.c`, `m4map.c`, `C4CODE.C`); search case-insensitively.

**Build switches.** The reference we test against is built from `test-files-generator/src/cb-config.h`:
S4STAND_ALONE, S4FOX, S4WIN32, E4VBASIC, E4PARM_HIGH. **E4PARM_LOW, E4ANALYZE, E4MISC and E4DEBUG are
not defined** (d4defs.h:1148-1222), so every check under them is compiled out of the reference this
document describes. S4HAS_DESCENDING comes on with S4FOX (d4defs.h:1061-1064).

**This document does not own** the single-table optimizer — the `BITMAP4` tree, `CONST4`, `log4true`'s
trust rule, the ends of a query — which is [`QUERY-OPTIMIZER.md`](QUERY-OPTIMIZER.md); the compiled
expression and its types, which is [`EXPRESSIONS.md`](EXPRESSIONS.md); key bytes and collation, which
is [`KEY-COLLATION.md`](KEY-COLLATION.md); error-code values and `CODE4` defaults, which is
[`API-ERRORS.md`](API-ERRORS.md). What is here is what changes when there is more than one table.

**Verification status** is in §13: which sections were re-read line by line against the source after
they were first written, and which were not.

**Vocabulary.** This document uses CodeBase's *master* and *slave*. The library's public API says
*parent* and *child*, as Visual FoxPro's `SET RELATION` does (ADR-92); the two name the same thing.

---

## 1. The model

### 1.1 `RELATE4` — one node of the tree (R4RELATE.H:103-163)

| Field | Meaning |
|---|---|
| `data` | the table this node positions |
| `master` | the parent node; 0 at the root |
| `relation` | the owning `RELATION4` |
| `masterExpr` | the expression evaluated in the **master's** context to find this node's record (r4relate.c:1334) |
| `dataTag` | the slave's tag the value is sought in; **0 means the value is a record number** (R4RELATE.H:121) |
| `relationType` | `relate4exact` 108, `relate4scan` 109, `relate4approx` 110 (R4RELATE.H:22-35) |
| `errorAction` | `relate4blank` 105, `relate4skipRec` 106, `relate4terminate` 107 |
| `matchLen` | how many key bytes the seek and the scan comparison use (§2.4) |
| `slaves` | a `LIST4` of child nodes; `l4add` appends, so children keep creation order (L4LINK.C:25-30) |
| `relateList` | this node's **direct scan children**, as `RELATE4LIST {link, ptr}` (R4RELATE.H:167-171), built at initialisation by `relate4buildScanList` (r4relate.c:1023-1062) |
| `scanValue`, `scanValueLen` | the key a scan child compares against. **They live on the master** and all of its scan children share them (r4relate.c:2477-2496) |
| `isRead` | the node is positioned for the current master row |
| `set` | an `F4FLAG` bitmap; only the root's is ever filled (§7.5) |
| `sortType`, `preCount*`, `sortTag` | used by sort (§9) and count (§8) |

Internal codes returned between these functions: `relate4filterRecord` 101 (drop this joined row),
`relate4skipped` 104, `relate4sortSkip` 120, `relate4sortDone` 121, `relate4continue` 200.

### 1.2 `RELATION4` — one per tree (R4RELATE.H:184-264)

It **embeds the root** as `relation->relate`; every node reaches it as `&relate->relation->relate`. It
holds the query text (`exprSource`) and its compiled `log`, the sort text (`sortSource`) and sort state,
`bitmapsFreed`, `bitmapDisable`, `fullyMapped`, `isInitialized` (0 means the next top or bottom
rebuilds everything), `skipBackwards`, `currentRelateLevel` (the scan cursor, §6), `retainRelation`,
and the count cache `countOnly`/`countAccurate`/`count`.

### 1.3 The tree

An n-ary tree, root first. `relate4next` walks it in preorder (r4relate.c:3091-3142) and reports the
move: `r4down` 1 to a first child, `r4same` 0 to a sibling, a negative number for climbing up and over,
`r4complete` 2 at the end (d4defs.h:1790-1792). `relate4lookupRelate(root, data)` finds a node by its
table, depth first (r4relate.c:2966-2981).

---

## 2. Building a relation

### 2.1 `relate4init(master)` (r4relate.c:2034-2096)

Allocates a `RELATION4`, initialises the root with `relate4initRelate` (r4relate.c:2106-2144): type
exact, action blank, `data->count = d4recCount`. A null table is `e4data` (E94410). The relation is
added to `c4->relations` and freed with the `CODE4` (C4CODE.C:1929-1936).

### 2.2 `relate4createSlave(master, slave, masterExpr, slaveTag)` (r4relate.c:1271-1379)

1. A null master returns 0 and raises nothing (r4relate.c:1281).
2. **A table already anywhere in the tree, the root included, is refused**: `e4parm` (E84403), returns
   0 (r4relate.c:1307-1312). A self-join therefore needs a second `DATA4` on the same file.
3. `relate4changed(master)` (§2.5).
4. The node is allocated and initialised (exact, blank).
5. `masterExpr` is parsed **against the master's table** with no tag context (`expr4parseLow(master->data,
   masterExpr, 0)`, r4relate.c:1334), so it may name the master's fields and, by alias, any open table's
   (§7.2). A parse failure returns 0 with the parser's error.
6. **With a tag, the two compiled result types must be equal**: `tfile4type(tag) != expr4type(masterExpr)`
   raises `e4relate` (E84404) and returns 0 (r4relate.c:1356-1368). Both are `EXPR4.type` — the tag's
   own expression's type and the master expression's (i4ntag.c:197-204, e4expr.h:330) — so the check is
   on expression result types as `EXPRESSIONS.md` defines them, not on key types: a master `VAL(X)`
   (`r4numDoub`) against a tag over an `N` field (`r4num`) is refused. With no tag nothing is checked.
7. `dataTag` and `master` are set, the node is appended to `master->slaves`, and `relate4matchLen(slave,
   -1)` sets the match length to its maximum (r4relate.c:1372-1376).

The null checks on `slave` and `masterExpr` are under E4PARM_LOW (r4relate.c:1297-1303): off.

### 2.3 Setters and defaults

| Function | Behaviour |
|---|---|
| `relate4type(r, t)` | returns the **old** type; an invalid one is `e4parm` (E84416); `relate4changed` only when the value changes (r4relate.c:6367-6388). The name has no `Set` (R4RELATE.H:353) |
| `relate4errorAction(r, a)` | the same pattern; invalid is `e4parm` (E84407) (r4relate.c:1739-1762) |
| `relate4matchLen(r, n)` | §2.4 |
| `relate4skipEnable(r, flag)` | sets `skipBackwards`; `relate4changed` when it changes (r4relate.c:5023-5043) |
| `relate4querySet(r, text)` | §7.1 |
| `relate4sortSet(r, text)` | §9.1 |
| `relate4sortSetTag(r, tag)` | sets `r->sortTag` — **no redirect to the root and no `relate4changed`**; only the root's is read (r4relate.c:5129, 5755-5763) |
| `relate4retain(r, flag)` | keeps the relation across `relate4doAll` and enables backward skipping (r4relate.c:6392-6424) |

Defaults: type exact (r4relate.c:2114), action blank (r4relate.c:2136), match length at its maximum
(r4relate.c:1376), `skipBackwards` 0 (the relation is zero-allocated, r4relate.c:2064).

### 2.4 `relate4matchLen(r, n)` (r4relate.c:2983-3087)

- On the root under E4PARM_HIGH: `e4parm` (E84405) (r4relate.c:2990).
- **The base length.** With a tag: `min(expr4keyLen(masterExpr) + extra, tfile4keyLen(tag))`, where
  `extra` is 1 when the master expression cannot be null and the tag's can, because the seek key will
  gain a `0x80` marker (§3.1) (r4relate.c:3016-3031). Without a tag: `expr4keyLen(masterExpr)`
  (r4relate.c:3035).
- `n <= 0` sets the base length and returns it, **without** `relate4changed` (r4relate.c:3042-3050).
- `n > 0` with a tag whose expression is not `r4str` is `e4relate` (E84412) (r4relate.c:3056-3058).
  Otherwise `n` is clamped to the base length and to the tag expression's key length, stored, and
  `relate4changed` is called (r4relate.c:3063-3079). It returns the length it stored.

The match length matters only for a tag lookup and the scan comparison.

### 2.5 `relate4changed(r)` — invalidation (r4relate.c:1092-1172)

Frees the bitmap, the compiled query, the scan lists and the sort; clears `isInitialized` and
`countAccurate`. The query and sort **text** are kept. Called by `createSlave`, the setters,
`querySet`, `sortSet`, `skipEnable`, `retain`, `relate4doOne` (always), `relate4doAll` (unless
retained), `relate4readRest` on an error or `r4terminate` (r4relate.c:4162-4165), and `relate4topInit`
when the relation is sorted without backward skipping (r4relate.c:6016-6018).

**Consequence:** after `relate4doOne` or `relate4doAll`, `relate4skip` raises `e4relate` (E84406,
"relate4top() must be called first") until `relate4top` or `relate4bottom` runs again.

### 2.6 `relate4free(r, closeFiles)` (r4relate.c:1869-1969)

Called on any node, it frees the **whole** relation (it redirects to the root, r4relate.c:1897-1898).
It saves and clears the error code and restores it afterwards (r4relate.c:1890, 1967). `closeFiles`
closes every table in the tree. Slaves are freed last first (r4relate.c:1945-1952).
`relate4freeRelate(r, closeFiles)` frees one subtree and unlinks it; on the root it is `relate4free`
(r4relate.c:1766-1828).

---

## 3. Positioning one slave

### 3.1 The seek key — `relate4evaluateMasterExpression` (r4relate.c:2504-2580)

1. `masterExpr` is evaluated in the master's context with `expr4key(masterExpr, &ptr, slaveTagFile)`
   (r4relate.c:2514-2517): the value is converted to **the slave tag's key format and collation**
   (E4EXPR.C:755-812). For a tag whose expression is `ASCEND()`/`DESCEND()` of a string the value is
   copied **unconverted** (`hasAscendOrDescend`, E4EXPR.C:674), while the tag's keys are converted, so
   such a relation finds nothing (corpus `RELPOS`, r15; the port converts, ADR-94). Under a collation
   the key is the collated one at the expression's width, and the match length, which is the
   *uncollated* length (§2.4), cuts it: a GENERAL key of eight characters is compared over its first
   eight bytes, heads and the start of the tails, so `ECOLE` does not find `école` (r13.p7).
2. Nulls are reconciled between the expression and the tag (S4FOX, r4relate.c:2521-2570):
   - a nullable expression, a tag that is not: the null marker is dropped and the length shortened by
     one. For a null value the key bytes are already zero (E4EXPR.C:798-799); the `memset(*ptr, len, 0)`
     meant to zero them has its arguments swapped and does nothing, and the pointer is not advanced
     either, so the seek is the marker's zero and the value's zeros less one byte — all zeros, the same
     search (r4relate.c:2538);
   - an expression that cannot be null, a tag that can: `0x80` is prepended and the length grows by one.
3. `len = min(len, matchLen)` (r4relate.c:2572).

### 3.2 A tag lookup — `relate4lookupTag` (r4relate.c:2753-2858)

1. Build the key (§3.1). For a scan node, store it as the master's `scanValue` (r4relate.c:2787-2795).
2. `relate4tagSeek` (r4relate.c:2680-2747): `tfile4seek` over `len` bytes — a **prefix** seek
   (I4TAG.C:2203-2275). It returns 0 (found), `r4after`, or `r4eof`, and steps over entries naming a
   record past the table's end; after such a step from a found key it compares the landed key over
   `len` bytes again and reports 0 or `r4after`.
3. **Approx, or found:**
   - `r4eof` → `d4goEof(slave)` and **return 0**: under approx, falling off the end is not a miss
     (r4relate.c:2806-2810);
   - backwards, scan and found → `relate4tagFindLast` moves to the **last** matching key
     (r4relate.c:2812-2813, 2586-2673);
   - otherwise `d4go(slave, record)` — skipped for a leaf node while only counting (§8).
   So approx lands on the first key not below the value and never misses.
4. **Exact or scan, not found** (`r4after` or `r4eof`) → `r4entry`, the miss (r4relate.c:2843-2857). A
   scan's first record must match exactly over `len` bytes.

### 3.3 A record-number lookup — `relate4lookupRecno` (r4relate.c:2412-2460)

`recno = (S4LONG)expr4double(masterExpr)`, then `d4go` with `errGo` off. `expr4double` reads a double
or date double as is, a numeric field's text and a character value through `c4atod`, a date field as
its Julian day, and **every other type — integer, logical, currency, datetime — as 0.0**
(E4EXPR.C:147-180), so a relation by record number over an `I` field never finds a record (corpus
`RELPOS`, r18). A **negative** number is not a miss: `d4go` raises `e4parm` (−930) (r16.p5). Visual
FoxPro differs on both counts (`net/corpus/vfp/VFPRELNO.vfp.dump.txt`): it goes to the record an
integer names, treats 0, −1 and a number past the end as end of file, and refuses a character
expression into a table with no index (error 26). The port follows it (ADR-94, ADR-96). Out of range, `d4go` blanks the
record, sets `recNum = -1` and returns `r4entry` (d4go.c:234-243): approx then goes to end of file and
returns 0; exact and scan take the miss.

### 3.4 A miss — `relate4lookupError` (r4relate.c:2865-2906)

- **`relate4blank`**: `d4goEof(slave)` — `recNum = count + 1`, the end flag set (the beginning flag too
  on an empty table), and **the record buffer blanked** (d4go.c:472-479). Returns 0: the joined row is
  kept. The bitmap test after it (r4relate.c:2875-2885) only rejects when the slave's `set` is non-empty,
  which never happens (§7.5). **The slave's own slaves are not blanked**: they are looked up next from
  the blank record and may match blank keys, which the authors call undocumented (r4relate.c:2773-2781).
- **`relate4skipRec`**: returns `relate4filterRecord` — the joined row is dropped. A scan node first
  moves `currentRelateLevel` out of its subtree (r4relate.c:2887-2896).
- **`relate4terminate`**: with `c4->errRelate` set (default 1, C4CODE.C:1041),
  `error4describe(e4lookupErr, E94412, alias)` — error −720; otherwise `r4terminate` (r4relate.c:2897-2902).
- Any other value: `e4info` (E84411) (r4relate.c:2904).

### 3.5 `relate4lookup(r, dir)` (r4relate.c:2911-2960)

With `dir != 0` and the relation not initialised: E84406. Sets `isRead = 1`; the root returns 0 at once
(r4relate.c:2933-2935). Then the tag or record-number lookup, then the miss. **Side effect:**
`d4tagSelect(slave, dataTag)` — the slave's selected tag changes, to none for a record-number relation
(r4relate.c:2942).

---

## 4. Positioning the tree

### 4.1 `relate4readRest(r, dir)` — eager (r4relate.c:4132-4267)

`dir` is −1 backwards, 0 lookup only, 1 forwards.

1. If `r` is not read:
   - a record number past the table's count while not at end of file is dropped
     (`relate4filterRecord`) — a guard against a rolled-back append (`d4recCountGreater`, d4data.c:679-692;
     r4relate.c:4157-4160);
   - otherwise `relate4lookup(r, dir)`; an error or `r4terminate` calls `relate4changed` and returns
     (r4relate.c:4161-4166); `relate4filterRecord` returns.
2. **First pass over the slaves**, by `l4next` when `dir == 1` and `l4prev` otherwise — **`dir == 0`
   walks them in reverse too**. Each unread scan slave is moved to its first record (`d4top` +
   `tfile4top`) going forward, or its last (`d4bottom` + `tfile4bottom`) otherwise (r4relate.c:4172-4226).
   These lines dereference `slave->dataTag->tagFile` unconditionally: **a scan slave without a tag
   dereferences a null pointer** (r4relate.c:4204, 4222).
3. **Second pass**, the same order, recursing into each slave. Once one scan sibling has matched — not
   at end of file going forward, not at beginning going backward — `scanDone = 1`, and every **later**
   unread scan sibling is set blank in the reverse direction (`relate4blankSet(slave, -dir)`), marked
   read, and recursed into (r4relate.c:4227-4266). With `dir == 0` `scanDone` is never set. The pass
   stops on an error, `relate4filterRecord` or `r4terminate`.

### 4.2 `relate4blankSet(r, dir)` (r4relate.c:483-534)

`dir != -1`: `d4goEof`. `dir == -1`: `d4top`, `d4skip(-1)`, `recNum = -1`, `d4blank`, `recordChanged = 0`
— the before-the-start blank. Recurses into every slave and marks each read.

### 4.3 `relate4setNotRead` and `relate4readIn`

`relate4setNotRead` clears `isRead` over a subtree (r4relate.c:4272-4287). `relate4readIn(r)` is the
lazy path: if not read, read the master first, then `relate4lookup(r, 1)` (r4relate.c:4110-4127); only
`log4true` calls it (§7.4). In stand-alone, top, bottom and skip run `relate4readRest` over the whole
tree before `log4true` (r4relate.c:6316/6328, 973/982, 4911/4920), so it rarely has anything to do.

### 4.4 `relate4doAll(r)` and `relate4doOne(r)`

- **`relate4doAll`** (r4relate.c:1563-1630, entry 1635-1648): `relate4setNotRead`, then
  `relate4readRest(r, 0)` with read locks suspended — first match for scans, no bitmap checks, no
  initialisation needed. Then `relate4changed` unless retained (retained and sorted: `relate4sortSeek`,
  r4relate.c:1598-1616). A dropped row (`relate4filterRecord`): with `errRelate`, `e4lookupErr`
  (E94404); otherwise `r4terminate` (r4relate.c:1620-1627).
- **`relate4doOne`** (r4relate.c:1653-1707): on the root, `e4parm` (E84405). `relate4lookup(r, 0)` on
  this node only — its children are not touched — then `relate4changed`; `isRead` copied from the
  master. A dropped row: with `errRelate`, `e4relate` (E94405); otherwise `r4terminate`. **The two
  functions report the same case with different codes** (−720 and −710).

---

## 5. Navigation

### 5.1 `relate4topInit` (r4relate.c:5985-6076)

Always sets `root->dataTag = root->data->tagSelected` (r4relate.c:6020) — the master's selected tag is
the order. If not initialised: parse the query (E83703 on failure, E80905 if not logical), build the
bitmap (`log4bitmapDo`; a failure sets `bitmapsFreed`), order the conjuncts (§7.3), build the scan
lists, set `isInitialized`; with a sort, `relate4sort` with `countOnly` forced off (r4relate.c:6021-6073).

### 5.2 `relate4top` (r4relate.c:6225-6347)

1. `topInit`; `relate4setNotRead(root)`.
2. `currentRelateLevel = 0`, then `relate4nextRelationList(relation, 1)`, which descends along first
   children to the deepest node and makes its master the current level (r4relate.c:3463-3470).
3. `d4top(master)`, or the first sorted row. **An empty master returns `r4eof` without positioning the
   slaves.**
4. The bitmap advance on the master (`QUERY-OPTIMIZER.md` §7.2).
5. `relate4readRest(root, 1)`; a dropped row → `relate4skipInternal(+1)`.
6. `log4true`; false → `relate4skipInternal(+1)` (while a sort is being built, sort skipping is
   switched off for that call, r4relate.c:6336-6344).

### 5.3 `relate4bottom` (r4relate.c:763-1018)

**If backward skipping is off, bottom frees the sort and calls `relate4skipEnable(1)` — it turns
backward skipping on and so re-initialises** (r4relate.c:804-808). Then the mirror of top:
`relate4prevRelationList(...,1)`, `d4bottom`, `relate4readRest(-1)`, `relate4skipInternal(-1)`. A result
of `r4bof` becomes `r4eof`, and the master goes to end of file unless sorted (r4relate.c:1003-1008).

### 5.4 `relate4skip(r, n)` and `relate4skipInternal` (r4relate.c:4999-5020, 4807-4993)

Not initialised: E84406. **A backward skip without `skipBackwards` is `e4relate` (E84417)**
(r4relate.c:4739-4743). Each step: the next or previous scan record (§6), stopping on `r4eof`/`r4bof`;
then `relate4readRest(root, sign)` — a dropped row continues without counting the step; then `log4true`
— false continues; otherwise the step counts. **Past the end every table is end-of-file blank**
(`relate4blankSet(root, +1)`, r4relate.c:3434); **past the start the result is `r4bof`**, every table
before-the-start blank (r4relate.c:3596-3602).

`relate4eof(r)` is `d4eof(root)`, or `sortEofFlag` when sorted; not initialised: E84406 and −1
(r4relate.c:1712-1735). There is no `relate4bof`.

---

## 6. The scan relation — a join

A scan node yields **one row per matching slave record** instead of one per master record.

### 6.1 Forward

- **`relate4nextScanRecord`** (r4relate.c:3485-3548). At the current level, unless that level's table
  or its master is at end of file, walk its `relateList` from the one selected (the first, if none). For
  each scan child: `relate4setNotRead(child)`, then `relate4nextRecordInScan(child)`; a next matching
  record is a new row (0). Otherwise `relate4blankSet(child, +1)` and the next scan child. When the
  list is exhausted, `relate4nextRelationList(relation, 0)`.
- **`relate4nextRelationList`** (r4relate.c:3410-3480). If the current level is a scan node, or the
  root, advance **it** — for the root, the next master record. If that fails, blank it and climb: to the
  master's next sibling subtree (descending to its deepest first child), or to the master itself
  (`relate4continue`). Non-scan nodes are passed over here (r4relate.c:3475-3479); only
  `relate4readRest` repositions them.
- **`relate4nextRecordInScan`** (r4relate.c:3147-3363). `r4eof` if the slave is at end of file
  (r4relate.c:3185-3186) — a blank record could otherwise produce a key that happens to match — or,
  while a sort is being built, if the node is marked `relate4sortSkip` (r4relate.c:3177-3178). With a
  tag: re-synchronise the tag to the record (`tfile4go`, or the tag's end if `recNum == -1`); **at the
  beginning** — a sibling coming in from a blank — re-evaluate this node's master expression into the
  master's `scanValue` and seek it, found continuing and `r4after` ending the scan (r4relate.c:3246-3271);
  otherwise `tfile4dskip(+1)`. Stop with `r4eof` when the key differs from `scanValue` over
  `scanValueLen` bytes (`u4keycmp`, r4relate.c:3301-3317); pass over entries whose record is past the
  table's end (r4relate.c:3319-3326). A failed re-synchronisation followed by landing on the same record
  is `e4index` (E81607) (r4relate.c:3294-3299). Without a tag — the root — the next set bit after the
  current record (r4relate.c:3188-3197).

### 6.2 What a join produces

- **Nested scans** (M → S1 → S2): a depth-first nested loop — every S2 match for each S1 row, for each
  M row.
- **Scan siblings under one master are concatenated, not multiplied.** The first sibling with matches
  is active and the later ones are before-the-start blank (r4relate.c:4235-4242); when it runs out it is
  end-of-file blank and the next sibling starts from its own seek. The rows are (M, S1ᵢ, S2 blank) …,
  then (M, S1 at end, S2ⱼ) …. If S1 has no match under blank, S1 is end-of-file blank, `scanDone` stays
  0, and S2 is looked up at once.
- **A master with no matching scan record:** under blank, **one row with blank slaves** (an outer
  join); under skip, no row.

### 6.3 Backward

`relate4prevScanRecord` (r4relate.c:3852-4018) walks `relateList` from the end; at end of file and not
sorted it calls `relate4bottom` (r4relate.c:3929-3940). `relate4prevRecordInScan`
(r4relate.c:3651-3847): from an end-of-file blank it re-seeks with the tag's descending flag inverted,
which finds the last match (r4relate.c:3748-3752); otherwise `tfile4dskip(-1)`; it stops when the key
no longer equals `scanValue`. `relate4prevRelationList` (r4relate.c:3553-3646) mirrors the forward one
with `l4prev`/`l4last`. In `relate4readRest(-1)` scan slaves start at their **last** match
(r4relate.c:2812-2813), and siblings later in reverse order are end-of-file blank.

### 6.4 The shared `scanValue`

It lives on the master, and the last writer wins. `relate4count` re-evaluates it after counting, for
every scan node in tree order (r4relate.c:6953-6964). With sibling scans on different master
expressions this can leave the value of the wrong sibling — inferred from the code, not run.

---

## 7. A query over several tables

### 7.1 `relate4querySet` (r4relate.c:4058-4105)

Always on the root (r4relate.c:4073). `relate4changed`, then the text is stored; null or empty clears
it. Before storing, **`relate4verifyExpression`** (r4relate.c:4024-4052) parses the text against the
root's table: a parse failure returns the parser's error, or `e4relate` (E94428) if the parser set none;
**a field whose table is not in the tree is `e4relate` (E81510), −710** (`relate4dbfInRelation`,
r4relate.c:1383-1398). The same check guards `relate4sortSet` (r4relate.c:5735-5739). Slaves must
therefore exist before the query is set.

### 7.2 How a field of another table is named

The parser resolves `ALIAS->FIELD` and, in S4FOX, `ALIAS.FIELD` among **all open tables**, not only the
relation's (`getData4fromName`, e4parse.c:2252-2272, 2357-2380; `tran4dataName`, C4CODE.C:2694-2787):

- the separator must follow the alias immediately, and the field name the separator
  (e4parse.c:2498-2513, 2389-2395);
- the open `DATA4` handles are searched by alias, then by file name (C4CODE.C:2721-2779), without
  regard to case (u4name.c:1229-1242); two handles with one alias give the first opened (C4CODE.C:2741;
  the `E4MISC` build raises instead, C4CODE.C:2733-2738);
- a table's alias is the name it was opened by, without path or extension, case as given, blanks
  replaced by `_` (D4OPEN.C:785-787, u4name.c:1013-1080, d4data.c:127-142), at most 32 characters
  (`alias[LEN4DATA_ALIAS+1]`, d4data.h:3461, d4defs.h:1694); a name looked up is cut to 32 as well
  (`getData4fromName`, e4parse.c:2257-2258);
- the long-field-name rule is checked against the table the alias names, not the parsing table
  (`basePtr`, e4parse.c:2404-2417);
- an unknown dotted alias falls back to a field of the current table, so `.NOT.`/`.AND.` survive and
  `K_TEXT.K_CITY` ends as −480; an unknown `->` alias raises −420 and then −210 when the alias is looked
  up as a field (e4parse.c:2267, d4field.c:111-112; corpus `CDXEXPR.expr.dump.txt`: −210);
- **in a tag expression another open table is −510** (`e4tagExpr`, e4parse.c:2383-2387), a self-reference
  allowed; a filter, a master expression, a relation query and an untagged sort parse with no tag
  context and may name any open table (r4relate.c:1334, 5132, 6036);
- `DELETED()` and `RECNO()` always mean the parsing table (e4parse.c:513-520, 736-761), and they take
  no alias: after `B->` the scanner reads a field name, so `B->RECNO()` looks for a field `RECNO` in
  `B` and fails with −210 (corpus `RELTREE.relate.dump.txt`, row a6), and `B->RECNO` is a field
  named `RECNO`.

A field node of another table holds that table's `FIELD4` and the address of its record pointer
(e4parse.c:2465-2485); the loaders read the buffer as it stands at evaluation time, no record re-read
(e4functi.c:597-620, 2355-2366). Null comes from that table's null flags (F4FIELD.C:1830-1849); a memo
from that table's current record (f4memo.c:329-354). After open the buffer is blank (D4OPEN.C:449-458);
at end of file it is blank (d4go.c:450-479); a deleted record reads normally.

### 7.3 Conjuncts and their tables — `log4buildDatabaseLists`, `log4determineEvaluationOrder`

Under a root `.AND.`, each conjunct gets a `DATA4LIST` of the nodes whose fields it reads
(`relate4lookupRelate` from the root, r4log.c:362-371, 393-499); without one, the whole expression gets
one list. `log4determineEvaluationOrder` (r4log.c:534-609) adds every ancestor to each list
(`dataList4expandFromDbTree`, r4log.c:279-304), then repeatedly moves the conjunct needing the fewest
nodes first — **physically moving it within the compiled node array** (`log4swapEntries`,
r4log.c:613-703) — and removes its nodes from the lists of the conjuncts after it.

### 7.4 `log4true` over a joined row (r4log.c:707-783)

Per conjunct: `dataList4readRecords` calls `relate4readIn` over the list from the end, so ancestors
first (r4log.c:322-340); a dropped row makes the conjunct false and rejects the row (r4log.c:740-741);
`r4terminate` propagates. The trust rule is `QUERY-OPTIMIZER.md` §7.3. Values come from each table's
current buffer, so an unmatched slave reads as blanks.

### 7.5 The bitmap is the master's alone

`bitmap4init` always passes the root (m4map.c:368-371), and `e4isTag` is given the master's table
(m4map.c:163-176) and refuses any field whose table is another — a second handle on the same file
included (r4log.c:176-190). **So a term on a slave's field is never answered by a tag**; it is evaluated
per joined row. The set is stored on the root only (m4map.c:2465). Every slave's `set.flags` stays 0,
so `f4flagIsSetFlip` answers 1 for every slave check (r4relate.c:82-90; call sites 2438, 2823, 2883,
3195, 3319, 3688, 3821) — those checks are dead.

Nothing disables the bitmap when scan nodes exist: a master-only conjunct that holds holds for every
joined row of that master record, so the master's set stays sound. What changes with slaves:
`fullyMapped` is not used for counting (§8), and `countOnly` is off when the query reads a slave's field.

---

## 8. Counting — `relate4count` (r4relate.c:6843-6975)

The cached `count` is returned while `countAccurate` holds; only `relate4changed` clears it
(r4relate.c:1129). Otherwise every node's position is saved, `countOnly = 1`, `relate4countDo` runs, and
the positions are restored, scan values re-evaluated (r4relate.c:6931-6970). `ULONG_MAX` on error.

`relate4countDo` (r4relate.c:6700-6837):
- no query and no slaves → `d4recCount`;
- no query and `relate4countCanApprox` (r4relate.c:6661-6693) — no scan anywhere and every exact node
  on blank → `d4recCount`;
- a query, no slaves, `fullyMapped` → `f4flagCount(set, 1)` (r4relate.c:6770-6781);
- otherwise top and skip, counting rows. A query that reads any slave field, or a `CALC`, turns
  `countOnly` off (r4relate.c:6798-6821); while it is on, leaf slaves are not `d4go`'d, only their tags
  move (r4relate.c:2828-2840, 3336-3343, 4191-4219) — a performance path, not a different answer.

---

## 9. Sorting

### 9.1 Setting it

`relate4sortSet(r, text)` stores the text, verified as a query is (§7.1) (r4relate.c:5698-5750).
`relate4sortSetTag` gives a tag whose collation the sort key uses (§2.3).

### 9.2 Building it — `relate4sort` (r4relate.c:5084-5316)

1. Parse the sort text against the master, with `sortTag`'s collation if set (r4relate.c:5129-5132);
   `inSort = relate4sortSkip`; `relate4top`.
2. `r4dataListBuild` (r4relate.c:420-478) lists the nodes the sort must record: every node whose fields
   the sort expression reads, every non-scan node under a non-scan chain, and, through
   `r4dataListMassage` (r4relate.c:354-415), every sibling of an included child. Scan nodes not listed
   are marked `relate4sortSkip` and **not expanded while the sort is built** (r4relate.c:3177-3178).
3. For each row `relate4skipInternal(+1)` reaches, store the key (`expr4key(sortExpr, sortTag?)`,
   compared as raw bytes, `u4memcmp`, S4INIT.C:265), one record number per listed node (0 at end or
   beginning of file), and a sequence number. **Equal keys keep their order in the relation** — the sort
   is stable (S4QUICK.C:28-29, 76-82; S4NEXT.C:118-123). A row the query rejects switches sort skipping
   off for the rest of that skip (r4relate.c:4928-4931, 4972-4973), so a skipped scan slave may be
   expanded to find a matching row.

### 9.3 Reading it — `relate4sortGetRecord` (r4relate.c:5321-5479)

Each row `d4go`es every listed table (0 → `d4goEof`). Listed nodes are driven by the sort
(r4relate.c:3428-3430, 3524-3526); scan nodes not listed are **expanded live** under each sorted row.
The sort engine hands out rows only forward (`sort4get`), so: **with backward skipping, each row read is
appended to a temporary file** (`file4tempLow`, r4relate.c:5297-5307; the record numbers, and the key
when retained, r4relate.c:5400-5421) and a row read before is taken from it; **without, reading a row
again is `e4relate` (E84417)** (r4relate.c:5341-5348) and every `relate4top` sorts again
(r4relate.c:6016-6018). `relate4eof` reads `sortEofFlag`.

`relate4sortSeek` (r4relate.c:5523-5659) and `relate4sortSkipMaster` (r4relate.c:5484-5518) serve only
`relate4retain` and `relate4doAll`.

---

## 10. Error and return codes

Values from d4defs.h; E-code texts from e4string.c:515-675, 1115-1222.

| Constant | Value | Raised for |
|---|---|---|
| `e4relate` | −710 (d4defs.h:2005) | E84404 tag and expression types differ (r4relate.c:1364); E84406 top must be called first (1613, 1725, 2931, 3175, 3679, 5014, 7007); E84412 match length on a non-character tag (3058); E84417 backward skip not enabled (4742, 5348); E83703 query parse failure at top (6041); E80905 query not logical (6043); E94428 verify parse failure (4033); **E81510 a table outside the relation** (4045); E94419 bad sort key (5158, 5274); E94405 `doOne` miss (1702) |
| `e4lookupErr` | −720 (d4defs.h:2006) | terminate with `errRelate` (2900); `doAll` miss (1624) |
| `e4tagExpr` | −510 (d4defs.h:1991) | another table in a tag expression (e4parse.c:2383-2387) |
| `e4parm` | −930 (d4defs.h:2042) | E84403 table already in the tree (1310); E84407 bad action (1747); E84416 bad type (6375); E84405 `doOne`/`matchLen` on the root (1674, 2991) |
| `e4parm_null` | −935 (d4defs.h:2044) | a null relation under E4PARM_HIGH |
| `e4data` | −200 (d4defs.h:1961) | E94410 null table at init (2139) |
| `e4info` | −910 (d4defs.h:2040) | E84411 bad action at a miss (2904); E94417 sorted master record missing (5443) |
| `e4index` | −310 (d4defs.h:1970) | E81607 scan re-synchronisation loop (3297) |

Return codes: `r4success` 0, `r4after` 2, `r4eof` 3, `r4bof` 4, `r4entry` 5, `r4terminate` 90
(d4defs.h:1804-1842).

---

## 11. Defects and hazards in the reference

1. **A scan slave without a tag dereferences a null pointer** in `relate4readRest` (r4relate.c:4204,
   4222). No oracle exists for that input.
2. **`relate4doAll` and `relate4doOne` report the same miss with different codes**, −720 and −710
   (r4relate.c:1624, 1702).
3. **Scan siblings share one `scanValue`** on their master; after `relate4count` it may hold another
   sibling's key (§6.4).
4. **`relate4sortSetTag` neither redirects to the root nor invalidates** (r4relate.c:5755-5763): set on a
   slave it does nothing, and set after a sort was built it does not rebuild it.
5. **The blank action leaves the slave's own slaves unblanked**; they are looked up from the blank
   record and may match blank keys (r4relate.c:2773-2781). Witnessed by corpus `RELPOS`, tree t1:
   on a child miss the grandchild lands on `PGRAND`'s blank key. The port blanks them (ADR-93).
6. `relate4count` reads `isInitialized` uninitialised when the relation was not initialised
   (r4relate.c:6897, 6931); `relate4countDo` tests the **master's** `errorAction` where it means the
   child's, right only because `relate4countCanApprox` filtered first (r4relate.c:6752).
7. `masterExpr` is leaked on E84404 (r4relate.c:1366); the null-path `memset` does nothing
   (r4relate.c:2538, harmless, §3.1).
8. The slave bitmap checks are dead code: slave sets are never built (§7.5).
9. **`relate4doAll` walks the children in reverse** (`dir == 0` takes `l4prev`, §4.1), where navigation
   walks them forward, so a child whose expression reads an earlier sibling's field is positioned from
   that sibling's old record (`RELPOS` t2). The port walks forward (ADR-93).
10. **A relation through an `ASCEND()`/`DESCEND()` tag never matches** (§3.1, `RELPOS` r15), and a
    negative record number raises −930 (§3.3, r16.p5). The port converts and misses (ADR-94).

---

## 12. Notes for the port

Facts that bear on design, not decisions.

- **The temporary file is the sort engine's limitation, not a format.** Nothing of it survives on disk;
  a port that keeps the sorted rows — a record number per listed table per row — can move both ways
  without it. Whether a fresh sort runs on every top is the sort step's decision.
- **Backward movement needs no permission in the port** (ADR-90): no `relate4skipEnable`, no E84417,
  for a single-table query and a relation alike. The reference refuses a backward skip without it
  (§5.4, §9.3).
- **Field identity must include the table.** §7.5 is the reference's rule. The port's
  `SubtreeMatch.SameField` has included it since step 015 (ADR-89): it compares a field's owning handle
  by reference, so a second handle on the same file is another table.
- **Positioning in the port** (step 016): `RelatedTable.Position` is `relate4doOne`,
  `RelationNode.PositionChildren` is `relate4doAll` from a node, with §11's items 5, 9 and 10 decided
  otherwise (ADR-93, ADR-94).
- **The slave's selected tag changes** under the reference (§3.5), and the port reproduces it
  (ADR-91): Visual FoxPro's relation drives the child through its controlling index too.
- **Out of scope, proposed:** `relate4retain`, `relate4skipMaster`, `relate4sortSeek` (they depend on
  sort and serve `relate4doAll` positioning); the Win32 callbacks (r4relate.c:1189-1267);
  `relate4lockAdd` (r4relate.c:2151-2186), which belongs to `LOCKING`; `relate4lock`/`relate4unlock`
  exist only under S4CB51 or S4OLD_RELATE_LOCK (r4relate.c:2190-2406), not in this build.
- **The generator** already drives single-table queries through `relate4` (`test-files-generator/src/
  dump-query.cpp`: run in record order, in tag order, and with `bitmapDisable` for the scan truth). A
  relation case needs several `DATA4`s (a second open of a file for a self-join), `relate4createSlave`
  and the setters per node, and per row a walk of the tree recording each table's record number and end
  flags — forward, backward, from bottom, `relate4count`, and `relate4doAll`/`relate4doOne` snapshots.

---

## 13. Verification status

Written 2026-11-24 from a reading of the source. **Re-read line by line against the source after
writing:** §2.2 (`relate4createSlave`, and `tfile4type`/`expr4type`), §2.4 (`relate4matchLen`), §3.1
(`relate4evaluateMasterExpression`), §3.2 (`relate4lookupTag`, `relate4tagSeek`), §3.4
(`relate4lookupError`, `f4flagIsSetFlip`), §4.1 (`relate4readRest`, `d4recCountGreater`), §5.3's
backward-skip switch and its `r4bof` conversion, §5.4's E84417, §6.1's `relate4nextRecordInScan`, §7.1
(`relate4verifyExpression`), §9.3's temporary file and E84417.
**Re-read 2026-12-10, before step 016's design:** §3.1 to §3.5 again (`relate4evaluateMasterExpression`,
`expr4key`, `expr4keyConvert`, `expr4keyConvertIndexStr`, `relate4lookupTag`, `relate4tagSeek`,
`relate4lookupRecno`, `expr4double`, `relate4lookupError`, `relate4lookup`) and §4.4 (`relate4doAllLow`,
`relate4doOne`). §3.1 and §3.3 gained what `RELPOS` showed.
**Re-read 2026-12-10, before step 015's design:** §2.1 (`relate4initRelate`), §2.3 (`relate4type`,
`relate4errorAction`), §2.4 again, the parser and alias citations of §7.2 (`expr4parseField`,
`getData4fromName`, `tran4dataName`, `u4namePiece`, `d4aliasFix`), and r4log.c:176-190 for §7.5's
owner check. §7.2 gained the 32-character alias and the long-name rule's table, and its claim that
`RECNO()` after an alias means the parsing table was corrected by the corpus: it is −210.
**Not yet re-read:** §5.2's level descent, §6.1's `relate4nextScanRecord` and `relate4nextRelationList`,
§6.3, §7.3, §8, §9.2. Each step
that builds on one of these re-reads it before its design, and the corpus case it adds is the witness.
