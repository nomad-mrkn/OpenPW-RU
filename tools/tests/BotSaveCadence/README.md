# Paused skirmish regression

Use an isolated Null runtime and the OpenPW QA One VS One save with SHA-256 `407db10fa65dd42eee25eaeee77a1ec9386e6c946a09c6265a8d6aff0d4abeb3`. The fixture ends paused at W825. The test assumes its exact frame sequence and seed. The fixture is a local test input outside the repository.

Build SaveProbe.csproj with .NET 10 and `-p:GameRoot=` pointing to the isolated runtime directory. Run with `dotnet exec` using the OpenPW runtime config and deps file from that directory. Pass the mode, an empty output directory, an absolute path to a private copy of the save in the active profile's Saves/pw/v0.6.3-RU directory, then the normal OpenPW launch arguments. Use distinct profiles, `Game.Platform=Null`, `Launch.Seed=-1353848471`, `Launch.Uncapped=true`, `Server.AdvertiseOnline=false` and offline settings. Capture stdout for each run.

1. In `hold` mode, request a new save at W1050 and add a pause matching a later reload. Continue through W6000.
2. In `again` mode, load a private copy of the resulting next.orasav in another profile and continue through W6000.
3. Run `rtk python -B compare.py hold.log again.log` on the two captures. A mismatch must fail even if the terminal hashes agree.

The probe samples actor IDs, types, owners, positions, HP, activity names, five economy fields, win states, world hashes and the last shared random value. Matching samples cover one bounded save chain. They do not prove complete bot memory recovery. Run only against trusted local fixtures.
