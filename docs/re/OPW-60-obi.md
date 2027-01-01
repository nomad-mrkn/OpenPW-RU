# OPW-60 static campaign items

I traced the [active OBI records](OPW-59-obi.md) in both local editions.
The code ranges 0x462a30–0x462adf and 0x4630b3–0x46333f match across
the two executables. I used the EN image for the following addresses.

## Food

At 0x456a5f the original advances the counter at 0x54ab90. Every 32
original ticks the call at 0x456aa5 runs 0x462a30. The item type selects
a decay flag at 0x5675fc. Types 1 through 4 use 1, types 14, 16 and 19
use 0. The 23 active Food records start with a countdown of one at
+0x2c and an amount of one at +0x30. With a zero starting counter
(JW2 +0x140c), the first pulse consumes all uncollected portions.
At 0x4630b3 the collection path adds the amount to the carrier.
The port uses the existing meat actors and their global decay pulse.
The size of the sprite does not change the initial amount.

## Static story objects

The selection code calls 0x4632a1. With a zero count at Item.itm
+0x4c, the routine returns with carry clear and the branch at 0x463119
skips the item. The automatic search at 0x4631fc uses the same check.
Both editions have zero there and -1 at +0x90 in rows 14, 16 and 19.
The draw path at 0x462a13 still selects their art. We place them as
neutral objects without the proximity trigger used by action 2 for
items 18 and 22. We have not verified every script interaction.

## Reproduction

Run the converter's campaign step into a private output folder, then
pass the same edition's archive and converted maps to the checker.

```powershell
rtk python -B tools/tests/check_campaign_obi.py D:/PW/game-src/Jw2_06.trc --maps .runtime/OPW-60/game-src/maps
rtk python -B tools/tests/check_campaign_obi.py D:/PW/ru-game/Jw2_06.trc --maps .runtime/OPW-60/ru-game/maps
```

The old conversion lacked the D02 actor. With the change each edition
passed 48 sections and 48 output comparisons, including exact order,
type, position and quantity for all 27 live items. We ignored 36 stale
slots per edition. A private C# probe accepted an empty list and a valid
chain and rejected 18 malformed cases including short and oversized
pools, link errors, invalid coordinates, unknown IDs and zero quantity.

I ran private copies of P03, D05, P07, T12, D02 and E05 on Null in both
editions. The test found all actors at world ticks 1 and 63. At tick 65
it found no Food and all four story objects. The final sync hashes
matched in each of the six pairs. These runs did not test carrying Food.

## Compatibility

Reconvert the campaigns to obtain the new placements. The existing
installer checks for files and will accept an older conversion. The six
map IDs change. The RU catalog retains the old EN-source IDs and now
accepts the six new ones. BriefingLocale passed all six translated
openings with the new EN maps. Native RU maps use their own text.
Keep the old maps for old saves and replays that require their IDs.
