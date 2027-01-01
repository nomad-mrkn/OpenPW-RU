# OPW-60 gameplay differences

We carried over 24 items from [OPW-59](OPW-59-parity.md) at `249a18b`.
We implemented and tested five specific behaviors. Thirteen items have
partial fixes and six remain open. Each row counts once. We compared the
local EN and RU data and inspected the original code. We ran the mod on
Null. We did not capture new frames or orders from the original games.

| # | Topic | Status | Change and remaining work |
| ---: | --- | --- | --- |
| 4 | [Kalma](OPW-60-campaign.md#item-4-kalma) | Open | P10 and P11 use the eagle for guidance and sight. We found no player summon order. |
| 5 | [Automatic Cure](OPW-60-combat.md) | Partial | Skip machines when reusing a manual target. Actor ID still breaks priority ties in place of the original slot. |
| 6 | [Kelpa](OPW-60-combat.md) | Partial | Require asymmetric rectangle contact while stationary. Building contact and the outer scan radius still need comparison. |
| 7 | [Other melee](OPW-60-combat.md) | Partial | Check known mobile pairs before stationary attacks. Moving acquisition, pursuit and disengagement remain open. |
| 8 | [Static Food](OPW-60-obi.md) | Tested | Import 23 portions and remove uncollected Food on the first global pulse. We checked placement and decay. |
| 9 | [Story objects](OPW-60-obi.md) | Partial | Place four objects in D02, P07, E05 and T12 without automatic proximity collection. Script interactions need further checks. |
| 10 | [Spell keys](OPW-60-combat.md) | Tested | With default bindings the Blue Elf uses D for learned Drop stone. G retains Guard. We tested the conflict before and after learning and with low mana. |
| 13 | [Campaign hunting](OPW-60-campaign.md) | Partial | Remove transferred members from waves and avoid assigning hunters as guards. Home membership and strength remain estimates. |
| 14 | [Campaign assembly](OPW-60-waypoint.md) | Partial | Score ten ground route positions by spiral clearance. Arrival, timeout and air routes still differ. |
| 15 | [Campaign targets](OPW-60-campaign.md) | Partial | Use one opponent for counter production, strength comparison and launch. Ranking and later target selection remain heuristic. |
| 17 | [Campaign defense](OPW-60-towers.md) | Partial | Track four alarms for worker and building damage. Tower orders, allied support and fallback recruitment remain open. |
| 18 | [Campaign research](OPW-60-research.md) | Partial | Request gathering and Tyrano Morphosis before production. Other targets and the exact producer order remain open. |
| 19 | [Expansion](OPW-60-skirmish.md) | Open | Found writes to SET_NEW_BASE_BERY but no consumer that establishes the expansion delay. |
| 20 | [Production tiers](OPW-60-skirmish.md) | Open | Decoded the faction lists and additive demand. The bot still uses weighted production. |
| 21 | [Attack counter](OPW-60-skirmish.md) | Open | The original counts successful allocations. The port lacks an equivalent event for offensive squads. |
| 22 | [Skirmish defense](OPW-60-defense.md) | Partial | Recruit near the attacker after worker or building damage. Persistent alarms and allied support remain open. |
| 23 | [Skirmish hunting](OPW-60-skirmish.md) | Partial | Assign recruits by strength and wait for prey before recording a decision. Home radius and eligibility remain approximations. |
| 24 | [Skirmish assembly](OPW-60-waypoint.md) | Open | Traced the route and waiting counter. The stock squad manager lacks a public gathering transition. Only campaign ground squads use the new search. |
| 25 | [Detector demand](OPW-60-skirmish.md) | Partial | Rank and retain one opponent and cap merger inputs. Exact posts, temporary absence and tie order need observation. |
| 26 | [Demon spells](OPW-60-botspells.md) | Partial | Enable Stone curse and Rise death on Easy and Medium. Warlock spells stay off pending evidence of dispatch. Timing remains approximate. |
| 27 | [Weapon casts](OPW-60-prefix.md) | Tested | Play the five cast sequences at the initial position. Check the first frame and duration after shooter removal. |
| 28 | [Bubble](OPW-60-bubble.md) | Tested | Select one of three sizes, loop nine frames and finish at the twelve-frame limit after release. |
| 29 | [Alien3](OPW-60-alien.md) | Tested | Launch weapon 42 and resolve impact and damage on the first projectile update. The visible launch frame in P08 still needs comparison. |
| 30 | [Demon I recap](OPW-60-recap.md) | Open | The sample timestamps cannot establish a constant one-pixel shift. Compare paired frames from a shared timer origin before adjusting positions. |

## Campaign compatibility

The [conversion checks](OPW-60-obi.md) covered 48 missions per edition.
The six affected maps are P03, D05, D02, P07, E05 and T12. Keep the old
maps for saves and replays that refer to those IDs. Reconvert into a new
directory to obtain the placements. The installer accepts older maps.
We retained the old EN-source briefing aliases and verified all six new
translated openings. We did not change the installed release.

## Combined verification

We rebuilt Release at the source state of `f994b80` in a private engine
tree. The build emitted the existing CS9107 warning in PwDevilArmament.
Both interface checks passed. YAML validation covered 109 maps with no
warnings or errors. We also ran the effects conversion in each edition
without changes to the generated sequence definitions.

All 30 EN test maps passed with seed 45 at 1920 × 1080 on Null. We
checked the success marker and final state in each log. Seven RU runs
matched the corresponding EN world tick and sync hash. Campaign AI
also passed on EN seeds 1 and 48. Local logs are under
`.runtime/OPW-58/suite60final` and `.runtime/OPW-58/locale60final`.

| Map | Checks | Tick | Seed 45 sync hash in both locales |
| --- | ---: | ---: | ---: |
| ai-parity-test | 15 | 6602 | -344534614 |
| bot-modules-test | 25 | 3575 | 533267651 |
| campaign-ai-test | 55 | 9927 | -1737219032 |
| combat-test | 501 | 1876 | 2089744246 |
| elf-test | 76 | 1496 | 181237468 |
| spells-test | 376 | 1937 | 1093181476 |
| unit-ai-test | 156 | 4129 | -1382581306 |

Before the final skirmish hunter change, we also ran P01 and P09 with
Standard EN content, seed 45 and no player orders. The loss triggers
fired after four waves at world tick 5512 and eleven waves at 5268,
respectively. The runner reported the expected campaign losses with exit
code 1. Neither mission timed out. These checks establish that the
scenarios finish. We did not measure balance against the original.
