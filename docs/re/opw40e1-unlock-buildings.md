# OPW-40e1 private building unlock

The tick 1382 coordinator receipt `tick1382-20261206/unlock-buildings-replay.json` records
`OPW40_UNLOCK_BUILDINGS_BASELINE PASS`. The tick 1413 coordinator receipt
`tick1413-20261207/replay.json` records `OPW40_INC026_WINDOWS_HUD_RECOVERY PASS`
at `22a8285e226270ab068108f19645d4e57aa82ff0`, the published Wave 1 base for this change.

The baseline considered whether “all buildings” includes campaign entries marked
`~disabled`. The dispatch adopts the whole worker roster, including those entries.
Ordinary play applies the map restriction. The cheat lasts for the current game
and follows the player who issued the order. A private save and its replay
reconstruct it from the recorded synchronized order. The private-session
cutoff prevents a hosted save's earlier orders from activating the cheat when
the save is opened locally.

Only the worker palette and the `PwBuildAt` prerequisite predicate read the
unlock. The player's tech tree remains the source for production, research
and normal building prerequisites. The unlock adds no fields to the engine's
sync hash, whose layout also matters to replays recorded before this change.

## Focused check

Build the staged fork in Release with the pinned patched engine and .NET 10
SDK, including `OpenRA.Launcher`, `OpenRA.Platforms.Null` and
`tools/tests/ReleaseCheats/Probe.csproj`. Supply these paths to pytest.

| Variable | Path |
| --- | --- |
| `OPENPW_UNLOCK_STAGE` | Staged fork source with `engine/bin/OpenRA.dll` |
| `OPENPW_UNLOCK_SUPPORT` | Disposable support directory with converted `Content/pw` from the Wave 1 HUD replay |
| `OPENPW_UNLOCK_OUTPUT` | New evidence directory for the game runs |
| `OPENPW_UNLOCK_DOTNET` | Pinned SDK executable |

```bash
python -B -m pytest -q -s -p no:cacheprovider tools/tests/ReleaseCheats/test_building_unlock_focused.py
```

The fixture uses One VS One in skirmish and hosted sessions, and the
converted Primitive Stage I mission. Its positive placement cases click the
worker palette's button and submit the resulting target order. It also
submits orders directly to exercise the authoritative guards a normal UI
click would block. In the isolation case it funds the other worker's player
so insufficient cash cannot mask a prerequisite bypass. The campaign case
checks the existing Lua trigger, production and research requirements,
and access to the next mission. Private and hosted recording legs retain
the save files, replay files, process commands, and engine logs. Both
recordings play through to the engine's end-of-replay sync verdict.
