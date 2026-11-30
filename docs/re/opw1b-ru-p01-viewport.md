# OPW-1b Russian P01 viewport

## Evidence

The Windows hosted baseline was fork `cb5be481bcc3870b52811d89114d5e053eedd47e`
with engine `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.
Tick711 describes the black world and ineffective minimap on that build.
Tick701 verifies the opening transmission. The live replay uses the
hosted portable game, its existing RU conversion, and a copy of its
settings. `Launch.Map=primitive-01` starts the mission directly.
The effective profile is PseudoFullscreen, 1920x1080, UI scale 1,
OpenGL Modern, Modern mouse controls, edge scrolling enabled, and
`OPENPW_UI_LOCALE=ru`.

The private P01 `map.yaml` SHA-256 is
`fe5646bea695e90cbae9c7f926dda679c76aeefad6dd5686f6a0dca641727875`.
The staged `mission.lua` SHA-256 is
`93f7f161421566e2b069c657b96f6c3662c2e7c0a9d66bbfa021ce4a4e7ec25c`.
The hosted `settings.yaml` and its private copy both hash to
`f46c006014923da7ddf5bcfa1a1a10d6b272c8c35cf6b2a95c52a3ab8c99d905`.
The dispatch lists
`f46c006014923da7dff5bcfa1a1a10d6b272c8c35cf6b2a95c52a3ab8c99d905`.
The replay uses the byte-for-byte hosted file. The full private input
manifest `hosted-inputs.json` hashes to
`c64a87a83b9b8fbabe9b08cb5fc8321d525875f342891cf2869278692047c3b0`.

Two explanations fit Tick711's black pixels: a rendering failure or a
camera looking at unexplored cells. The hosted replay supports the latter.
At world tick 0 the camera was already moving northwest from spawn
`(2192,2160)` in screen-world pixels. The cached pointer was `(0,0)`,
the client had input focus, and the camera reached the unexplored
map corner at `(32,32)`. The minimap was enabled and its hit rectangle
matched the drawn map. A targeted left click moved the camera onto the
revealed settlement. Edge scrolling resumed when the cached pointer was
again at `(0,0)`. The subsequent black viewport was consistent with
the camera and shroud state. Tick711 provides frames and a symptom
report. The camera trace comes from the private replay.
The retained hosted run is in
`.runtime/opw1b-ru-p01-viewport-714/baseline-delivery/`. Its post-intro
world crop had 0.023% nonblack pixels at tick 1081 and failed the
same world visibility assertion used on the candidate.

A startup guard based on a zero last-motion timestamp also reproduced
the drift. SDL can already have reported motion by world startup even
though its coordinates stayed at the corner. The engine patch records
the pointer coordinates at viewport creation and enables edge scrolling
once the pointer changes position in that viewport.

## Delivery

Apply `tools/patches/openra-viewport-edge-scroll.patch` separately to
the pinned engine. The upstream engine archive SHA-256 matches the fork's
pin `10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3`.
The original `ViewportControllerWidget.cs` is byte-identical in that
archive and the Tick700 engine tree and hashes to
`f1f43d51bb9293fb8717b653cf772c4b6aa7b589fa4597da4dba914aae95e180`.
The portable baseline `OpenRA.Mods.Common.dll` SHA-256 is
`6a5c2e84cd5043744f63f21f1bf6e9ec285ca23fa0c8d9a3c7b6365d936a574c`.
The tested Release overlay SHA-256 is
`b68ebe83f78fd68412db6bd336e835583d715f0c8c32191335bf0eb7a135f0e0`.
The private candidate replaces that engine DLL and its PDB.

`OPW1_RU_P01_VIEWPORT PASS` was recorded in
`.runtime/opw1b-ru-p01-viewport-714/delivery/result.json`
(SHA-256 `6ce5a4d9cce997369fc007c53110b38153e39b67dec69e05ca3e06cf7b3183fa`).

| Observation | World tick | Camera in screen-world pixels |
| --- | ---: | --- |
| Opening transmission with `intro.mp3` | 35 | `(2192,2160)` |
| Visible gameplay with `primitive-start.mp3` | 1081 | `(2192,2160)` |
| Before left click at client pixel `(1003,1038)` | 1089 | `(2192,2160)` |
| At the minimap target, map cell `(77,81)` | 1092 | `(2493.86,2611.26)` |
| After button-up and the SDL pointer correction | 1119 and 1229 | `(2479.72,2597.12)` |

The opening frame shows the Russian dialogue and the read-only probe
matches its runtime speaker and text against the staged mission. The
post-intro and after-click world crops contain textured terrain and
units. The nonblack fractions were 32.48% and 97.22%, respectively.
`command.json` records the exact subprocess arguments, profile
environment and runtime hashes. `viewport.jsonl`, `game.log`,
`observations.json`, and the PNGs are in the same directory. The
startup hook reads the running engine state and calls OpenRA's own
screenshot function. The runner targets input and close messages
to the window it opens. It re-posts the click position after button-up
so SDL's capture release does not substitute the shared desktop's pointer.

## Replay

Run in the worker branch or its integration checkout. These commands
use the Tick700 engine source and dependency cache as read-only inputs.
Each game run uses a fresh private support directory.

```powershell
$relative = '.runtime/opw1b-ru-p01-viewport-714/replay'
$run = Join-Path $PWD $relative
$hosted = 'D:/PW/openpw-hosted-pilot/portable/OpenPW/game'
$engine = 'D:/PW/primitive-wars-worktrees/pilot-opw6c-build-700b/engine'
$sdk = 'D:/PW/primitive-wars-worktrees/codex-opw6-p12-slots017-031-578/.runtime/inputs/sdk/dotnet.exe'
$python = 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe'
$packages = 'D:/PW/primitive-wars-goal/.runtime/coordinator/tick700-20261129/packages'

New-Item -ItemType Directory -Path $run | Out-Null
Copy-Item -Path tools/viewport-smoke/* -Destination $run -Recurse
robocopy $hosted "$run/game" /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
if ($LASTEXITCODE -ge 8) { throw 'Hosted game staging failed' }
robocopy $engine "$run/engine-src" /E /XD bin obj /XF .git /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
if ($LASTEXITCODE -ge 8) { throw 'Engine source staging failed' }
robocopy $packages "$run/packages" /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
if ($LASTEXITCODE -ge 8) { throw 'Package staging failed' }
robocopy "$run/game" "$run/candidate-game" /E /XD Support /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
if ($LASTEXITCODE -ge 8) { throw 'Candidate game staging failed' }

$env:DOTNET_CLI_HOME = "$run/profile/dotnet"
$env:NUGET_PACKAGES = "$run/packages"
git apply --check "--directory=$relative/engine-src" tools/patches/openra-viewport-edge-scroll.patch
if ($LASTEXITCODE) { throw 'Engine patch check failed' }
git apply "--directory=$relative/engine-src" tools/patches/openra-viewport-edge-scroll.patch
if ($LASTEXITCODE) { throw 'Engine patch failed' }
$project = "$run/engine-src/OpenRA.Mods.Common/OpenRA.Mods.Common.csproj"
& $sdk restore $project --source "$run/packages" --source https://api.nuget.org/v3/index.json --ignore-failed-sources -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'Engine restore failed' }
& $sdk build $project -c Release --no-restore --nologo
if ($LASTEXITCODE) { throw 'Engine build failed' }
Copy-Item -Path "$run/engine-src/bin/OpenRA.Mods.Common.dll","$run/engine-src/bin/OpenRA.Mods.Common.pdb" -Destination "$run/candidate-game"
& $sdk build "$run/probe/Probe.csproj" -c Release --nologo -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'Probe build failed' }
& $python "$run/run.py" delivery --game "$run/candidate-game"
```

The acceptance assertion requires the opening, textured world pixels
after narration, entry into the requested minimap cell, and a stable
camera through the follow-up frame. Keep the desktop pointer idle until
the run closes. To reproduce the hosted baseline, leave the pointer
idle at the upper-left edge while running
`& $python "$run/run.py" baseline --capture-only`. Then run
`& $python "$run/run.py" baseline --verify-only` to check the retained
frame. The expected failure is `post-intro.png: world appears black`.
