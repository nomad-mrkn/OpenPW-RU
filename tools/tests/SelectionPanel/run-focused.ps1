param(
    [Parameter(Mandatory = $true)][string]$ReplayRoot,
    [Parameter(Mandatory = $true)][string]$Dotnet,
    [Parameter(Mandatory = $true)][string]$CompileRecipe,
    [string]$Attempt = 'replay'
)

$ErrorActionPreference = 'Stop'
$source = (Resolve-Path "$PSScriptRoot/../../..").Path
$ReplayRoot = (Resolve-Path -LiteralPath $ReplayRoot).Path
$Dotnet = (Resolve-Path -LiteralPath $Dotnet).Path
if ($Attempt -notmatch '^[a-zA-Z0-9_-]+$') { throw 'Attempt must be a directory name.' }
$output = "$source/.runtime/opw36-selection-panel-955/$Attempt"
if (Test-Path -LiteralPath $output) { throw "Attempt already exists: $output" }

$expectedVersion = 'a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697'
if ((Get-Content -LiteralPath "$ReplayRoot/engine/VERSION") -cne $expectedVersion) { throw 'Engine version mismatch.' }
$engineHashes = @{
    'OpenRA.Game.dll' = '24c6e5af47e029acd343314270721a15f59d26c5d57109cc342236000317b493'
    'OpenRA.Mods.Common.dll' = '8c8eb2770883f0424fecf5cd0fb10597eacd9544c1c78c5672d5863d0c0b28f1'
    'OpenRA.Platforms.Null.dll' = '715998676d37b41f49029cf8e63a9d2a6e444c041645f88aff377d9d73d053c9'
}
foreach ($name in $engineHashes.Keys) {
    if ((Get-FileHash -LiteralPath "$ReplayRoot/engine/bin/$name").Hash -ne $engineHashes[$name]) {
        throw "Engine binary hash mismatch for $name"
    }
}

$engine = "$output/engine"
$bin = "$engine/bin"
$build = "$output/build"
$logs = "$output/logs"
New-Item -ItemType Directory -Path $build, $logs, "$output/temp" -Force | Out-Null
$env:OPENPW_UI_LOCALE = 'ru'
$env:DOTNET_CLI_HOME = "$output/dotnet-home"
$env:NUGET_PACKAGES = "$output/nuget"
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_UI_LANGUAGE = 'en-US'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:TEMP = "$output/temp"
$env:TMP = $env:TEMP

function Copy-ReplayTree($from, $to, $name) {
    & robocopy.exe $from $to /E /R:1 /W:1 /XJ /NFL /NDL /NJH /NJS /NP > "$output/copy-$name.log"
    if ($LASTEXITCODE -ge 8) { throw "Copy failed for $name with exit $LASTEXITCODE" }
}

function Invoke-Dotnet($name, [string[]]$command, $timeoutMs) {
    $arguments = ($command | ForEach-Object { '"' + $_ + '"' }) -join ' '
    ('"' + $Dotnet + '" ' + $arguments) | Set-Content -Encoding ascii "$output/$name.command.txt"
    $job = Start-Process -FilePath $Dotnet -ArgumentList $arguments -WorkingDirectory $source -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput "$output/$name.stdout.log" -RedirectStandardError "$output/$name.stderr.log"
    $null = $job.Handle
    if (!$job.WaitForExit($timeoutMs)) {
        $job.Kill()
        throw "$name timed out"
    }

    $job.ExitCode | Set-Content -Encoding ascii "$output/$name.exit.txt"
    if ($job.ExitCode -ne 0) {
        Get-Content -LiteralPath "$output/$name.stdout.log", "$output/$name.stderr.log" -Tail 30
        throw "$name failed with exit $($job.ExitCode)"
    }
}

Copy-ReplayTree "$ReplayRoot/engine" $engine engine
Copy-ReplayTree "$ReplayRoot/support" "$output/support" support
Copy-ReplayTree "$source/mods/pw" "$output/mods/pw" mod
$recipe = (Get-Content -LiteralPath $CompileRecipe -Raw).Replace('../../', "$source/")
[IO.File]::WriteAllText("$build/CompileMod.csproj", $recipe)

Invoke-Dotnet 'compile-mod' @('build', "$build/CompileMod.csproj", '-c', 'Release', "-p:EngineBin=$bin",
    '-m:1', '--disable-build-servers', '-p:UseSharedCompilation=false') 110000
Copy-Item -LiteralPath "$build/compiled/OpenRA.Mods.Pw.dll" -Destination $bin
Invoke-Dotnet 'compile-probe' @('build', "$PSScriptRoot/SelectionPanel.csproj", '-c', 'Release', "-p:EngineBin=$bin",
    "-p:BaseIntermediateOutputPath=$build/probe-obj/", '-o', "$build/probe",
    '-m:1', '--disable-build-servers', '-p:UseSharedCompilation=false') 110000
Copy-Item "$build/probe/SelectionPanel.*" -Destination $bin

Invoke-Dotnet 'focused' @('exec', '--additional-deps', "$bin/OpenRA.Game.deps.json",
    '--additional-deps', "$bin/OpenRA.Mods.Pw.deps.json", "$bin/SelectionPanel.dll",
    $engine, "$output/mods,$engine/mods", "$output/support", $logs) 110000
$results = Get-Content -LiteralPath "$output/focused.stdout.log"
if ($results -cnotcontains 'OPW36_SELECTION_PANEL_FOCUSED PASS') { throw 'Focused PASS result is missing.' }
$results
