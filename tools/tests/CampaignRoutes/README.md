# Campaign route smoke test

Run one case per process with the .NET 10 SDK and a matching build of OpenRA and OpenPW. The startup hook forces objective zero after world tick 5. On a win it **writes campaign progress** because the headless mission script skips that write. Use a new disposable support directory for each case. Keep your saves, replays and normal profile outside it.

## One case on Windows

Start PowerShell at the repository root. Set `PW_CONTENT` to a complete, freshly imported `Content/pw` directory from your own installation. See [local import](../../../docs/re/skirmish-and-intro.md#local-import). The example copies only the content into a unique temporary profile. Allow room for that copy. Use an ordinary directory tree without junctions. The optional videos are unnecessary.

```powershell
$ErrorActionPreference = 'Stop'
$engine = (Resolve-Path ./engine).Path
$mods = (Resolve-Path ./mods).Path
$bin = Join-Path $engine 'bin'
$content = (Resolve-Path -LiteralPath $env:PW_CONTENT).Path
if (!(Test-Path -LiteralPath "$content/maps/elf-09/map.yaml")) { throw 'Campaign import missing' }
$run = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
$support = Join-Path $run 'Support'
New-Item -ItemType Directory -Path "$support/Content" -Force | Out-Null
Copy-Item -LiteralPath $content -Destination "$support/Content/pw" -Recurse
rtk dotnet build tools/tests/CampaignRoutes/CampaignRoutes.csproj "-p:EngineBin=$bin" -o "$run/hook"
if ($LASTEXITCODE -ne 0) { throw 'Hook build failed' }

$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = 'rtk'
$start.UseShellExecute = $false
$start.WorkingDirectory = $run
$start.EnvironmentVariables['DOTNET_STARTUP_HOOKS'] = "$run/hook/CampaignRoutes.dll"
$start.EnvironmentVariables['OPENPW_UI_LOCALE'] = 'en'
$start.EnvironmentVariables['OPENPW_ROUTE_OUTCOME'] = 'won'
$start.EnvironmentVariables['OPENPW_ROUTE_DESTINATION'] = 'single'
$start.EnvironmentVariables['OPENPW_ROUTE_MOVIE'] = 'elf-12'
$start.Arguments = @(
    'proxy', 'dotnet', "`"$bin/OpenRA.dll`"", 'Game.Mod=pw', 'Game.Platform=Null',
    "`"Engine.EngineDir=$engine`"", "`"Engine.ModSearchPaths=$mods,$engine/mods`"",
    "`"Engine.SupportDir=$support`"", "`"Engine.LogDir=$run/logs`"", "`"Engine.ReplayDir=$run/replays`"",
    'Launch.Map=elf-09', 'Launch.Seed=45', 'Launch.Uncapped=true', 'Launch.MaxTicks=30000',
    'Game.FetchNews=false', 'Game.EnableDiscordService=false', 'Debug.CheckVersion=false',
    'Server.AdvertiseOnline=false', 'Server.AdvertiseOnLocalNetwork=false',
    'Server.DiscoverNatDevices=false', 'Server.EnableGeoIP=false',
    'Server.QueryMapRepository=false', 'Game.AllowDownloading=false', 'Debug.SendSystemInformation=false'
) -join ' '
Write-Output $run
$process = [Diagnostics.Process]::Start($start)
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Route failed. Inspect $run" }
```

The child process alone receives the hook. Check for exit code 0 and a route line ending in `passed=True.`. For Elf IX victory also check `Elf X available after IX: True.` and the `elf-09` entry in `Support/pw-campaign.yaml`. On a loss, expect no new win. Discard only the printed temporary directory after reviewing the logs.

## Cases

Change the map argument and the three required route variables together. Use `OPENPW_UI_LOCALE=ru` with the Russian import. The movie value names a clip key even when the files are absent.

| Launch.Map | OPENPW_ROUTE_OUTCOME | OPENPW_ROUTE_DESTINATION | OPENPW_ROUTE_MOVIE |
| --- | --- | --- | --- |
| tyrano-01 | won | tyrano-02 | none |
| primitive-06 | won | primitive-07 | primitive-06 |
| primitive-07 | lost | primitive-07 | primitive-06 |
| primitive-09 | lost | primitive-09 | none |
| elf-08 | won | elf-09 | none |
| elf-09 | won | single | elf-12 |
| elf-09 | lost | elf-12 | none |
| demon-12 | won | single | demon-12 |
| demon-12 | lost | demon-12 | none |

The game advances the active stage on victory and retries it on defeat. Elf IX uses stage XII on a fresh import. Older maps without `ActiveStage` fall back to the folder number. Reimport into a separate profile before testing the redirect. See the [disc lookup](../../../docs/formats/trc.md#campaign-result-lookup).

## Scope

The hook waits for the result widget, checks GameOver and the outcome, reads the movie key and sends Return through the UI at one-second intervals. After 500 ms in the next world it checks the mission and a fresh player's undecided outcome. A separate briefing widget receives repeated Enter, Space and Escape followed by a fresh Escape. On terminal routes the hook checks Single Player and Back to Main. The Elf IX terminal case also checks mission X in the selector. The hook sets a 30-second timeout in the source world.

On a fresh profile the terminal route test clicks Continue on the introduction and system information prompts before checking Single Player. Keep `Debug.SendSystemInformation=false`. To test a returning player, add `Game.IntroductionPromptVersion=2` and `Debug.SystemInformationVersionPrompt=6` to the launch arguments in a separate disposable profile.

Null skips movie playback. Run [the interactive checks](../../../docs/re/skirmish-and-intro.md#campaign-results-and-controls) for natural triggers, automatic progress writes, actual briefing focus, audio, movie skipping and rendered scores. A forced win alone cannot verify those behaviors.
