# OPW-61 gameplay differences

We followed up all 19 outstanding rows from [OPW-60](OPW-60-parity.md)
at `841d1d2`. We changed specific behaviors in 16 rows and checked
three against the supplied game data without adding a new mechanic.
A passing regression covers the stated behavior. Each row still lists
a limit on what we can conclude about the original.

| # | Topic | Work in this round | Remaining question |
| ---: | --- | --- | --- |
| 4 | [Kalma](OPW-61-items.md) | Checked the allied owners and scripted guidance in P10 and P11. | No evidence for a player summon command. |
| 5 | [Automatic Cure](OPW-61-combat.md) | Use the original distance for selection and retention, including the fractional pixel at the boundary. Confirmed initial roster order. | Ordering after creation and slot reuse, passive cast phase. |
| 6 | [Kelpa](OPW-61-combat.md) | Guard respects asymmetric contact on both sides of a mobile opponent. | Hold acquisition and building contact. |
| 7 | [Other melee](OPW-61-combat.md) | Recheck mobile contact when an attack move changes targets. | Outer search radius, pursuit and disengagement. |
| 9 | [Story objects](OPW-61-items.md) | Checked the four static objects and two scripted spawns in both editions. | Collection effects and live movement through those areas. |
| 13 | [Campaign hunting](OPW-61-campaign.md) | Exclude six types from automatic recruitment using the level flag. | Exact strength, team states and neutral prey gate. |
| 14 | [Campaign assembly](OPW-61-campaign.md) | Require the full ready squad inside the inclusive radius, redirect idle stragglers. | Readiness, air routes and timeout schedule. |
| 15 | [Campaign opponent](OPW-61-campaign.md) | Retain one opponent, prefer main buildings, switch after elimination. | Native target flags, offsets and ordering. |
| 17 | [Campaign defense](OPW-61-campaign.md) | Use original distances for merging alarms, finding threats and returning guards. | Towers, allies and fallback recruitment. |
| 18 | [Campaign production](OPW-61-campaign.md) | Reserve upfront training cost before issuing a building order in the same turn. | Research goals and producer order. |
| 19 | [Expansion](OPW-61-skirmish.md) | Identified the script comment about 10 percent of berries remaining. Kept the current timing. | Baseline amount, area and executable reader. |
| 20 | [Production tiers](OPW-61-assault.md) | Prefer missing units in the three opening tiers, including queued units in totals. | Native training sequence and START timing. |
| 21 | [Attack counter](OPW-61-assault.md) | Count new ground attacks and switch to per-type counter demand with an increasing bonus. | Original attack strength gate and script update schedule. |
| 22 | [Skirmish defense](OPW-61-skirmish.md) | Keep four alarms across scans and recruit defenders after the initial hit. | Native guard state, recruitment limits and allied support. |
| 23 | [Skirmish hunting](OPW-61-skirmish.md) | Apply the type flag and release hunters assigned to ground attacks. | Home radius and state transitions. |
| 24 | [Skirmish assembly](OPW-61-assault.md) | Gather ground assaults en route to a building, with an eight-update wait limit. | Native path, readiness checks and elapsed wait. |
| 25 | [Detector posts](OPW-61-skirmish.md) | Release absent detectors. Restore roles, escort leaders, clocks and opponents after loading. | Post geometry, tie order and full simulation continuity. |
| 26 | [Demon spells](OPW-61-spells.md) | Remove generic encounter and recast delays for Stone curse and Rise death. | Frame of execution and Warlock dispatch. |
| 30 | [Demon I recap](OPW-61-recap.md) | Advance one pixel after a stalled frame and sample the page clock once. | Paired frames with a shared clock origin. |

## Scope

We used the supplied EN and RU files for data and code comparisons.
We ran OpenPW on Null with private support directories. We did not
capture new original-game frames or replace the installed release.
The bot changes require the [engine patch](OPW-61-assault.md).
Old saves omit attack counts and assignments and can repeat opening
behavior. In two [save comparisons](OPW-61-skirmish.md) we restored
detector assignments, but the simulations later diverged. One pair
issued different production orders before a cost difference at world
tick 1207. In the other, RedElf 47 moved 73 world units farther along
X after loading at tick 1339. We have not isolated either cause.

## Combined verification

We built Release from the source now in `1e75232` with the patched
private engine. The build reported the existing CS9107 warning.
Both interface checks passed. YAML validation covered 109 maps with
zero errors and warnings. ShellCheck, the shell syntax check and
PowerShell parsing passed for the engine installation changes.

All 30 EN test maps passed at seed 45 with Standard content on Null
at 1920 × 1080. We checked the success marker and final tick and hash
in each log. All 15 additional runs passed. Eight RU runs matched both
EN numbers. We repeated campaign-ai-test on EN seeds 1, 17 and 48,
and ai-parity-test and elf-test on EN seeds 1 and 48. The local log
directories are `.runtime/OPW-58/suite61hunt` and
`.runtime/OPW-58/locale61hunt`.

| Map | Checks | World tick | Seed 45 hash in EN and RU |
| --- | ---: | ---: | ---: |
| ai-parity-test | 18 | 6602 | 2011363417 |
| bot-medium-test | 11 | 2950 | -1556722407 |
| bot-modules-test | 28 | 3575 | -1618522916 |
| campaign-ai-test | 61 | 11238 | 548301307 |
| combat-test | 505 | 1876 | 381348215 |
| elf-test | 78 | 1496 | 339826965 |
| spells-test | 376 | 1937 | 1093181476 |
| unit-ai-test | 156 | 4129 | -1382581306 |

The separate [destroyed-target scenario](../../tools/tests/Elf09Melee/README.md)
passed at seed 45 with retired, redirected and survived all true.
This checks the isolated engagement. The historical Elf 09 map revision
was not part of this test. BriefingReveal passed the crawl and text
checks. We checked all 48 conversions and the hunter flags in both
editions, and matched the native army tables. The raw skirmish script
check covered 28 instructions and 20 opcodes per edition. We did not
have the archived OPW-47i and OPW-47n exports for the additional checks.
