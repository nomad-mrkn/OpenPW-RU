# OPW-64a. Campaign research goals and producer order

**For two eligible fresh buildings of the required type, the newer one
researches first.** The previous bot chose the older one. The five goals
identified in [OPW-60](OPW-60-research.md) still cover all direct target
writes I found.

## Inputs and method

I inspected both local Pw.exe files with REA and compared mapped bytes
with pefile and Capstone 5.0.9. SHA-256 matched the two inputs recorded in
[OPW-63](OPW-63-expansion.md) (EN 11d67294, RU 15c94cd5). I also read
both Jw2_09.trc directories and decompressed the character records by
slot. This is static analysis. All ranges below use virtual addresses
with the end excluded. The following ranges matched byte for byte.

| Range | Evidence |
| --- | --- |
| 0x4192a0–0x41940d | Both scheduler branches call research before production. |
| 0x41972b–0x419770 | Default threshold and zeroing of 0x800 target bytes. |
| 0x41f5f0–0x41f6af, 0x41eddc–0x41edfb | Type 43 check and production target write. |
| 0x422540–0x422928 | Gathering, scan, dispatch and producer resolution. |
| 0x418dd0–0x418f40 | Reverse lookup from upgrade to building type. |
| 0x4178d0–0x417902 | Actor state lookup. |
| 0x461fc8–0x462013 | New actor insertion at the list head. |

## Goals and buildings

The four dwords at each of 0x5476e4 and 0x5495b8 also match. Gathering
uses an unsigned worker count comparison, including equality. A threshold
of -1 selects the desired worker count. Production can request Morphosis
for a Mutant below the required research level (slot 43, +0x2cc = 24 in
both archives). This takes effect on the next research pass. The scan at
0x422638 visits IDs 0 through 63 and skips levels already reached.
Gathering therefore precedes Morphosis when both are pending.

| Faction | Worker ID | Goal ID | Producer slot and EN name | Listed upgrades in both editions |
| --- | ---: | ---: | --- | --- |
| Primitive | 0 | 0 | 96 Sanctuary | 0, 44, 1, 43 |
| Elf | 16 | 11 | 112 Heaven | 11, 12, 43 |
| Tyrano | 32 | 20 | 128 TyranoNest | 20, 42, 43 |
| Tyrano | — | 24 | 136 UpgradeNest | 22, 45, 24 |
| Demon | 48 | 31 | 144 DemonDen | 31, 32, 43 |

At 0x418dfa the initializer iterates types 0–169, skipping zero entries
at 0x677248 + type × 0x24bc. It reads the count at +0x2c8 and IDs from
+0x2cc. At 0x418f2b each ID indexes a single type at 0xeb8eec, so a
later entry overwrites an earlier one. The lists describe capabilities.
They do not schedule research. A search below 0x500000 for the literal
target base 0xec2f50 found five references, the clear, production write,
two gathering branches and scan read. Indirect writes through other
pointers remain possible. Adding goals would require another writer or
an original order trace showing when they become pending.

## Selection and port

The resolver rejects active status bits (mask 3) and capped levels,
checks the producer count, then the level's prerequisite list, then
available cash. At 0x4228be it starts from [0x54abc0], adds 0x7fef08
to each offset and follows +0x1cc. It returns immediately on matching
type, owner and state 1. The state comes from 0x564fb0 indexed by the
low 24 bits at actor +0x60. At 0x461ffd a new actor links to the previous
head and at 0x462009 becomes the head. There is no distance tie-break.

World.Actors enumerates a SortedDictionary keyed by ActorID.
PwBotUtils.Owned and the queue filters preserve that order. TryResearch
now takes the last idle eligible queue. Training and engine code stay
unchanged. This models fresh allocations. Saved or reinserted actors
could have a different list order, and queue availability approximates
the original state lookup. A paired original trace across reload or
reinsertion would test those cases.

## Verification and rollback

The campaign-ai-test fixture adds a second Sanctuary after the existing
one-berry shortfall check, then checks both queues 150 ticks later.
With the original bot both new assertions failed on seed 45.

I used a private engine copy with the repository's missing campaign
patches applied locally, and a private copy of v0.7.5-RU Standard content.
The Debug build passed (incremental recheck, zero warnings or errors).
The utility ran pw --check-yaml with the make.ps1 mod paths and exited 0
after 100 maps. The private content mounted 100 maps; the nine absent
entries are the engine-stock Battle and Test maps that the full gate
covers (109 maps, see OPW-64-parity.md). Null at 800×600, seed 45, with
OPENPW_UI_LOCALE set to
en and ru separately passed 64/64 in each run at world tick 11493, sync
hash 1388362845. Both runs used the same converted content. The failing
baseline also ended at that tick and hash, so the two queue observations
are essential.

Revert this commit to restore oldest-first selection and remove the new
fixture assertions. No engine patch or save format change is required.
