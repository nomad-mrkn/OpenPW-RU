# OPW-62 campaign hunting at startup

## Save between recruitment and order delivery

On EN seed 45, FlightHunter selected dragon 124 at W128. A save at
that tick included the assignment but missed the local order. Before
the fix, the dragon stayed out of hunting through W448 after reload.
Both runs ended at W450 with hash −2077289210. The hash alone could
not detect the missing flag.

We now keep pending recruits in the campaign record. On the first
live bot tick after loading, the bot retries idle recruits that still
need the order. The recorded start order checks eligibility again
when it runs. In the private replay packets we observed the following.

| Save | Order in file | Order after load | Matching observations through W450 |
| --- | --- | --- | ---: |
| W128 | None for 124 | One retry at network frame 46 instead of 45 | 451 unpaused |
| W132 | PwHunt at frame 45 | Original only | 457 |
| W135 | PwHunt at frame 45 | Original only | 457 |

The retry costs three world ticks. The W128 pauses occur at W132 and
W135 respectively. The [probe](../../tools/tests/BotSaveCadence/README.md)
checks both pause schedules separately. All six runs had hunting off
at W128 and on at W136, W384, W400 and W448. This recovers recruitment
only. A save between a successful dispatch and its movement orders
can still lose part of the route. See local logs under
`.runtime/OPW-62/hunt128` and `.runtime/OPW-62/retry{128,132,135}`.

## Item 13, player eligibility

I compared the English and Russian `Pw.exe` instructions with Capstone.
The local REA server identified the PE, but its native analysis provider
was unavailable. Both files agree on the following checks.

1. On tick 1, the scheduler calls 0x41e230 at 0x41930b. The routine
   scans the active list for up to six buildings owned by this player.
   At 0x41e295–0x41e2b6 it accepts types 96, 112, 128 and 144. It
   stores the pointers at 0xeb9090 + player × 24 + index × 4.
2. The scheduler calls 0x41ff90 at 0x419317. Its first call, at
   0x41ffb2, runs 0x41d1c0. That routine reads the first pointer and
   returns if it is null. Initialization clears the flag at 0x419687.
3. The scan at 0x41d21b–0x41d227 checks owner 8 and unsigned type
   below 96. It selects the nearest such actor without checking
   visibility, diplomacy or meat. A match sets the player flag at
   0x41d28d and stores coordinates. No match clears it at 0x41d2c7.
4. Recruitment checks the flag at 0x422208 before the [type mask and
   HUNT quotient](OPW-61-campaign.md#item-13-hunting-eligibility-and-strength).
   I found four direct references to 0xec2a90 in the first MiB of each file,
   covering initialization, both scan outcomes and this read. I found
   no second direct call to the scan. Indirect updates remain possible.

## Campaign data

I followed the live OBC links in both editions of `Jw2_06.trc` using
the offsets in `Maps.PlacedUnits` (head at JW2 +0x143c, stride 0x1d0,
next at +0x1cc). I compared the set of owner-8 slot numbers per mission
against the `UnitN` actors owned by `Creeps` in the installed maps.
All 48 selectors matched in both editions after applying the
[E09 to E12 mapping](../formats/campaign.md). Counting E12 twice gives
4,533 placements below 96 and 188 rooted plants of types 160–163.
Every selected map had at least one qualifying unit, including 57 in
P01 and 85 in P09.

The four main buildings alone have `AcceptsBerries` in the faction
rules. The converter maps owner 8 to `Creeps`. The bot checks for a
live, positionable non-building of that owner, excluding the four plants
through `^WildPlant`'s `Building` trait. This mapping assumes stock
rules. Custom maps can give other positionable actors to `Creeps`.

The host takes this snapshot in `PostWorldLoaded`, before choosing
the initial party or playing back a save. It skips initial orders on
save load. Later recruits use the same flag and the current script's
`HUNT` value. The gate only affects automatic recruitment. I left
manual orders, mission overrides, existing hunters and the choice of
visible meat for movement unchanged. The native stored destination and
the mod's movement destination can differ.

## Checks

I used a private Null build and the installed Standard campaign maps.
On `campaign-ai-test` seed 45 the old code failed one of 62 checks.
The Powerman beside a house started hunting without a main building.
With the gate, seeds 45 and 17 passed all 62 checks at world ticks
11238 and 14565. The sole opening unit owned by Creeps is an alien
without meat. The test removes it after one tick. The Devils start
hunting and the Dragon still joins after takeoff.

For a negative control in a private map copy, I changed the alien's
owner to Neutral and gave Creeps only a `wild-noxiousweed` at (77,138).
I required all five Devils to stay out of hunting at tick 12, checked
Devil 2 again after the alarm and required the Dragon to stay out of
hunting after tick 360. Seed 45 passed all 62 adjusted checks.

In a separate EN seed 1 run, PopWinBot's Devil crushed Fort's invisible
MudMan at world tick 4466. Sieger then stopped requesting a Pixie.
The damage trace in `.runtime/OPW-62/hunt/siegeLogs5` shows
`Crushable.OnCrush` calling `Actor.Kill`. We removed `Crushable` from
`demon-mudman` only in the [test map](../../mods/pw/maps/campaign-ai-test/map.yaml)
to keep the detector check independent of the Devil's route. All 62
checks passed on EN seeds 1, 17, 45 and 48 and RU seed 45 in
`.runtime/OPW-58/isolate62`. The faction rules still allow crushing.

I also ran unattended seed 45 with the campaign module from `38d22ed`
and with the new gate in the same build environment. Both campaigns
ended in player defeat (exit 1). The defeat ticks, final world ticks
and sync hashes matched across each pair.

| Mission | Defeat tick | World tick | Sync hash |
|---|---:|---:|---:|
| P01 | 3436 | 6872 | 1379999464 |
| P09 | 4932 | 9864 | 1969205171 |

## Campaign save playback

I used a private copy of BotSaveCadence on English `campaign-ai-test`,
seed 45, with a save at world tick 12, a pause at 18 and a stop at 340.
I kept the worker logic from before the concurrent expansion change.
The opening alien had gone by the save. Across 183 player samples,
PopBot and FlightHunter retained the opening flag, NoMain stayed false
and the hunting actor IDs matched. I first saw Dragon 124 hunting at
sample 136 in both processes.

Both the module from `38d22ed` and the hunting change alone lost other
bot decisions on load. At tick 36 TyranoTrain skipped Morphosis, leaving
4390 instead of 3890 at tick 37. PopCounterBot repeated AttackMove for
actors 110–111 at tick 36 and 112–114 at 39. Actor 111 diverged in
position at 40 and the shared RNG diverged at 42.

Playback skips bot ticks. The campaign module now uses
`IGameSaveTraitData` to retain research requests, hunting assignments,
attack counters, script increments, opponent, attacking units, the
gathering party and alarm slots. In campaign games the disabled
skirmish squad manager returns no record from `IssueTraitData`.
Its `ResolveTraitData` checks for replay playback but does not check
`IsTraitDisabled`. The campaign module uses the existing engine API.

Before the site selection change below, all 347 observations with
a new save matched through tick 340,
including sync hash, RNG, actor and economy digests. Both processes
finished with 141 actors and hash -1749399891. This save had no active
alarm or script increment. I did not test those records or saves with
pending bot orders.

I also loaded the tick-12 save from the old module on the same map.
Its only trait records were Groups and Selection. All 347 observations
matched the old reload, ending with 144 actors and hash 16674854.
Older files cannot supply missing decisions. The engine indexes trait
records by position, so this test does not establish compatibility
for custom maps with other player save traits. For rollback, remove
`PwCampaignSave.cs`, rebuild and use a pre-change save.

## Construction after a later save

I repeated the private seed 45 test with a save at tick 285 and a
stop at 1300. At tick 608, Counter chose a site for an `elf-redhall`.
I logged the same eight candidates in the same order in both runs.
The continuing game chose (17,126) with `LocalRandom.Last` 273973624.
After playback, the bot used the first draw (1630984967) and chose
(18,128). The first observable world difference came at tick 613,
when actor 150 appeared at different positions.

`FindSite` now follows `PwBaseBuilderBotModule`. It seeds a separate
generator with the lobby seed XOR worker ID XOR world tick. This keeps
the choice independent of earlier local draws and leaves the shared
RNG alone. It can change starting sites in new games. The mission
comparisons above cover the hunting gate alone.

In the later EN seed 45 runs under `.runtime/OPW-62/hunt/finalMission`,
P01 ended in defeat at tick 3409 (world tick 6818, sync hash -162740256),
27 mission ticks earlier than in the gate-only run. P09 still ended
at tick 4932 (world tick 9864, sync hash 1969205171). These runs did
not isolate the cause of the P01 difference.

| Save tick | Stop tick | Matching observations | Matching hunter samples | Actors at stop | Sync hash at stop |
|---:|---:|---:|---:|---:|---:|
| 12 | 340 | 347/347 | 183/183 | 141 | -2063988566 |
| 285 | 1300 | 1307/1307 | 543/543 | 148 | 578119647 |

I ran both checks in the same isolated build with the new site choice.
Reverting the choice to `valid.Random(world.LocalRandom)` restores the
previous opening placements and the later playback discrepancy.
