# OPW-61 combat and automatic Cure

I compared EN and RU Pw.exe from [the OPW-60 analysis](OPW-60-defense.md).
The byte ranges [0x457730, 0x4578a9), [0x459510, 0x459527) and
[0x457b43, 0x457bf7) match.

## 5. Automatic Cure distance

At 0x45788b the passive routine calls 0x459510 on the two unit positions.
It accepts a distance equal to the Unicorn's 96-pixel range. The routine
adds the greater absolute axis distance to the other axis shifted right
by two. OpenPW now checks that distance for both the preferred ally and
the candidates in a bounding box, using PwHunter.OriginalDistance.

In elf-test, offsets (-77, -77) and (92, 20) measure 96 and 97 pixels.
The old circular scan healed the wrong flyer. The test allows for the
flyers' own slower regeneration. This change leaves manual targeting,
actor-ID tie breaking and passive cast phase unchanged.

The initial box ended at 3072 world units. The pixel calculation truncates
each axis, so 3103 units still measure 96 pixels. With this discrepancy
only the new fractional boundary check failed in elf-test. The box now
includes 3103 units and excludes 3104, matching the preferred target test.

At 0x457807 the routine reads the [live list](../formats/map.md) head
from 0x54abc0. It follows the next link at +0x1cc (0x457797 and
0x45789a). The unsigned branch at 0x45778a keeps the first candidate
on equal priority. Numeric slot order differs from traversal order in
all 48 converted EN maps. Demon I starts with slots 63, 79, 78 and 92.

`Maps.PlacedUnits` walks that list from JW2 +0x143c. The campaign
installer writes units in traversal order, and OpenRA's `SpawnMapActors`
creates them in map order with increasing IDs from `World.NextAID`.
Thus `ActorID` preserves the relative order of initially placed units.
We have not verified how the original inserts new units or reuses slots.

## 6 and 7. Guard and mobile contact

At 0x457b43 the zero reach flag selects rectangle overlap. The attacker
contributes twice its CHR offsets and dimensions, the victim once.
Strict separation on either axis fails. See [Kelpa bounds](OPW-59-guard.md#kelpa).

The noncampaign Guard path used only a circle. A Kelpa walked toward a
Powerman at (64, 32) pixels despite contact, but fired without moving
at (-64, 0) despite a gap. Both assertions failed before the change.
The group order now checks the current mobile opponent's rectangle when
choosing an approach and firing. This also covers an attack-move target
replacement. The tests cover Guard. They do not establish the original
pursuit duration. Buildings, hunting, approach-only weapons and the
stationary scan's circular upper limit remain unchanged.

## Verification

The private Release build passed combat-test (505) and elf-test (78)
on EN seeds 1, 45, 48 and RU seed 45. Both locales matched on seed 45,
with combat at tick 1876, hash 381348215, and Elf at tick 1496, hash
339826965. The melee change also passed EN seed 45 combat-parity-test
(159), wildlife-test (58), unit-ai-test (156) and campaign-triggers-test
(147). See .runtime/OPW-60/combat/opw61* for the initial checks and
.runtime/OPW-58/{cure61red,suite61edge,locale61edge} for the boundary runs.

## Hold and the outer search radius

We calculated these two cases from the mod rules and OpenRA source.
Offsets are target minus attacker in pixels. We did not run either
case as a new gameplay test.

* **Hold.** `PwHold.cs` sets the stance to `Defend`. In
  `OpenRA.Mods.Common/Traits/AutoTarget.cs`, `ChooseTarget` checks
  `arm.MaxRange()` when movement is disabled. A Powerman at (64, 32)
  lies inside the Kelpa contact limits of [−60, 68] on X and [−46, 58]
  on Y. At 71.55 pixels it passes the six-cell search but falls outside
  the 64-pixel radius of `CelberosFire` (`mods/pw/weapons/demon.yaml`).
  The moving Guard test above skips this stationary filter.
* **Outer search.** With the six-cell scan in `mods/pw/rules/defaults.yaml`,
  `ChooseTarget` calls `WorldUtils.FindActorsInCircle` before checking
  contact. For two opposing `tyrano-tyranos`, the CHR entry in
  `mods/pw/rules/reach.yaml` gives [−134, 136] on X and [−150, 129]
  on Y. At (128, −144) the rectangles overlap, but the squared distance
  between centres is 37,120 px², above the 192² = 36,864 px² limit.
  This example requires at least one unit between cell centres.

In the [original idle handler](OPW-57-hidden-and-melee.md), the calls
at `0x45d56e` and `0x45d60b` check contact through `0x457ac3` after
target selection. They establish neither the original search radius
nor a second weapon-distance check for Hold on the rectangle path.
