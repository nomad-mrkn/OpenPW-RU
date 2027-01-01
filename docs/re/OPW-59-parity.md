# OPW-59 gameplay differences

We reviewed 31 items against the source at `8beaa5c`, the local EN and RU
data and earlier observations of the original. The table counts each item
once. **Tested** covers the specific change described. **Partial** means
we changed gameplay but still have a known approximation or an untested
branch. **Existing** means the starting revision already covered the claim.
**Open** means we still need evidence or implementation.
We tested six changes, made six partial changes, confirmed one existing
behavior and left 18 items open.

| # | Topic | Status | Result or next check |
| ---: | --- | --- | --- |
| 1 | Guard | Existing | G and D issue Guard without a target. We checked button order and pursuit after a kill. |
| 2 | Hold | Tested | H clears pending Attack targeting. Guard clears Patrol targeting. |
| 3 | Chief morale | Tested | Only types with flag 0x400 receive the attack bonus. We tested allied fighters, BowMachine and the Chief. |
| 4 | Kalma | Open | P10 and P11 place the eagle. No training or summoning entry establishes a player command. |
| 5 | Automatic Cure | Partial | The Unicorn picks the lowest living type priority. Actor ID approximates the original slot order on ties. Manual orders retain priority. |
| 6 | Kelpa | Partial | Direct attacks use rectangle contact on mobile targets with known bounds. Building and scan rules still differ. |
| 7 | Other attack ranges and pursuit | Open | Measure approach, target acquisition and disengagement separately for mobile targets and structures. |
| 8 | Static Food | Open | The OBI check locates 23 items in two sections. Establish first-pulse decay before importing them. |
| 9 | Quest pickups | Open | Four active objects use three item IDs. Identify pickup eligibility and effects separately from trigger-created items. |
| 10 | Spell keys | Partial | Added the missing 14 spell bindings and Fall out. Guard retains D on Blue Elf unless the player rebinds it. |
| 11 | Production keys | Tested | Added contextual keys for 43 units, four items and 97 research levels. We tested representative orders and checked the full binding inventory. |
| 12 | Campaign AI timing | Tested | Every bot acts on tick one. Thereafter one of eight slots acts every 16 original ticks. |
| 13 | Campaign hunting | Partial | Use strength at assignment and avoid issuing hunt and attack together. The roster and strength calculations still approximate the original. |
| 14 | Campaign assembly | Partial | Use a ground route, squad-size radius and idle member checks. Air groups can leave the gathering point. Exact paths and later P01 waves still differ. |
| 15 | Campaign targets | Open | Verify enemy selection and the target table at 0x00ebc3f0. |
| 16 | Campaign casters | Tested | ManaSpread and Warlock count toward army strength and join the squad. |
| 17 | Campaign defense | Open | Locate tower decisions, alarm points and position search in observed orders. |
| 18 | Campaign research | Open | The known gate controls eligibility. Research order and timing remain unknown. |
| 19 | Skirmish expansion | Open | Identify how the original uses SET_NEW_BASE_BERY before changing the expansion delay. |
| 20 | Production tiers | Open | Map the 10/5/5 counts to faction units and attack transitions. |
| 21 | Counter units | Open | Establish the attack count that changes production weights. |
| 22 | Skirmish defense | Open | Reproduce alarm retention, allied threat strength and defense squad dispatch. |
| 23 | Skirmish hunting | Open | Verify when units join the roster and which units contribute to the ratio. |
| 24 | Skirmish assembly | Open | Trace the 70 percent waypoint, wait and departure on obstructed routes. |
| 25 | Detector demand | Partial | Easy and Medium count one opponent's MudMen. Opponent selection and posts remain heuristic. |
| 26 | Demon bot spells | Open | Added a safety test. The original's targets, timing and caster production remain unknown. |
| 27 | Weapon frames | Open | Identify where and when the four pre-flight sequences play. Check CelberosFire separately. |
| 28 | Bubble | Open | Trace the selection and repetition of the three candidate 12-frame groups. |
| 29 | Alien3 | Open | Check projectile creation and impact in P08. Air damage alone cannot establish the animation. |
| 30 | Demon I recap | Open | Compare elapsed times from the first recap frame. The existing samples do not justify a constant one-pixel shift. |
| 31 | Finale on first launch | Tested | Finish the setup prompts before opening Single Player. Six Null routes cover prompt combinations and mission continuation. |

## Character data

We compared both editions of `Jw2_09.trc` using the [CHR layout](../formats/chr.md).
The 33 types with bit 0x400 at 0x1f4 include four equipped Primitive variants
that inherit the base fighter's morale. Before the change, identical
BowMachine shots dealt 93 and 141 damage without and with a Chief. A Chief
struck another Chief for 80 instead of 40. The regression checks compare
the two shots and the exact damage in allied duels.

The Chief's 0x1f0 mask is 1. Bit zero selects Fall out in `Jw2_11`. None
of the 18 nonempty building training lists at 0x284/0x288 contains type 14
in either edition. These observations leave scripted summoning unresolved.

The Cure lookup at 0x677408 is 0x1c0 bytes from the type base 0x677248.
The [Elf test](../../mods/pw/maps/elf-test/test.lua) distinguishes this
priority from distance and missing HP. Brachiosaurus has flags 0x3f8
and priority 100. Restoring its living flag also changes kill points.
In the [Demon test](../../mods/pw/maps/demon-test/test.lua) a Devil with
100 HP now reaches 475 after killing the 1500 HP animal.

## Supporting reports

- [Position orders and Kelpa](OPW-59-guard.md)
- [Static campaign objects](OPW-59-obi.md) and [contextual keys](OPW-59-items-input.md)
- [Campaign AI](OPW-59-campaign-ai.md) and [aircraft orders](OPW-59-flight.md)
- [Skirmish decisions](OPW-59-skirmish.md)
- [Weapon effects](OPW-59-effects.md)
- [Recap and campaign continuation](OPW-59-continuation.md)

## Integrated checks

We rebuilt Release in a private engine tree and used Null with separate
profiles. All 30 EN test maps passed on seed 45. Seven RU runs on the same
seed matched the EN final tick and sync hash for primitive, elf, demon,
combat, spells, AI parity and campaign AI. Campaign AI also passed on seeds
1 and 48. Seed 1 ended at world tick 10182, beyond the earlier 10000-tick
runner limit. We allowed 25000 ticks for these checks. Both engine
interface checks passed. YAML validation covered 109 maps without warnings
or errors. The build still emits CS9107 in PwDevilArmament.

Before the final skirmish map-cap change, we exercised five EN missions
on seed 45. T01 won at mission tick 839 with 16 Move orders. With no
player orders P01, P09, E03 and E10 ended in defeat at world ticks
5266, 4668, 5568 and 15990 respectively. These observations check that
the missions can finish. They do not establish difficulty or timing parity.
No desktop capture or installed release update formed part of this run.
