# OPW-21-UI campaign and settings regressions

The comparison used v1.0-RU at `b3fdceddb867ee5d64be203f5064289ce2f4cbee`
and v0.2-RU at `4a8b183a553c0cd9ee916ad87c2323a88d6832c1`. Both point at
OpenRA base `a539bcd57def6eab4319c2a34c46635d46a57fd3` and effective
version `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.
The fix starts from fork base `b243578ab2ac19408b755fe9579da5816981114a`.

## Pre-mission options and where they apply

| Version | Player path | Launch behavior |
| --- | --- | --- |
| v1.0-RU | Single Player → Missions → select mission → Options → Play | Stock `MainMenuLogic.OpenMissionBrowserPanel` mounts `MissionBrowserLogic`. It builds controls from visible map `ILobbyOptions` and sends `option <id> <value>` orders before `state Ready`. |
| v0.2-RU | Single Player → Campaign → Tribe → Mission | `PwMainMenuLogic.StartMission` passes only `state Ready` to `Game.CreateAndStartLocalServer`. The chosen map starts at the lobby defaults. |
| Fix | Single Player → Campaign → Tribe → unlocked Mission → Options → Play | The same engine mission browser is restricted to that map. The Options tab opens first when the full set of controls is present. Back returns to the selected tribe, and Play starts the normal campaign and in-game briefing. |

`LobbyCommands` validates the option orders and updates the lobby before
`Server.StartGame` reads `gamespeed`. The chosen speed determines the world
timestep and the server's network frame interval. `Shroud` reads `fog` and
`explored` when the world loads. The debug-menu preference uses `cheats`.
`PlayerResources` reads `startingcash` at construction. Both comparison pins
then overwrite that balance in `scripts/campaign.lua` using scenario data.
The restored berries dropdown labels the default «По сценарию». The campaign
script uses the selected amount for the human player when the player chooses a
number. Scenario-authored opponent balances still come from `Mission.Cash`.

The owner's «темп войны» could refer to the rate at which the simulation and
scripted encounters advance, or to a separate pre-mission pacing switch. The
exact-pinned menu code, map option definitions, Fluent entries and campaign
scripts expose `gamespeed` as the timing control. No second timing option
appears in that path. Campaign triggers advance on the simulation clock via
`DateTime.GameTime` and `PwTime.TicksPerOriginal`. The replay checks both the
36 ms normal timestep and a selected 71 ms timestep. The similarly named
`shortgame` option changes elimination rules. Both pins generate campaign
maps with it hidden and locked off because some missions begin without
buildings.

The options remain map-driven. The converted P01 map offers speed, starting
berries, explored map, fog and the debug menu. It has no separate difficulty
option. The campaign browser hides separate team spawns on maps that have no
spawn points. `PwExposure` hides its checkbox wherever that trait already
disables exposure for campaign missions.

## Settings locale

The four settings panels come from the engine's common chrome and mount the
OpenPW Russian Fluent overlay through `PwFileSystemLoader`. The portable
wrapper already selected Russian, but the NSIS shortcuts and Finish action
launch the Windows engine executable directly. The Windows launcher now
selects `ru` for `pw` before either launcher branch if `OPENPW_UI_LOCALE`
is unset. Explicit `en` remains honored. The headless check invokes this
method from the compiled Windows launcher before initializing the mod.

The settings-specific changes cover the generated default and missing audio
device names, the meaning of the background music toggle and the modifier
inserted into the zoom-help sentence. Physical audio device names come from
the system. OPW-16's existing Fluent value patch supplies the translated
mouse-scroll, zoom modifier and OpenGL profile values.

## Replay

From the worktree root in Bash, using the converted Russian data and offline
NuGet feed:

```bash
inputs='D:/PW/primitive-wars-worktrees/codex-opw21-stage3a-rendering-803/.runtime/opw21-stage3a-rendering-803'
D:/PW/primitive-wars-goal/.venv/Scripts/python.exe tools/campaign-settings-smoke/check.py \
    --archive "$inputs/engine.zip" --dotnet "$inputs/sdk/dotnet.exe" \
    --feed D:/PW/openpw-pilot-build/.runtime/nuget/feed \
    --content C:/Users/user/AppData/Roaming/OpenRA/Content/pw
```

The replay verifies the engine archive, builds with four MSBuild workers and
runs the production mod and widgets on the Null platform. It checks mounted
labels and values for Игра, Экран, Звук and Управление. Widget selections
exercise autosave, status bars, VSync, mute, sound volume, mouse scrolling and
the zoom modifier. The harness reloads those values from the isolated
settings file. It exercises no-device audio output, then exposes the normal
audio controls using the same Null sound backend. The two campaign launches
check locked progression, Back, the single-map browser, selected speed,
shroud flags, debug-menu preference and scenario or selected berries.
The script writes `result.json`, engine stdout and step logs under
`.runtime/opw21-ui-808/`. Its success marker is emitted after the harness
completes both launches.

The operator still verifies the four tabs, physical audio device presentation
and a live campaign launch from the integrated Windows package, then checks
for new exception logs. The headless replay exercises UI state and engine
orders with no desktop window.
