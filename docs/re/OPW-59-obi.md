# OPW-59 static campaign items

## Reproduce the checks

Run the standard-library Python checker from the repository root with one
or more local campaign archives. The following command checks both editions.

```powershell
rtk python -B tools/tests/check_campaign_obi.py D:/PW/game-src/Jw2_06.trc D:/PW/ru-game/Jw2_06.trc
```

The checker opens each archive read-only, verifies both lists and the live
item fields, and compares a SHA-256 digest of the 48 pairs of heads and
OBI pools in archive order. The digest pins the exact coordinates and list
order to the two editions examined here. A different edition can fail this
check even with valid links. The negative control redirects the P03 head's
next link to itself in a temporary memory buffer and requires a cycle error.
Both local archives passed with 27 live items and 36 stale records each.

## Data checks

I read the 48 physical `Jw2_06.trc` sections from both local installations
(`game-src` and `ru-game`) in memory using the indexed directory and zlib
layout in [TrcArchive.cs](../../OpenRA.Mods.Pw/AssetInstaller/TrcArchive.cs)
and `pw-originals-ref/tools/trc_extract.py`. REA file strings identified
`P03_S.MP3` at directory offset 8224 in the first archive, SHA-256
`57697f389d99953c30e3f431b72d94cc0f4e7fae0921f5d1e2c62218127e06b3`.
The 48 OBI payloads match byte for byte across both archives and the
`trc` and `trc-ru` reference extractions. Both archives have the same
item list heads in each corresponding JW2 member. No assets were exported.

Read the loaded section after [act selection](../formats/campaign.md).
The live head is the little-endian byte offset at JW2 +0x1448. The free
head is at +0x144c. Each OBI member has 512 records of 60 bytes. Zero
terminates a chain. Follow **+0x38** from each head and check the previous
offset at **+0x34**. Both chains had aligned offsets, reciprocal links,
no cycles and exactly 511 distinct nonzero slots between them in each
section. A forward walk from the P03 live head starts at 1320 (slot 22)
and ends at 60 (slot 1).

Across the campaign, 27 slots are live. Another 36 free slots retain
payload data. D02 slots 1 and 2 still hold row 16, while only slot 3 is
live. E05 slot 2 still holds row 19. Scanning for nonzero item IDs or
testing +0x30 alone would import stale objects.

## Positions and amounts

All values below use the physical section and zero-based TRC member index.
The item ID is at +0x00. The X and Y dwords at +0x24 and +0x28 are multiples
of 32 and fit the P_MAP dimensions after division by 32. The table gives
these **source cells**, in live traversal order. For OpenRA map coordinates
add [Maps.Border](../../OpenRA.Mods.Pw/AssetInstaller/Maps.cs) (1) to each
axis, as for placed units. For example D05 gives (51,30) and P03 slot 22
gives (31,104). This conversion follows the map convention. A rendered
pickup comparison remains open.

| Section | OBI index | Slots | Item ID | Source cells |
| --- | ---: | --- | ---: | --- |
| D02 | 234 | 3 | 16 | (50,44) |
| P03 | 266 | 22–21 | 1 | (30,103), (31,104) |
| P03 | 266 | 20–16 | 3 | (24,101), (23,101), (24,102), (21,104), (32,32) |
| P03 | 266 | 15–11 | 3 | (24,30), (119,120), (120,121), (114,114), (115,115) |
| P03 | 266 | 10–6 | 1 | (107,85), (108,86), (107,89), (29,8), (30,9) |
| P03 | 266 | 5–1 | 1 | (28,12), (110,9), (111,10), (108,5), (109,6) |
| E05 | 554 | 1 | 19 | (136,10) |
| D05 | 618 | 1 | 1 | (50,29) |
| P07 | 778 | 1 | 14 | (28,50) |
| T12 | 1482 | 1 | 14 | (151,141) |

P03 has 12 small and 10 large Food records. D05 has one small Food.
All 23 have +0x2c = 1 and **+0x30 = 1**. The four quest records have
+0x2c = 40 and +0x30 = 1. The eight dwords from +0x04 through +0x20
are zero throughout the live set. These bytes do not establish ownership.

The existing `primitive-wars-goal/docs/re/unit_tables.md` section
“Static pickup, upgrade switch and construction follow-up” reports that
`004630b3` aligns the coordinates to 32, searches the live list and adds
object +0x30 to actor +0x2c for IDs 0 through 4. This supports one unit
per Food record in the initial data, including row 3. The sibling report
`p2_block5_elf_transport_acquisition.md` also identifies the live head
and E05 row 19. REA's native instruction provider was unavailable for
an independent recheck. These routine interpretations rely on the reports.

The port's [Meat.cs](../../OpenRA.Mods.Pw/Traits/Meat.cs) defaults to one
and decays on a global pulse. Verify the original startup decay and +0x2c
before assuming all 23 pickups survive that pulse. Keep quest rows separate
from Food and from scripted creations such as E05 row 22. This survey
does not establish quest eligibility, effects or completion conditions.
