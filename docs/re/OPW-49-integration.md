# OPW-49 campaign and Windows integration

On 2026-12-31 we compared the local candidate with `522e477`. We built the game changes through `86e95f4` in a private engine checkout. We built the Windows portable ZIP from a clean checkout of `bb71952` and tested it with the updated conversion checks in `d1415bf`. We used the Null platform and private profiles. We did not publish a release.

Evidence paths below start at `.runtime/OPW-49/`. **Candidate** means the `candidate-075` checkout. **Integration** means the `opw49-integration` worktree. W denotes a world tick.

## Mission results and INC-033

[OPW-48z](OPW-48z-integration.md) restored the results table. In OPW-49 we corrected the kill columns for wildlife and rooted plants, fitted Russian headings and the Continue label to the panel, and guarded against dismissing the table with input left over from battle.

| Check | Observation | Candidate evidence |
|---|---|---|
| Victory and defeat | We forced both outcomes at tick zero in 48 missions with each of the two UI languages. All 96 launches passed with 192 tables and one to eight player rows. We checked the left press and release on Continue for both outcomes. | `52i-sheets/results/summary.json` |
| Counters and input | For Demon 01 defeat we exercised combat, production, construction and berries. Primitive scored 9,137 and Demon scored 8,600. We tested the frozen snapshot, repeated keys and the 799/800 ms input boundary on Demon 01. The packaged build repeated four tables across the two languages. | `52i-sheets/results/`, `53o-final-sheets/results/summary.json` |
| Rooted plant | In Elf 07 we triggered a kill of Unit282 by Unit144. The building kill count rose by one, unit kills stayed constant and the score rose once from 11,300 to 11,800. | `53h-plant/elf-07-f2z58e34/stdout.log` |
| Loss without orders | Primitive 09 lost at campaign tick 2,308, W4616, seed 45, hash 872004405. The unmodified headless runner returned the expected loss code 1. Baseline and repeat matched all 12 trigger events. The profile and its timestamp stayed unchanged. | `53d-unaided/primitive-09/result.json`, `53j-p09-control/report.md` |
| Return to menu | For the UI check we replaced just the private headless loss exit with logging. In both UI languages on English maps we observed Lost and GameOver at the end of the unaided run. One Escape closed the overlay and exposed the same single visible mission menu. The probe issued no orders and left the map and progress unchanged. | `53r-p09-menu/{en,ru}/result.json`, `53r-p09-menu/Probe.cs` |

**INC-033 remains open.** These checks establish widget state and selected counters. We still need paired screenshots of both outcomes, a comparison of the eight statistics against original results, and a natural victory through dismissal and subsequent menu actions. The matrix does not establish 48 playthroughs. The historical v0.7.3-RU Primitive 09 loss came 92 world ticks later. This difference predates OPW-49 and its cause remains unknown. See Candidate `53e-p09-baseline/report.md`.

## Campaign, saves and briefings

- In Primitive 08 we wait for projectiles and mission triggers before declaring defeat while the chief is hidden. All four controlled cases matched expectations. A stranded force lost at tick 1,001 and a nonlethal final shot delayed loss until 1,021. A lethal shot allowed the chief to return and the mission to continue. A live passenger unloaded after impact. See Integration `52-final-p08/p08-tig9wii5/`.
- We serialize profile updates and preserve a win in a separate pending file if the lock times out. The next reader merges pending wins. The mission menu refreshes cached progress. All 13 packaged profile checks passed, including 49 wins after 12 rounds with four writers, lock timeout and preservation of damaged records. See Candidate `53k-build/profile.log` and [ProfileRetry](../../tools/tests/ProfileRetry/README.md).
- We forced a Primitive 01 win at campaign tick 4 in a private `campaign.lua`. That unlocked mission 02 and kept 03 locked. A second process saw the update after refresh. Defeat left 02 locked. With the same private script the packaged client verified the replay through W6625, hash 1894524365, with 2,209/2,209 orders and checksums and no progress write. See Candidate `52g-game/` and `53p-final-replay/receipt.log`.
- The converter writes optional picture markers outside the map rules to preserve map IDs. Missing or unreadable markers retain the fallback. We added 59 verified IDs for translated briefings and updated the Elf 01 speaker mapping. The [briefing probe](../../tools/tests/BriefingLocale/README.md) passed 616 base checks and 1,576 including two English map sets, covering 203 distinct IDs. See Integration `53-final-base.log` and `53-final-pair.log`.
- The Null hook adds the opening widget and checks its text, layout, initial picture, button and repeated Escape handling. We verified 96/96 native Russian openings and 16/16 English-source samples. The negative control rejected English input in native mode. The packaged client passed eight additional checks on freshly converted Primitive 01 and Demon 08 maps. Both UI languages retain Russian stories from a Russian source. See Candidate `53a-native/openings.log`, `53b-english/summary.json` and `53u-fresh-briefings/summary.json`.

## Build and portable checks

| Check | Result | Evidence |
|---|---|---|
| Release build and lint | Zero build errors. Existing CS9107 in PwDevilArmament.cs. YAML, explicit interfaces and conditional trait overrides passed. | Integration `52-final-build.log` and `52-final-check-*.log` |
| Map regression | 30/30 test maps exited 0 at seed -1590535724. | Integration `52-final-suite/summary.md` |
| Offline selection | 34 passed, one skipped for missing OPW29_EVENT_TRACE, 15 deselected. | Candidate `52l-offline/pytest.log` |
| Engine patch installation | 24/24 cases across 39 installer invocations and 30 paired reverse checks. | Candidate `52m-upgrades/log.txt` |
| Windows portable | All seven tests passed, including two clean command-line conversions. Each wrote 1,567 manifest entries and preserved the 32 sampled source hashes. RU retained the known campaign-select.yaml geometry warning. We did not change the shared layout. | Candidate `53k-build/clean-validation.log`, `53k-build/private-validation/*/conversion.json` |
| Translation regression | The old check expected Cyrillic inside Lua. Lua references Fluent keys. We now check the YAML title and first lines of the briefing, objective and ending in map.ftl for each Primitive mission. All 24 valid cases passed and 24 individual substitutions or broken references failed as expected. | Candidate `53k-build/clean-conversion.log` and `53v-text-controls/receipt.txt` |
| Private repack | With spaces and a trailing backslash in the path, the updater preserved 11 synthetic files on disk. Only battle-river entered the repack among those files. | Candidate `53n-final-repack/verify.py` and `pack.log` |

The clean archive `53k-build/dist/OpenPW-dev-075-bb71952-x64-winportable.zip` contains 474 files, including 127 mod files, just the menu map and default Support settings. It contains no converted game data or player profile. SHA-256 is `d7655e505395766427f28499f135801ece9b92c5d28b29ec3868fa84481e9739`. The inner executable reached the requested W100 limit in both languages with hash -720546615 and expected exit 2. See Candidate `53k-build/smoke/`. We did not exercise the outer GUI launcher or NSIS.

The CLI converter generates nine developer maps for tests. The GUI conversion disables them. Private repacks exclude those nine maps, two legacy cheat maps, campaign progress and pending or temporary profile files, logs, replays and mod metadata. A private repack can still contain settings, converted assets and other local files. Keep it private. Back up Support before updating an existing installation. Content mirroring can remove destination-only files. For rollback, test the earlier build in a separate folder with a copy of the backup.

## Other open comparisons

We left shore movement, melee contact and builder approach unchanged. The probes do not identify a common correction. We reproduced overlapping returns and completion of an attack after scripted hiding in the port. Original behavior remains unverified. See Candidate `49d-shore/`, `49e-melee/`, `49f-builders/` and `49g-returns/`, each with `report.md`.

The [OPW-56 follow-up](OPW-56-hidden-and-melee.md) covers occupied returns, prepared hits
and 16 direct melee encounters. It uses the House rectangle from the original record.

The missing event trace and the three missing historical AH11 replay ticks remain evidence gaps. See Candidate `49i-traces/report.md` and `49l-replay-tail/report.md`. Null cannot verify audio, pixels or the timing of picture changes in Russian Primitive 03 and Demon 08.
