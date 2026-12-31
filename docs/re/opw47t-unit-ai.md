# OPW-47t unit targeting, aggro, chase and wild behavior

Offline lane (no desktop launch). Compiled from the OPW-47i data DB, the
OPW-47j `.chr`/`JW2_12` extraction, the raw `Jw2_09`/`Jw2_12` manifests and
records, and the candidate rules/code at base `412665d` (`candidate-075` at
dispatch). Receipt and verifier live under `.runtime/OPW-47k-lane-unit-ai/`.

## Source parameter table

`Jw2_09.trc` has 170 entries: 119 populated type records and 51 one-byte
`Null` placeholders. Kinds (`0x14c`): 53 kind 0 (units), 21 kind 1 (wild),
45 kind 2 (buildings/non-combat). Hunt priority (`0x1c0`) values across the
119 records are 50, 75, 100 and 150. Every actor's `0x19c` radius, `0x198`
sight, `0x1b0`/`0x1b4` ranges, `0x1ec`/`0x1f4`/`0x1f8` flags and weapon
target mask (`Jw2_12` `0x154`) are in the receipt's `parameter_table`.

There are 25 wild actor rules in `mods/pw/rules/wild.yaml`: 18 skirmish
creatures (slots 64-81), 3 aliens (83-85) and 4 plants (160-163). Slot 164
(`Alien4.chr`, kind 2, attack 0) has no rule, matching `docs/game/wild.md`.
Campaign placements (`campaign.json`) put every wild placement on owner 8
(Creeps); P08 places 34 Alien1, 13 Alien2 and 5 Alien3; E07 places 62
DemonFlower, 87 Poisonous, 15 NoxiousWeed and 24 Treant.

## Fixed divergences

1. `wild-tyranosaurus` and `wild-dilophosaurus` had a `DetectCloaked` trait
   marked as a mod change. Every wild record has `0x1f8 = 0`; the inherited
   trait was removed from both rules.
2. `Alien3Hit` used by `wild-alien3` inherits `^Melee` (`ValidTargets: Ground`),
   but `JW2_12` record 42 has target mask 31 (ground, building, hover and air).
   The weapon and its damage warhead now accept Ground and Air.

## Audited matches

- All 39 actors carrying `PwHunter` resolve to a radius equal to CHR
  `0x19c` x 32 world units (including the default `8c0` users and every
  per-actor override).
- All 21 CHR kind-1 wild actors carry `PwHuntPrey` with priority equal to
  `0x1c0`: predators/aliens1-2 = 75, herbivores = 100, Alien3 = 50. The four
  kind-2 plants have no `PwHuntPrey`; they are auto-targeted through their
  `Predator` target type.
- Wild HP, armour, sight, meat amount, respawn delay
  (`2 * (death steps + 0x13d0 + 0x18c)`), movement speed, alien no-meat/no-
  respawn/no-flee exclusions, predator 3-cell scan and root/8-cell (7-cell
  Treant) plant range agree with the 47i/47j records.
- The six static CHR detectors (slots 5, 22, 38, 51, 106, 131) and four
  invisible records (22, 50, 51, 106) match; the researched StoneTower,
  Bubble and Volcano detectors remain gated per `docs/game/rules.md`. The
  Chief's morale aura is `0x1f8` bit 8 with a 9-cell (`0x19c`) range.
- Hunt order behavior follows the retained evidence: pickup path first with a
  6-cell (`0xc0` px) box, then kind-1 prey ordered by `0x1c0` priority and
  distance, `0x19c` search radius, arm on click, retain through Move, Patrol,
  Guard and Hold, clear on resolved Attack/AttackMove / ForceAttack/AssaultMove.
- Guard and Hold are implemented by `PwHold`/`PwHold.GuardOrderID`: both stop
  the current activity; Hold sets Defend (in-range fire, no pursuit) and Guard
  sets AttackAnything (pursuit, stays at the combat position); the next order
  restores the previous stance. The command panel places Hold in slot 3 and
  Guard in slot 4 (one-based slots 4 and 5), matching the retained stock
  panel observation.

## AutoTarget/AutoTargetPriority audit

Candidate policy values were checked for `^Melee`, `^Ranged`, `^AirAttack`,
`^Defense`, `^WildPredator`, `^WildAirPredator`, `^WildPlant` and the
campaign overrides. Skirmish ground/ranged units use scan radius 6 cells,
intervals 6-16, AttackAnything, Ground/Air valid, Wild invalid, Enemy
relationship, plus Predator at priority 1. Wild predators/plants and Alien3
use scan 3 (plants omit ScanRadius, using weapon range) and AttackAnything.
Campaign maps apply `^Melee` intervals 3-4, add Structure at priority 0 and
exclude Structure from the default priority, and override Skeleton 7,
Velocis 3, Giant 10 and KingDemon 10. Skeleton and KingDemon equal their CHR
`0x19c` cell counts (7 and 10); Velocis (3 vs CHR 7) and Giant (10 vs CHR 8)
do not match any source field and remain unproven candidate policy. Chief has
no unit-specific scan override (campaign `^Melee` gives intervals 3-4, scan 6,
while CHR `0x19c` 9 cells drives `PwHunter` and morale). Human `^AirAttack`
units fall back to the engine's Defend initial stance (AI AttackAnything);
the original stance table is not in the records.

## Headless scenarios

`mods/pw/maps/unit-ai-test` (131 checks, marker `UNIT AI TEST PASS`) places
controlled actors and steps the world through: effective rule values, idle
acquisition at 6 vs 7 cells and friendly-target exclusion, damage retaliation
beyond scan radius, chase and reacquisition, Hold (no pursuit, in-range kill)
and Guard (pursuit, stays after kill), Hunt survival/clearing orders, prey
priority/distance tie-break and the exact 192 px BuildMan radius boundary,
6-cell pickup vs 7-cell rejection, pickup-before-prey, post-kill meat pickup,
flee <= 2 cells and predator fight-back, predator 3-cell threshold, rooted
plant 8-cell range and 9-cell exclusion, auto-targeted plants, Alien1 attack
and Alien3 air-target attack. Existing `wildlife-test`, `combat-test`,
`primitive-test` and `crowd-test` also pass on the same tree.

## Remaining live-only unknowns

- Unprovoked acquisition scan radius/intervals for every unit class, and the
  exact firing/disengagement/chase spans (`docs/game/rules.md` states they need
  separate observations). Live plan: matched stock/candidate placements at
  1..12 cells, record first attack-order tick and position; include the four
  campaign overrides.
- Guard/Hold for units other than the observed Jarrmyn trial, event timing,
  and any return after the 290 observed ticks. Live plan: repeat the Stage I
  scout lure, record click tick, acquisition, kill and idle positions, then
  issue a Move; also check whether a friendly escort exists.
- Hunt scan cadence (`ScanInterval` 32 original ticks), unreachable/give-up
  window (500 ticks), actor-ID tie-break and exact meat yield/pickup timing.
  Live plan: paired kill trace recording death, meat spawn, retrieval and
  carried amount; unreachable item cadence probe.
- Predator chase beyond its 3-cell acquisition radius and plant/alien behavior
  under live campaign input. Live plan: same controlled placement trace in
  P08/E07 and a skirmish map with visible and invisible targets.
- Air unit initial stance and flee direction distribution/roar RNG sampling.
