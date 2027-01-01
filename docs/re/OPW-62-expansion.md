# OPW-62 expansion evidence

## What the scripts specify

I searched the 391 text files in each extracted tree, `trc` and
`trc-ru`, decoding the AI comments as CP949. Each tree contained the
same distribution across 57 files.

| Command argument | Files per tree | Evidence |
| --- | ---: | --- |
| 0 | 32 | `Jw2_16/E03_2.txt` line 10 and 31 others say “expand when there are no resources” (자원 없으면 멀티). |
| 10 | 1 | `Jw2_14/Ai_00.txt` line 31 says to prepare for expansion at 10% berries remaining. |
| 30 | 21 | Campaign scripts in `Jw2_16` give no comment on this command. |
| 50 | 3 | `Jw2_16/P04_01.txt` through `P04_03.txt` give no comment on this command. |

The zero case corroborates depletion as the intended trigger. Neither
comment identifies the denominator or tells us whether the original
game executes that policy.

## What the base scan measures

I checked both x86 executables with REA for identity and used local PE
bytes and Capstone for the static analysis. SHA-256 hashes follow.

- EN `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`
- RU `15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8`

The bytes from 0x41e230 through 0x41e66f match. At 0x41e230 the game
enumerates up to six owned main buildings (types 0x60, 0x70, 0x80,
0x90). At 0x41e530 it adds the type-specific value at
`0x679658 + type * 0x24bc` to each position coordinate and shifts
right five bits. The helper at 0x41e3c0 scans the resulting cell's
30 × 30 square, offsets −15 through +14 on both axes, clipped to the map.
It counts [MAP3 bushes](../formats/map.md) with bits 8–10 equal to 1
and bit 11 clear, and sums the amounts in bits 12–27.

At 0x41e336–0x41e37c the game keeps separate maxima for bush count
(`0xeb92d0`) and quantity (`0xeb9390`), indexed by player and enumeration
slot. The initializer clears both arrays at 0x41946e–0x419493. The last
valid quantity slot starts at `0xeb9390 + 7 * 24 + 5 * 4 = 0xeb944c`.
The adjacent threshold at `0xeb9450` falls outside that indexed range.

The other caller of 0x41e530, at 0x41e643, accumulates across bases.
Its three direct callers belong to the worker-count commands. For
example, 0x419a1b–0x419a4d caps bush count at 15 before multiplying
by the worker percentage and dividing by 100. That calculation concerns
`SET_NO_BUILDER_BERY`.

## Remaining uncertainty

I searched every PE section in both files for literal addresses within
the eight threshold slots (0xeb9450–0xeb946f). Only the ten references
from [OPW-61](OPW-61-skirmish.md) appeared. I found no comparison of
the threshold with either maximum or the aggregate scan. A computed
address could escape this search. The scan bounds establish where the
game counts berries, but do not establish which area or baseline drives
expansion. I left the expansion rule unchanged.

## Worker demand uses a separate calculation

For `SET_NO_BUILDER_BERY` the executable supplies both the scan area and
the formula. At 0x41e5c0 it clears both totals once, walks the entire
live list and passes the same accumulators to 0x41e530 for each owned
main building. This path has no six-base limit. Each base counts its
own bushes, including any that another base already counted. The SET
handler computes `floor(min(total bush count, 15) * percentage / 100)`.
At 250% the target can reach 37 workers.

I checked all 48 campaign maps in each edition using the live
[OBC list](../formats/map.md) in `Jw2_06`. All 112 main buildings per
edition had top-left pixel coordinates divisible by 32. The code at
0x41e55c and 0x41e57c adds **the same X offset to both coordinates**.
The [type record](../formats/chr.md) begins at 0x677248, so the read at
0x679658 selects offset 0x2410. I read the following values in both
editions of `Jw2_09`.

| Type | Record | X at 0x2410 | Y at 0x2414 (unused here) | Scan origin relative to building Location |
| --- | --- | ---: | ---: | --- |
| 96 | Sanctuary.ch | 95 | 146 | (2, 2) |
| 112 | Heaven.chr | 94 | 145 | (2, 2) |
| 128 | Tyranonest.c | 96 | 148 | (3, 3) |
| 144 | Demonden.chr | 95 | 143 | (2, 2) |

[Maps.cs](../../OpenRA.Mods.Pw/AssetInstaller/Maps.cs#L440) adds the
same border to MAP3 bushes and [placed buildings](../../OpenRA.Mods.Pw/AssetInstaller/Maps.cs#L472).
The border cancels in cell differences. All four buildings have a 6 × 4
footprint. The generic [BaseCenter](../../OpenRA.Mods.Pw/Traits/BotModules/PwBotUtils.cs)
therefore gives (3, 2), which differs from every scan origin above.
The former radius-12 circle around the first building in
[campaign AddWorkers](../../OpenRA.Mods.Pw/Traits/BotModules/PwCampaignBotModule.cs)
and [skirmish production](../../OpenRA.Mods.Pw/Traits/BotModules/PwUnitBuilderBotModule.cs)
also omitted corners and other bases.

I found three overlapping pairs in the initial map data in each edition.
On T09, owner 1 has ten bushes in each square, all ten shared. Owner 6
has nine in each, all nine shared. On E12, owner 1 has ten and twelve
with nine shared. These are static counts before harvesting.

The [bot module test](../../mods/pw/maps/bot-modules-test/test.lua)
places two Sanctuaries with scan origins (22, 89) and (51, 89).
It checks that the bot ignores (36, 104), then starts training a third
worker when a bush appears at (36, 74). That cell lies at (+14, −15)
and (−15, −15). Counting it once gives a target of two, twice gives five.

On the private `det61` Null build, seed 45, the previous logic failed
only the overlap check (1 of 30). With
[CountWorkerBushes](../../OpenRA.Mods.Pw/Traits/BotModules/PwBotUtils.cs#L78),
the [default offset](../../OpenRA.Mods.Pw/Traits/BerryBush.cs) and the
[Tyrano override](../../mods/pw/rules/tyrano/buildings.yaml), both EN
and RU passed all 30 checks at tick 3575 with sync hash −1757511395.
The map exercises Primitive skirmish production. I verified the other
offsets against the type records.

In a separate private Tyrano variant I put the shared bush at (37, 75).
With offset 3 all 30 checks passed at W3575, hash 1188188986. With
offset 2 only the overlap assertion failed, hash 913626312. This
experiment covers the origin, not the proposed 10% expansion trigger.
