# OPW-1a Windows portable conversion

The hosted portable archive omitted the development maps. The default Utility conversion still enabled `TestMaps.Export`, which loaded `maps/economy-test/testlib.lua` from the installed mod directory. A clean extraction of the hosted ZIP reproduced the `DirectoryNotFoundException` at that read with `OpenRA.Utility.exe pw --install-assets D:\PW\ru-game --only maps`. The invocation reached the exception and exceeded the 80-second subprocess timeout. The retained log is `hosted-repro/utility.log` in the evidence directory.

One possible policy was to disable test-map export on a deployment without loose development maps. The Utility currently enables export and the first-run UI explicitly passes `testMaps: false`. That distinction supports retaining export for Utility. The installer now embeds the Lua helper from the same tracked file and writes it alongside the generated scripts. Windows packaging keeps excluding loose development maps and takes its mod payload from tracked paths. An untracked synthetic map YAML in build staging exercised that exclusion.

## Acceptance

`OPW1_WINDOWS_PORTABLE_CONVERSION PASS` ran against the ZIP produced by the Windows packaging script. Each case independently extracted that ZIP, checked for an empty content destination, set a private profile and ran the packaged Utility from its `OpenPW\game` directory. The edition arguments were `D:\PW\game-src` and `D:\PW\ru-game`. Both commands used `pw --install-assets` with default stages and the portable `Support\Content\pw` destination.

| Edition | Exit | Process time | Manifest entries | P01 mission Lua SHA-256 |
| --- | --- | --- | --- | --- |
| EN | 0 | 30.31 s | 1,050 | `dbc63ce5c52a1c0db74e239139ca800a5fb387815f84d4d01558a79d33facc12` |
| RU | 0 | 29.61 s | 1,050 | `93f7f161421566e2b069c657b96f6c3662c2e7c0a9d66bbfa021ce4a4e7ec25c` |

Both cases checked all 12 Primitive missions, P01 briefing and script text, and nine generated test and battle maps. The nine maps matched their converted base maps' terrain and carried byte-identical copies of the tracked Lua helper. The 127 recorded RU output hashes matched the retained tick711 conversion. Each case rehashed its source TRCs, skirmish maps and edition executable after conversion. Pytest reported three passes in 62.83 seconds. Ruff and `git diff --check` passed.

The ZIP contained 446 entries. Its 99 OpenPW mod files matched the tracked-file allowlist and their source bytes, with release versions applied to the two mod manifests. `game/Support/settings.yaml` was its only Support entry. Neither the skipped development maps nor the synthetic untracked map appeared in the ZIP.

## Pins

| Input or artifact | Identity |
| --- | --- |
| Fork base | `cb5be481bcc3870b52811d89114d5e053eedd47e` |
| Engine version | `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697` |
| Engine source archive SHA-256 | `10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3` |
| Hosted portable ZIP SHA-256 (tick708, run 46288948349, artifact 15320944284) | `89315241f31b439bd0caddb3e4efdf72a15b08651fc802b0cc71454ee1f8868f` |
| Candidate portable ZIP SHA-256 | `8092221b50b41996d9dfe174b43dc5c7f824f64a87fd6e80fae21606c89c9e0d` |
| Candidate `OpenRA.Mods.Pw.dll` SHA-256 | `c55507ffd34bd5f133a3d4419c55f2a18306316668ea05d12829bb9ddc04ea6f` |
| EN `Pw.exe` SHA-256 | `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5` |
| EN `Jw2_06.trc` SHA-256 | `57697f389d99953c30e3f431b72d94cc0f4e7fae0921f5d1e2c62218127e06b3` |
| RU `Pw.exe` SHA-256 | `15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8` |
| RU `Jw2_06.trc` SHA-256 | `8c102e86e6c8611b4600207ee78b9a686f8302433546e9063799cd73f52d733b` |

## Replay

The evidence directory is `.runtime/opw1a-windows-portable-714` in the delivery worktree. `acceptance-1/result.json` indexes the archive and edition receipts, including exact commands, exit codes, profiles and SHA-256 inventories. `build-4.log` records the successful Windows PowerShell packaging run. The build used .NET SDK 10.0.100, the pinned engine archive with both fork dependency patches, the prepared OpenPW NuGet feed and the Microsoft runtime packs recorded in `delivery.json`.

From the OpenPW checkout with the patch applied, keep the evidence scripts and retained feed under the checkout's evidence directory. Choose fresh stage, tag and evidence names for each replay. The helpers use the current Git index read-only for the staged build's mod allowlist.

```powershell
$lane = '.runtime/opw1a-windows-portable-714'
$feed = (Resolve-Path "$lane/s/.runtime/nuget/feed").Path
$python = 'D:\PW\primitive-wars-goal\.venv\Scripts\python.exe'
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$lane/stage.ps1" -Stage replay-1 -RuntimeFeed $feed
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$lane/build.ps1" -Stage replay-1 -Tag dev-opw1a-replay-1
& $python -B "$lane/verify.py" "$lane/dist/OpenPW-dev-opw1a-replay-1-x64-winportable.zip" replay-result-1
```

`build.ps1` runs the staged `packaging/windows/package-windows.ps1` with `-NoInstaller -Tag <tag> -OutputDir <evidence>/dist`. The verifier runs the focused pytest module and Ruff. The ZIP records build metadata and timestamps, so a replay records its own candidate digest.
