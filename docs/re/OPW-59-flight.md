# OPW-59 campaign aircraft orders

## Failure

On the private Release build, seed 45 of `campaign-ai-test` failed two of
43 checks at world tick 9927. FlightBot's dragon reached the halfway point
near (39, 131) but never crossed X = 55. FlightHunter never recruited
its dragon. The two bots use separate dragons and share one enemy sanctuary.

## Cause and change

In [PwCampaignBotModule.cs](../../OpenRA.Mods.Pw/Traits/BotModules/PwCampaignBotModule.cs),
the bot checked `Actor.IsIdle`, which requires a null current activity.
[Aircraft.cs](../../engine/OpenRA.Mods.Common/Traits/Air/Aircraft.cs) schedules
`FlyIdle` at cruise altitude. The bot now accepts `FlyIdle` with an empty
queue when gathering, resuming attacks, selecting hunters and resolving the
initial hunt order. [PwHunter.cs](../../OpenRA.Mods.Pw/Traits/PwHunter.cs)
uses the same readiness check.

In a diagnostic run, the hunter dragon started with
`AssociateWithAirfieldActivity` followed by `TakeOff` at world tick 0.
At tick 128 it had reached `FlyIdle`. The bot now counts aircraft with
current or immediately pending takeoff toward home strength and defers
their one-time hunter assignment until a later turn.

## Regression coverage

The [map](../../mods/pw/maps/campaign-ai-test/map.yaml) sets ATTACK_MOVE
to 50 for FlightBot and HUNT to 20 for FlightHunter. The
[script](../../mods/pw/maps/campaign-ai-test/test.lua) checks arrival,
progress beyond the gathering point and hunting status. It does not
measure damage, prey acquisition or mixed ground and air formations.

The private Release build passed all 43 checks on each seed with the
Null platform and a 14,000 world tick limit.

| Seed | Final world tick | Sync hash |
| ---: | ---: | ---: |
| 1 | 10182 | -1544165622 |
| 45 | 9927 | 647607007 |
| 48 | 9927 | -1024819012 |
