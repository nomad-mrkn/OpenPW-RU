# Combat save and replay probes

Run from the repository root with Python 3.10+, the .NET 10 SDK on PATH, DOTNET_ROOT set, a matching engine source tree and built engine/bin including OpenRA.Mods.Pw. Use an isolated checkout with converted assets at .runtime/Content/pw. The runner uses .runtime as its private Support directory and replaces its own scenario, traces and combat saves.

```powershell
rtk python tools/tests/SaveReplay/run.py
rtk python tools/tests/SaveReplay/exact_tick.py
```

Run `python tools/tests/SaveReplay/reload.py` for the combat-test Hold regression. It saves before and after the hotkey and compares all framed inputs and the first 75 simulation ticks. This focused probe ends before the full map verdict.

The first command runs the reconstruction suite. The second checks the stronger requirement that the first post-load tick equal the save-request tick. It returns nonzero on the current three-tick offset. Run both checks in CI and retain both exit codes.

The runner copies combat-test terrain and generates a mission in the private content tree. The Lua script starts four fights. The probe issues a player Attack order at tick 2. A fresh process loads each save through the local server. The probe clicks RESUME in the load menu to restore gameplay input and unpause. The comparison checks every simulation tick and the complete framed game input including those extra controls. Immediate lobby messages are session-specific and are retained separately within the orders trace.

The F# host uses the SDK compiler to load OpenRA.Game from source in memory. The runner instruments copies of Game, ObjectCreator and OrderManager under .runtime. The default assembly context keeps the platform and mod assemblies on the same engine types. Source substitutions must each match once. No production file is edited.

Replay runs use normal clock pacing, VerifySoloReplay and the recorded file digest. The probe drives ReplayControlBarLogic with headless button widgets. It sets ReplayTimestep directly for 4x because the fast preset is 2x. Maximum speed to EOF followed by Game.RestartGame tests the supported return to the beginning. ReplayConnection has no arbitrary backward seek. Each pass must consume all 100 frames and verify all 100 checksums.

Under .runtime/out each run writes run.log, world.jsonl and orders. Replay passes also write eof and control changes write speed. The second pass after EOF is under restart/back. World traces cover all live actors, activity chains, all effects and their scalar and spatial fields, plus the engine sync hash. They do not serialize arbitrary object graphs or rendered pixels. Keep recordings and traces local because they include session metadata.
