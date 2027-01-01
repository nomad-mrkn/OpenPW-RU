# OPW-67 parity summary

Wave OPW-67 on branch `candidate-075`, base `491d0d5` (merges 67q/67r/67s on
top of OPW-66). Integrated: merge `1039e38` (67q), merge `62e908d` (67s),
merge `491d0d5` (67r), then fallout lanes merge `1039e38..2bd9717`:
67t (`2983f08`), 67u (`487b7d7`), 67v (`738d6fa`), 67w (`a460ca1`).

## 67q — Cure priority, kelpa contact, acquisition (rows 5-7)
Commit `d20d68f`. YAML ScanRadius aligned to the original per-type table
0x6773e4 (default 8 cells; BlueElf slot = 9, verified EN/RU byte-equal on
0x6773e4..0x677484). Kelpa uses doubled rectangles with inclusive edges on
Hold contact for all factions; acquisition minimizes numeric priority with
`max + 2*quarter-axis` tie-break (corrects the 66n `x+distance` reading;
VA evidence 0x458ceb/0x458d96). No pursuit cutoff added. Doc:
`docs/re/OPW-67q-cure-kelpa-pursuit.md`. Gaps documented: Unicorn scan 160
vs cast 96, scaled lookup, slot reuse, Powerman six-cell exception.

## 67r — Demon spell dispatch + detectors (rows 10/25/26)
Commit `f010517`. Wounded Devil Rise death fixed to the original condition
HP <= max HP (0x479ea7 unsigned-above skip); spell/detector parity checks
extended. Detector demand (MudMan>>2)+1 confirmed against 0x418f40/
0x54aee4[50]/0xebaeb0/0x5477e4. Vanishing stays art-only. Doc:
`docs/re/OPW-67r-spells-detectors.md`. Open (runtime): cooldown +0xf4 shared
timer, 0x46c3a5 readiness oracle, Warlock producers, Guard priority.

## 67s — Campaign hunting, assembly, research (rows 13/14/18)
Commit `fe7065b`. Hunting ratio `100*strength(5)/(strength(3+4)+1) < SET_HUNT`
with mutual exclusivity; hunt target = nearest owner-8 non-building
(0x41d1c0). Assembly routing by target kind with radius 32*(count/2+8),
8-cycle timeout, state-7 air-gap via CanEngage (approximation flagged).
Research jump table 0x422758 (0 skip / 1 reserve at [player*4+0xec2f30] /
2-3 queue prereq / 4-5 skip / >5 order 0x4183b0); reserve write target
0xec2f30 and read 0xeb9950 re-verified by disassembly (EN/RU identical).
Doc: `docs/re/OPW-67s-campaign.md`. Open: helper semantics, strength writers,
difficulty variants, state-6 transfer.

## Fallout lanes (combined-merge regression fixes)
- 67t (`2983f08`): bot-modules + elf-test. The original dispatches Drop stone
  (branch 0x479c2a) at the opponent position immediately on readiness; added
  the missing `drop-stone` attack-spell branch. elf-test holds the fallen
  RedElf (HoldFire) so the Resurrect check is not perturbed by the new
  CHR-parity scan radius. Doc: `docs/re/OPW-67t-scanradius-fallout.md`.
- 67u (`487b7d7`): bot-medium. Assembly routing gate corrected from
  IsDropOff to IsBuilding — the original second cycle (0x41ccc3..0x41cd1e)
  accepts any building (mask 0x6773c4) when no main building exists; the
  first cycle only prefers types 0x60/0x70/0x80/0x90. Doc:
  `docs/re/OPW-67u-assembly-fallout.md`.
- 67v (`738d6fa`): ai-parity. Hunting quota must re-evaluate recruits when
  prey appears later: the original gates assignment on the prey flag
  [player*4+0xec2a90] (writer 0x41d1c0) and re-runs on later passes; without
  prey, units stay in the home roster. Restored the `if (!prey) return;`
  gate removed by 66m. Doc: `docs/re/OPW-67v-hunting-quota.md`.
- 67w (`a460ca1`): campaign-triggers camera assertions made relative to the
  start-of-test camera anchor instead of absolute world coordinates, removing
  the constant headless viewport/UI-bar Y offset (+2560 px) from the checks.
  Simulation untouched. Doc: `docs/re/OPW-67w-camera-asserts.md`.

## Combined regression (`.runtime/OPW-67/regression-final/`)
Release build 0 errors; check-yaml 109/109; EN suite 30/30 PASS seed 45;
RU matches 10/10 PASS with EN==RU on every map. Accepted baselines:
campaign-ai W11493/458648171, combat W2335/650101007,
unit-ai W4375/-793006164, bot-medium W2950/-857506203,
bot-modules W3575/-1859637758, spells W1937/237408165,
demon W938/1271072090, campaign-triggers W6866/-1397837124,
ai-parity W6602/324188589, event-announcements W2061/-934624108
(lockstep runner — uncapped wall-clock cooldown made this map
nondeterministic; cooldown itself is original parity behavior).

## Tracker status after OPW-67
- Rows 5, 6, 7, 10, 13, 14, 18, 25, 26: implemented and tested (EN/RU
  identical) with documented runtime limits.
- Rows 8, 9, 19, 20, 21, 22, 23, 24: unchanged from OPW-65/66 (Tested).
- Row 17: evidence recorded (65f), runtime orders required.
- Row 4: statically resolved (66l), runtime scenario trace open.
- Rows 27-30: rules resolved statically (66j), runtime captures required.
