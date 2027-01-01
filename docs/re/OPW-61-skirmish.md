# OPW-61 skirmish AI

## 19. Expansion

Line 31 of the EN and RU CP949 scripts in Jw2_14/Ai_00.txt says
“prepare for expansion when 10% of the berries remain.” Both scripts
have SHA-256 a4719fbb08c43cac0be936b62786a1d6c0df3d3edcd27ebd9815000e02c33caa.
The raw parity test checks the comment alongside the effective argument.
Both language copies passed with --raw-only. The same run exposed an
obsolete assertion excluding all Demon spells. The test now checks
Stone Curse and Rise Death on both bot levels.

I repeated the [original PE check](OPW-60-skirmish.md). The ten literal
references to 0xeb9450 in .text start at 0x41949c and end at 0x419c65,
in the initializer and script handlers. The comment supplies the unit
but leaves the baseline amount and resource area unspecified. An indirect
consumer remains possible. I kept the mod's expansion timing unchanged.

## 22. Defence

### Evidence and scope

The damage paths documented in [OPW-60](OPW-60-defense.md) record
the attacker's location for worker and building hits (0x41dde0 and
0x41de40). Each owner has four slots. The bot updates the first point
less than 256 original pixels from the attacker, or uses the first
free slot. A scan still counts a threat at exactly 256 pixels. Both
comparisons use PwHunter.OriginalDistance.
When all four slots are occupied, a distant fifth hit cannot displace one.

Skirmish now retains these points across scans. It responds immediately
to the attacker, then evaluates nearby enemy units on each defence scan.
An empty area releases the slot and its guards. The scan compares the
campaign strength estimate for the guards and nearby threats. Below
parity it recruits toward twice the threat (0x41d795 and 0x41d920).
Only idle recruits qualify. Active hunters, posted detectors, cargo
carriers, assault and rush squad members and guards at other points
stay out of the recruitment pool.

### Remaining differences

The mod retains the configured recruitment radius and guard cap (14 cells
and six by default), proactive predator checks and direct attack orders.
The first response estimates the attacker alone. The scan uses the
nearest enemy as the direct target and approximates hostile wildlife by
attack capability. This differs from native type flags and state 18
movement to the alarm point. The skirmish module cannot prevent another
module from assigning a guard later.

### Private headless checks

In bot-modules-test a distant enemy hits a worker once. A new HoldFire
Powerman arrives after the hit, within recruitment range. At tick 180
the test checks that he moved toward the enemy. The fighter from the
separate damage-filter check leaves before the worker hit so the two
remaining guards exercise both ends of the recruitment radius.

Before the change only this new check failed (EN seed 45, 1/26).
Afterwards bot-modules-test passed 26/26 on EN seeds 45 and 1 and RU
seed 48. ai-parity-test passed 15/15 on EN seed 45. These runs do not
isolate four-slot saturation or exact distance boundaries.

## 23. Hunting during ground attacks

The [hunting dispatch](OPW-60-skirmish.md) counts states 3 and 4 as
home strength and state 5 as hunting strength. The [assembly and attack
states](OPW-60-waypoint.md) are 10 through 12. Distance alone could
leave an attacking Knight on Hunt when fighting near the Sanctuary.
The hunting scan now clears Hunt on members of valid Assault and Rush
squads and excludes them from both sums and recruitment. Members can
qualify again after leaving the squad. Other roles still use the
14-cell approximation. The threshold and scan interval are unchanged.

After the meat pickup in bot-modules-test, six more Knights join the
original two against a nearby enemy Sanctuary. The test observes a
ground attack, requires at least six Knights near home after a scan,
and checks that none of those nearby still hunt. Before the change
only the latter check failed (EN seed 45, 1/28). After the change
bot-modules-test passed 28/28 on EN 45, EN 1 and RU 48, and
ai-parity-test passed 16/16 on EN 45.

## 25. Detector posts

The new ai-parity-test case removes a living DeathEye from the world
after the Easy bot posts it. A spare starts at (29, 29). Before the fix
the first detector retained the home role and the spare stayed away
(EN seed 45, 1/16 failed). The scan now releases absent detectors and
their escort targets before filling posts. This tests temporary removal
directly without assuming the unit can board a particular transport.

After the fix ai-parity-test passed 16/16 on EN seeds 45 and 1 and RU
seed 48. bot-modules-test passed 26/26 on EN seed 45.

### Detector state on load

ModularBot skips bot ticks while replaying orders from a save. At
841d1d2 the MedPrim detector clock resumed at 1 instead of 286 after
saving at world tick 285. In bot-medium-test this advanced the first
Revolver's home assignment from tick 1100 to 1085. The earlier build
also had other differences from tick 292, so the detector clock alone
cannot explain all divergence.

The detector now writes its elapsed ticks, occupied posts and current
escort leader under the active squad manager's optional PwDetector
key. This keeps the manager's existing game-save index. On load the
module accepts live, present, same-owner actors and checks detector
eligibility. A save without this key has no detector state to restore.

### Two save and reload comparisons

I adapted `tools/tests/BotSaveCadence` in a private runtime for
`bot-medium-test` with OPW-61 tier rules, EN seed 45 and the Null
platform. Each pair used separate profiles for the continuous game and
the reload. I paused the continuous game to match the reload pause.
Record counts include paused frames. Actor snapshots cover IDs, types,
owners, positions, HP and activity names. The RNG comparison covers
the last shared random value, not the bot's local random stream.

#### Before escort assignment

I saved at world tick 285, network frame 96. Both runs resumed at
tick 291, frame 99.
Before the change the loaded game lacked the two Elf posts on tick 286.
Revolver 78 was flying on tick 1090 while its counterpart remained idle.
After the change both runs had clock 286 and Pixies 69 and 70 at Home
and Edge on tick 286. Both assigned Revolver 78 on tick 1100.

All 2,042 detector records matched from tick 286 through 1300, including
paused frames. Both runs assigned Pixie 81 to escort actor 46 at tick
1300. The save predates this escort, so this case does not test loading
an existing escort target. Actor snapshots, actor counts and shared RNG
matched through tick 1300. Economy and world hashes diverged at tick
1207. In the two replay files, network frame 405 contains different
`StartProduction` orders for the same MedPrim Powerhouse (actor 12).
The continuous run ordered `primitive-giant` and the reload ordered
`primitive-powerman`. This identifies a production difference at the
first spending mismatch. PwUnitBuilderBotModule uses `world.LocalRandom`
for weighted choices. The probe did not record the candidate weights
or local random draws, so the reason for the different orders remains
open.

#### With an active escort and saved opponents

I repeated the comparison after the build gained opponent persistence.
I saved at tick 1311, frame 438. Both runs resumed at tick 1317,
frame 441. At the first tick after reconstruction (1312), both runs
had the same assignments.

| Player | Opponent | Home | Edge | Escort and target |
| --- | --- | --- | --- | --- |
| MedPrim | MedPrimTarget | 78 | None | None |
| MedElf | MedElfTarget | 69 | 70 | 81 guarding 46 |

All 1,180 detector and opponent records matched from tick 1312 through
1600. The economy samples also matched through tick 1600. The world
hash and actor snapshots first differed at tick 1339, the shared RNG
sample at 1342 and the actor count at 1578. The two comparisons verify
the observed detector assignments and opponent identities within these
windows. Neither establishes full simulation continuity.

I repeated the escort pair with per-actor snapshots at ticks 1338–1342.
Both runs reproduced their original observations from 1312 through 1600.
At 1338 all recorded fields matched. At 1339 only MedElf's `elf-redelf`
47 differed in `CenterPosition.X` (70157 uninterrupted, 70230 reloaded).
Both copies had 130 HP and ran `AttackMoveActivity`. At 1340 MedElf's
`elf-redelf` 40 showed the same 73-unit offset. Both offsets persisted
through 1342. Neither actor held a detector post or served as escort
target 46. I did not record squad membership or movement orders, so
the activity alone cannot establish an assault-related cause.
