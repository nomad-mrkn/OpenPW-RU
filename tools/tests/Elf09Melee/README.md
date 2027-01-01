# Destroyed melee target regression

The default observer requires the historical Elf 09 map revision, seed 45, the Null platform and a 6000-tick cap. It checks actor 151 on ticks 4170–4172 and requires `TestTickLimit`. Current campaign content routes Elf 09 to a different map.

Use `--scenario` as the first argument for the isolated test. From the repository root, set `OPENPW_SUPPORT` to a private support directory containing converted `Content/pw`. Use the matching built engine and .NET 10 SDK.

```powershell
$engine = (Resolve-Path engine).Path
$bin = "$engine/bin"
$work = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
New-Item -ItemType Directory -Path $work | Out-Null
Copy-Item mods "$work/mods" -Recurse
Copy-Item tools/tests/Elf09Melee/scenario.lua "$work/mods/pw/maps/campaign-triggers-test/test.lua" -Force
rtk dotnet build tools/tests/Elf09Melee -c Release "-p:EngineBin=$bin" --artifacts-path "$work/build" -o "$work/runner"
rtk dotnet exec --runtimeconfig "$bin/OpenRA.runtimeconfig.json" --depsfile "$bin/OpenRA.deps.json" `
    "$work/runner/Elf09Melee.dll" --scenario Game.Mod=pw "Engine.EngineDir=$engine" `
    "Engine.ModSearchPaths=$work/mods,$engine/mods" "Engine.SupportDir=$env:OPENPW_SUPPORT" `
    Launch.Map=campaign-triggers-test Launch.Seed=45 Launch.MaxTicks=200 Game.Platform=Null Launch.Uncapped=true
```

Require exit code 0 and `retired=True redirected=True survived=True result=Success`. At W18 the Ranger still tracks destroyed actor 23. At W19 the same attack selects surrounded worker 24, clears its engagement and starts moving toward worker 25. W20 must retain that approach. At W100 Lua checks that only worker 25 took damage.
