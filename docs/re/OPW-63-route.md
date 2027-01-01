# OPW-63 campaign hunter routes across a save

At W99 each save contained a hunting order for a new recruit. At W103
both recruits entered `AttackMoveActivity` in the baseline continuations.
After reload both were idle at W103 with `Hunting=true`. Checking the flag
alone missed the lost movement order.

## Reproduce in a private copy

Use OpenPW revision `36a2049` and its patched OpenRA engine. Keep that
engine unchanged across the comparison. These runs isolate the campaign
module change from any change to the timing of engine saves. Follow the
[BotSaveCadence setup](../../tools/tests/BotSaveCadence/README.md) for
the isolated .NET 10 Null runtime, content and separate offline profiles.
Use English, seed 45 and `Launch.Uncapped=true`.

In a copy of `mods/pw/maps/campaign-ai-test/map.yaml` make these changes
for both scenarios.

1. Move the entire `PlayerReference@FlightHunter` block immediately
   before `PlayerReference@FlightBot`. Keep the actor order unchanged.
   This puts FlightHunter's recruitment turn at W96.
2. Append `FlightHunter` to the enemies of `Creeps` and `Creeps` to the
   enemies of `FlightHunter`.
3. Insert this actor immediately before `OpeningAlien`. Use the same tab
   indentation as the surrounding actors.

```yaml
RoutePrey: wild-protoceratops
  Owner: Creeps
  Location: 21,138
```

For the air scenario keep `HunterDragon` with FlightHunter. For the ground
scenario change its owner to `FlightBot` and insert the following at the
start of `WorldLoaded` in the map's `test.lua`. Delaying the spawn keeps
the recruit out of the initial hunting party.

```lua
Later(12, function()
    Actor.Create("primitive-powerman", true, {
        Owner = Player.GetPlayer("FlightHunter"), Location = CPos.New(11, 137)
    })
end)
```

In a private copy of `tools/tests/BotSaveCadence/Program.cs` use
`hunt132` as the runner mode with these edits.

- Change its checkpoint and limit from `(132, 450)` to `(99, 160)`.
- Use `if (hunt && tick >= 80 && tick <= 160)` for hunter sampling.
  Select FlightHunter's `elf-dragon` for air or `primitive-powerman` for
  ground. Keep the local variable name `dragon` in both versions.
- Print `Console.WriteLine($"HUNT {tick} {hunting} {Details(dragon)}");`.
  The stock comparator expects different samples for `hunt132`.

Build the probe and run it twice per scenario and module version. In the
first process pass `-` as the save path and `Launch.Map=campaign-ai-test`.
Request the save at W99, request pause at W100 and resume on the first
paused observation. In the second process omit `Launch.Map` and pass the
absolute path to a copy of that run's `medium.orasav` in the new profile.
Keep the map identical within each pair. Check for `SAVE 99 34`, input
order frame 34, sync frame 32, seed 45, `RESUME 105 37` and `EXIT Success`.

Run the baseline first. For the second version replace only
`SendHunters(bot.QueueOrder, party, owned);` in
`PwCampaignBotModule.IBotTick.BotTick` with the following line and rebuild
the mod. Keep `pendingHunters.AddRange(party);` in place.

```csharp
bot.QueueOrder(new Order("PwHuntStart", player.PlayerActor, false, party.ToArray()));
```

## Controls and observations

Compare each uninterrupted continuation with its own reload. For each
unpaused `OBS` compare world tick, sync hash, shared RNG value, actor count,
actor digest, economy digest and timestep. Ignore the loading flag and
local and network frame counters during reconstruction. Also compare the
last `HUNT` sample per world tick from W80 through W160.

| Recruit | Baseline at W103, continuation / reload | Single party order at W103, both runs |
| --- | --- | --- |
| Dragon 124 | AttackMoveActivity / FlyIdle | AttackMoveActivity |
| PowerMan 144 | AttackMoveActivity / idle with no activity | AttackMoveActivity |

Both baseline pairs first diverged at W103. The saves contained three
`PwHuntStart` orders and one `PwHunt` with extra data 1 for the dragon
or 2 for the PowerMan (`Dispatch`). Both recruits had `Hunting=true` at
W100, so the retry logic skipped them. The ground recruit stayed at
`11776,140800,0` through W160 after reload. Its control reached
`15016,141824,0`.

With one party order each save contained four `PwHuntStart` orders and
no standalone `PwHunt`. Both pairs matched all 161 unpaused observations
from W0 through W160 and all hunter samples by tick.

## Timing tradeoff

The bot now chooses prey and computes the route when the party order
resolves. In these fixtures both recruits entered `AttackMoveActivity`
at W100, three world ticks earlier than in the baseline continuation.
Visibility, prey positions and party eligibility can change between
recruitment and resolution. The runs establish save continuity for these
two routes. They do not establish timing parity with the original game,
coverage of every route shape or recovery of older incomplete saves.

## Separate control for a pause requested after the save

This check uses the **unmodified** `campaign-ai-test` map, English, seed
45 and the single party order in both engine builds. It tests whether
saving changes when the engine executes the next local order. The first
engine build called `SendOrders()` as soon as a pending `PwHuntStart`
coincided with an immediate `CreateGameSave`. The second waited until
`IsNetFrame` before sending the orders and then the save request.

Use a private copy of the `hunt128` probe. Stop at W160 and sample the
dragon at W128, W133 and W136. In both fresh runs call
`w.SetPauseState(true)` at W129, local frame 129, network frame 44.
Keep this call independent of the save condition. In the control omit
`w.RequestGameSave`. In the other run request `medium.orasav` at W128,
network frame 44. Request unpause on the first paused observation outside
save reconstruction. For the boundary build also load a byte-for-byte copy
of this save in a third profile. Let playback supply the pause order.

| Engine and run | Paused world tick | Local frames paused | Resume request, world / network |
| --- | ---: | --- | --- |
| Early send, control | 132 | 133–138 | 132 / 46 |
| Early send, save | 135 | 136–141 | 135 / 47 |
| Network boundary, control | 132 | 133–138 | 132 / 46 |
| Network boundary, save | 132 | 133–138 | 132 / 46 |
| Network boundary, reload | 132 | 133–138 | 132 / 46 |

The early send closed the outgoing frame before W129. Its 6,804-byte
save contained the dragon's party order but no `PauseGame`. Comparing
only unpaused ticks concealed the delay. The boundary build kept the
frame open through W129. In its 6,823-byte save, `PauseGame` with target
`Pause` followed `PwHuntStart` for actor 124. File sizes describe these
captures only. The reload reported last order frame 45, last sync frame
43 and seed 45.

All three boundary runs matched across 167 observations through W160,
including the six paused observations. Compare all `OBS` fields except
the loading flag. The dragon had `Hunting=false` at W128 and
`Hunting=true` at W133 and W136. Playback resumed and exited successfully.

Compare these short runs separately. The standard `hunt128` comparator
expects 457 observations through W450 and checks the hunter again at
W384, W400 and W448.
