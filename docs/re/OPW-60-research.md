# OPW-60 campaign research

We compared the English and Russian Pw.exe files at virtual addresses
0x4192a0..0x41940c, 0x422540..0x422927, 0x41f5f0..0x41f6ae and
0x41eddc..0x41edfa. The bytes match. We also read both Jw2_09.trc archives.
This is static evidence. We did not record original research orders live.

## Targets and timing

At original tick 1 the scheduler runs the active computer players. It then
visits slot (tick / 16) % 8 every 16 ticks. Both branches call 0x422540
after the worker pass and before production (0x41e670). We found two ways
to set persistent level-one targets in the 64-entry row at 0xec2f50.

* At 0x422580 the AI compares UPGRADE_BERY with the owned worker count.
  The default -1 at 0x41972b selects the desired worker count instead.
  The initializer clears the desired row at 0x419535..0x419547. The unsigned
  comparison includes equality, even zero against zero. The table at
  0x5495b8 selects gathering IDs 0, 11, 20 and 31 for Primitive, Elf,
  Tyrano and Demon. The race-specific worker IDs are 0, 16, 32 and 48.
* Production checks type 43 at 0x41f65f. Both archives give 24 at offset
  0x2cc of member 43. Below level one, the resolver returns 4 and the
  caller writes target 24 at 0x41ede5. The next research pass can request
  Mutant Morphosis. Seven converted maps in each edition request Mutants
  directly (Demon 08/10, Elf 08/09/12, Primitive 11, Tyrano 08).

The scan visits IDs 0 through 63 in ascending order. Thus when both Tyrano
goals are pending it considers gathering before Morphosis. Neither cost
sorting nor a general weapon and armour sequence follows from this code.
We counted 38 UPGRADE_BERY entries in each converted map set, all 16.
Direct references to UPGRADE and UPGRADE_EXP only identified initialization
and script handling. We found no basis for deriving more goals from them.

## Port and limits

[PwCampaignBotModule](../../OpenRA.Mods.Pw/Traits/BotModules/PwCampaignBotModule.cs)
checks targets before training and construction. It uses the current worker
plan, including the existing local bush estimate. It reserves ordered
producers and costs during that pass. A shortfall stops production for that
pass. The original resolver checks prerequisites before cash and checks
producer idleness after cash (0x422770). The port uses enabled queues,
buildable items and the existing building planner. It skips unavailable
rules, completed research, queued orders and passive players.

The port approximates the original active-list and actor-state checks with
owned actor order and queue availability. It uses the requested Mutant
deficit when production runs. It cannot reproduce the original's exact
per-unit production cursor or all resource debits. Research does not
implement the Mutant merge. Skirmish priorities remain separate.

## Verification

The initial [fixture](../../mods/pw/maps/campaign-ai-test/test.lua) failed
the three positive research checks before the change. The expanded test
passed 52 checks at W9927, seed 45, hash -478813960 in a private Release
build with Standard content and Null at 800×600. It checks a one-berry
shortfall, exact and unmet worker thresholds, the zero fallback, passive
players and delayed Morphosis. Campaign transport and wipeout passed.
Campaign triggers passed 123 checks at the suite's 1920×1080, W6866,
hash 244330438. Its camera checks failed at 800×600 and 1280×720 with
the same final hash. At 800×600 we reproduced those failures with research
disabled. This map does not load the campaign bot rules.
