# OPW-62 items 6 and 7. Hold against mobile targets

## Original search and contact

I compared the [EN and RU executables](OPW-60-defense.md#native-evidence)
at virtual addresses [0x45d4cb, 0x45d670), [0x458c53, 0x458ddf),
[0x459510, 0x4595a5) and [0x457ac3, 0x457cae). The bytes match.
This resolves the [open question about the search radius](OPW-61-combat.md#hold-and-the-outer-search-radius).

1. Outside Hunt, the idle handler calls 0x458c53 at 0x45d600.
   The search reads CHR 0x19c through 0x459591 and walks the live list.
   At 0x458cda it calls 0x459510 on the unit positions. The distance is
   the larger absolute axis delta plus one quarter of the smaller delta,
   rounded down. At 0x458ce5 the search skips distances above the radius.
   Target masks, visibility and priority also affect selection.
2. After selection, 0x45d60b calls 0x457ac3. For weapon field 0x14c
   equal to zero, 0x457b43 selects the [rectangle test](OPW-59-guard.md#kelpa).
   Overlap returns clear carry at 0x457bf5. A gap returns set carry at
   0x457c35. Neither path reaches the ranged comparison at 0x457c2b.
3. Contact branches to 0x45d656. On a gap, the test of flag 8 at
   0x45d616 can prevent pursuit before the move to state 3. I did not
   trace the H key to that flag or record either encounter in Pw.exe.

I read both editions of Jw2_09.trc and Jw2_12.trc. CHR slots 54 and 44
select weapons 31 and 26 at 0x1a0. Both weapons have zero at 0x14c.
The table uses CHR 0x370–0x37c for the inclusive rectangle limits.
Each case assumes a single eligible enemy.

| Attacker and target | CHR search radius | X and Y limits in pixels | Offset | Search distance | Contact |
| --- | ---: | --- | --- | ---: | --- |
| Kelpa and Powerman | 224 | [−60, 68], [−46, 58] | (64, 32) | 72 | Yes |
| Kelpa and Powerman | 224 | [−60, 68], [−46, 58] | (−64, 0) | 64 | No |
| Tyranos and Tyranos | 352 | [−134, 136], [−150, 129] | (128, −148) | 180 | Yes |
| Tyranos and Tyranos | 352 | [−134, 136], [−150, 129] | (128, −160) | 192 | No |

## OpenPW scope

OpenRA checked the fallback weapon circle twice, during a stationary
scan and when starting an attack. The [engine patch](../../tools/patches/openra-hold-contact.patch)
lets an armament supply the first check and keeps the minimum range
filter. For explicit Hold with known mobile targets and rectangle-only
weapons, OpenPW checks contact and reuses the ordered attack's range
adjustment with movement disabled. Other armaments retain the circle.

At (128, −148) the Euclidean distance is 195.67 pixels, outside
OpenRA's six-cell search (192 pixels). I checked the corners of the
mobile contact rectangles in [reach.yaml](../../mods/pw/rules/reach.yaml).
Among the four faction attackers using rectangle-only reach, only
Tyranos can exceed six cells. The maximum for Kelpa is 156.63 pixels,
for Velocis 127.44 and for BuildMan 122.64.

Only [Tyranos](../../mods/pw/rules/tyrano/units.yaml) enables
`ExtendHoldSearch`. On explicit Hold, OpenPW keeps the normal candidates
and adds mobile contacts outside the circle using the same CHR radius
and distance calculation as Hunt. The engine still checks visibility,
relationships, target types and priorities. We left Guard, pursuit,
building footprints and approach-only weapons unchanged. We did not
reproduce the original candidate ordering or tie breaks.

## Verification

I ran [combat-test](../../mods/pw/maps/combat-test/test.lua) on Null
with private Release builds under `.runtime/OPW-62/melee`. With the
prior melee sources and engine (`broadStock`, EN seed 45), only the
Kelpa (64, 32) and Tyranos (128, −148) hits failed. The test moves the
second Tyranos to its final stride position and verifies the offset
before issuing Hold. It checks the attacker's identity because nearby
units can damage the same target.

With the change (`extended`), all 509 checks passed on EN seeds 1, 45
and 48 and RU seed 45. Both seed 45 runs ended at tick 1876 with sync
hash −1404335806. Removing only the opt-in in a private copy
(`noExtension`) lost just the Tyranos hit. With the opt-in and ordinary
Defend in place of explicit Hold (`defendOnly`), the test confirmed
that the Tyranos did not hit beyond six cells. Both controls used EN
seed 45 and ended with hash 770059436.
EN seed 45 also passed combat-parity-test (159), unit-ai-test (156),
wildlife-test (58) and campaign-triggers-test (147) under `extendedControls`.
