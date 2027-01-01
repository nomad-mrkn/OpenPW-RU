# Paused skirmish regression

Use an isolated Null runtime and the OpenPW QA One VS One save with SHA-256 `407db10fa65dd42eee25eaeee77a1ec9386e6c946a09c6265a8d6aff0d4abeb3`. The fixture ends paused at W825. The test assumes its exact frame sequence and seed. The fixture is a local test input outside the repository.

Build SaveProbe.csproj with .NET 10 and `-p:GameRoot=` pointing to the isolated runtime directory. Run with `dotnet exec` using the OpenPW runtime config and deps file from that directory. Pass the mode, an empty output directory, an absolute path to a private copy of the save in the active profile's Saves/pw/v0.6.3-RU directory, then the normal OpenPW launch arguments. Use distinct profiles, `Game.Platform=Null`, `Launch.Seed=-1353848471`, `Launch.Uncapped=true`, `Server.AdvertiseOnline=false` and offline settings. Capture stdout for each run.

1. In `hold` mode, request a new save at W1050 and add a pause matching a later reload. Continue through W6000.
2. In `again` mode, load a private copy of the resulting next.orasav in another profile and continue through W6000.
3. Run `rtk python -B compare.py hold.log again.log` on the two captures. A mismatch must fail even if the terminal hashes agree.

The probe samples actor IDs, types, owners, positions, HP, activity names, five economy fields, win states, world hashes and the last shared random value. Matching samples cover one bounded save chain. They do not prove complete bot memory recovery. Run only against trusted local fixtures.

## Bot checkpoints

These scenarios start a fresh English `bot-medium-test` on seed 45.
Use the isolated runtime and separate profiles described above. Pass
`train` or `assault` as the mode in **both** processes. For the first run,
pass `-` as the save path and set `Launch.Map=bot-medium-test`. For
the second, omit Launch.Map and pass the absolute path to a private copy
of the resulting `medium.orasav` in the second profile.

| Mode | Save tick | Resume tick | Last tick | Samples |
| --- | ---: | ---: | ---: | ---: |
| train | 285 | 291 | 1300 | 1307 |
| assault | 1311 | 1317 | 1600 | 1607 |
| campaign | 12 | 18 | 340 | 347 |
| hunt128 | 128 | 132 fresh, 135 reload | 450 | 451 unpaused |
| hunt132 | 132 | 138 | 450 | 457 |
| hunt135 | 135 | 141 | 450 | 457 |

For the campaign row use `campaign` in both processes and start the
first with `Launch.Map=campaign-ai-test` instead. The early checkpoint
precedes the Tyrano research order and the second attack decision.

For the later campaign construction check, start with the same
`Launch.Map=campaign-ai-test` and use `train` in both processes and
the comparator. For the crowding regression, repeat the skirmish
`train` pair with `Launch.Seed=17`. The save should contain six
`PwGatherer` assignments. Worker 25 should return to bush 10.

Run each hunt mode on `campaign-ai-test`, EN seed 45. Pass the same
mode to both processes and the comparator. The probe checks the
FlightHunter dragon's hunting flag before dispatch and at W136, W384,
W400 and W448. W128 falls between network frames. The comparator
checks each pause against its own preceding state and compares the
unpaused samples by world tick. It permits a delay between W128 and
W136. The two later checkpoints require matching pause ticks.

Run these commands from the probe directory with the captured logs.

```powershell
rtk python -B compare.py train.log retrain.log train
rtk python -B compare.py assault.log reassault.log assault
rtk python -B compare.py campaign.log recampaign.log campaign
```

The comparator checks the reconstruction interval, pause controls and
every sample, including repeated world ticks while paused.
