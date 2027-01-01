# Builds the Windows release of OpenPW on Windows: a self-contained game folder (players need no .NET install), an
# NSIS setup.exe and a portable zip. It does what the SDK's buildpackage.sh does, without the Linux tools that needs.
#
#   powershell -ExecutionPolicy Bypass -File packaging\windows\package-windows.ps1 [-Tag v0.1] [-OutputDir dist]
#       [-NoInstaller] [-Makensis C:\path\to\makensis.exe]
#
# Needs the .NET 10 SDK and, for the setup.exe, NSIS (winget install NSIS.NSIS). Only Git-tracked files under mods/
# are eligible for packaging. Players convert their own copy on first launch (mods/pw-content).
param(
	[string]$Tag = "dev-$(Get-Date -Format yyyyMMdd)",
	[string]$OutputDir,
	[switch]$NoInstaller,
	[string]$Makensis
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$platform = 'win-x64'

# mod.config holds KEY="value" lines shared with the SDK's shell scripts.
$config = @{}
foreach ($line in Get-Content (Join-Path $root 'mod.config')) {
	if ($line -match '^\s*([A-Z_]+)="(.*)"\s*$') { $config[$Matches[1]] = $Matches[2] }
}

$modId = $config['MOD_ID']
$engine = Join-Path $root $config['ENGINE_DIRECTORY']
$launcherName = $config['PACKAGING_WINDOWS_LAUNCHER_NAME']
if (-not $OutputDir) { $OutputDir = Join-Path $root 'dist' }
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$OutputDir = (Resolve-Path $OutputDir).Path
$build = Join-Path $PSScriptRoot 'build'

function Step([string]$text) { Write-Host "==> $text" -ForegroundColor Cyan }

function Invoke-Checked([string]$exe, [string[]]$arguments) {
	& $exe @arguments
	if ($LASTEXITCODE -ne 0) { throw "$exe failed with exit code $LASTEXITCODE" }
}

if (-not (Test-Path (Join-Path $engine 'OpenRA.slnx'))) {
	throw "Engine not found in $engine. Run make.cmd first."
}

function Find-Makensis {
	if ($Makensis) { return $Makensis }
	if ($env:MAKENSIS -and (Test-Path $env:MAKENSIS)) { return $env:MAKENSIS }

	$command = Get-Command makensis -ErrorAction SilentlyContinue
	if ($command) { return $command.Source }

	# The NSIS installer records its folder in the registry (default value of the NSIS key).
	foreach ($key in 'HKLM:\SOFTWARE\WOW6432Node\NSIS', 'HKLM:\SOFTWARE\NSIS') {
		$folder = (Get-ItemProperty -Path $key -ErrorAction SilentlyContinue).'(default)'
		if ($folder -and (Test-Path (Join-Path $folder 'makensis.exe'))) { return (Join-Path $folder 'makensis.exe') }
	}

	foreach ($candidate in "${env:ProgramFiles(x86)}\NSIS\makensis.exe", "$env:ProgramFiles\NSIS\makensis.exe") {
		if (Test-Path $candidate) { return $candidate }
	}

	# Chocolatey's portable packages keep it under their lib folder.
	$choco = if ($env:ChocolateyInstall) { $env:ChocolateyInstall } else { "$env:ProgramData\chocolatey" }
	if (Test-Path "$choco\lib") {
		$found = Get-ChildItem "$choco\lib" -Recurse -Filter makensis.exe -ErrorAction SilentlyContinue | Select-Object -First 1
		if ($found) { return $found.FullName }
	}

	return $null
}

$makensisPath = $null
if (-not $NoInstaller) {
	$makensisPath = Find-Makensis
	if (-not $makensisPath) {
		throw "NSIS not found. Install it (winget install NSIS.NSIS), pass -Makensis PATH, or pass -NoInstaller to build only the portable zip."
	}

	Write-Host "Using $makensisPath"
}

Step "Cleaning $build"
if (Test-Path $build) { Remove-Item -Recurse -Force $build }
New-Item -ItemType Directory $build | Out-Null

Step 'Checking the Windows engine patches'
$patchArgs = @('-C', $root, 'apply', "--directory=$($config['ENGINE_DIRECTORY'] -replace '^\./', '')")
foreach ($patchName in @('openra-viewport-edge-scroll.patch', 'openra-skirmish-lobby-locale.patch', 'openra-settings-values-fluent.patch',
        'openra-campaign-settings-ui.patch', 'openra-singleplayer-messages.patch', 'openra-ru-ui-polish.patch',
		'openra-language-settings.patch', 'openra-local-campaign-ack-drain.patch', 'openra-key-event-modifiers.patch',
		'openra-assault-assembly.patch', 'openra-assault-resume.patch', 'openra-hunt-save.patch', 'openra-hold-contact.patch', 'openra-hold-order.patch', 'openra-campaign-menu.patch', 'openra-campaign-menu-aliases.patch', 'openra-campaign-menu-active-stage.patch',
		'openra-verify-solo-replay.patch', 'openra-solo-replay-outcome.patch',
		'openra-record-solo-orders.patch', 'openra-record-solo-checksums.patch', 'openra-solo-replay-tail.patch')) {
	$patch = Join-Path $root "tools\patches\$patchName"
	$applyOptions = $patchArgs
	if ($patchName -eq 'openra-key-event-modifiers.patch') { $applyOptions += '--ignore-space-change' }
	& git.exe -c core.autocrlf=input @applyOptions --reverse --check --quiet $patch
	if ($LASTEXITCODE -eq 0) { continue }

	$companion = @{
		'openra-campaign-settings-ui.patch' = 'openra-language-settings.patch'
		'openra-ru-ui-polish.patch' = 'openra-campaign-menu.patch'
		'openra-campaign-menu.patch' = 'openra-campaign-menu-aliases.patch'
		'openra-verify-solo-replay.patch' = 'openra-solo-replay-outcome.patch'
	}[$patchName]
	if ($companion) {
		# Check both patches together so Git can reverse overlapping edits in memory.
		$pairedPatch = Join-Path $root "tools\patches\$companion"
		$combined = (Get-Content -Raw -LiteralPath $patch) + (Get-Content -Raw -LiteralPath $pairedPatch)
		$combined | & git.exe -c core.autocrlf=input @patchArgs --reverse --check --quiet
		if ($LASTEXITCODE -eq 0) { continue }
		if ($patchName -eq 'openra-ru-ui-polish.patch') {
			$aliases = Join-Path $root "tools\patches\openra-campaign-menu-aliases.patch"
			$combined += Get-Content -Raw -LiteralPath $aliases
			$combined | & git.exe -c core.autocrlf=input @patchArgs --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
		}
		if ($patchName -in 'openra-ru-ui-polish.patch', 'openra-campaign-menu.patch') {
			$activeStage = Join-Path $root "tools\patches\openra-campaign-menu-active-stage.patch"
			($combined + (Get-Content -Raw -LiteralPath $activeStage)) |
				& git.exe -c core.autocrlf=input @patchArgs --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
		}
		if ($patchName -eq 'openra-verify-solo-replay.patch') {
			$tail = Join-Path $root "tools\patches\openra-solo-replay-tail.patch"
			($combined + (Get-Content -Raw -LiteralPath $tail)) |
				& git.exe -c core.autocrlf=input @patchArgs --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
		}
	}

	Invoke-Checked git.exe ($applyOptions + @($patch))
}

Step 'Building the engine (self-contained)'
Push-Location $engine
try {
	Invoke-Checked dotnet @('publish', 'OpenRA.slnx', '-c', 'Release', '-r', $platform, '--self-contained', 'true', '--nologo',
		"-p:TargetPlatform=$platform", '-p:CopyGenericLauncher=False', "-p:CopyCncDll=$($config['PACKAGING_COPY_CNC_DLL'])",
		"-p:CopyD2kDll=$($config['PACKAGING_COPY_D2K_DLL'])", "-p:PublishDir=$build\")
}
finally { Pop-Location }

Step 'Building the mod'
Invoke-Checked dotnet @('publish', (Join-Path $root 'OpenPW.sln'), '-c', 'Release', '-r', $platform, '--self-contained', 'true',
	'--nologo', "-p:TargetPlatform=$platform", "-p:PublishDir=$build\")

Step 'Making the icon'
# A .ico with the artwork at each size as 32-bit bitmaps (the C# compiler, which embeds it in the launcher, can't read
# PNG-compressed icon entries).
Add-Type -AssemblyName System.Drawing
$icon = Join-Path $build "$modId.ico"
$entries = foreach ($size in 16, 24, 32, 48, 256) {
	$image = New-Object System.Drawing.Bitmap((Join-Path $root "packaging\artwork\icon_${size}x${size}.png"))
	$data = New-Object IO.MemoryStream
	$entry = New-Object IO.BinaryWriter($data)
	# BITMAPINFOHEADER; the height counts the colour rows and the transparency mask rows.
	$maskStride = [int][Math]::Ceiling($size / 32) * 4
	$entry.Write([uint32]40); $entry.Write([int32]$size); $entry.Write([int32](2 * $size))
	$entry.Write([uint16]1); $entry.Write([uint16]32); $entry.Write([uint32]0)
	$entry.Write([uint32]($size * $size * 4 + $maskStride * $size)); $entry.Write([int32]0); $entry.Write([int32]0)
	$entry.Write([uint32]0); $entry.Write([uint32]0)
	for ($y = $size - 1; $y -ge 0; $y--) {
		for ($x = 0; $x -lt $size; $x++) {
			$c = $image.GetPixel($x, $y)
			$entry.Write([byte]$c.B); $entry.Write([byte]$c.G); $entry.Write([byte]$c.R); $entry.Write([byte]$c.A)
		}
	}
	# All-zero AND mask: the alpha channel above decides transparency.
	$entry.Write((New-Object byte[] ($maskStride * $size)))
	$entry.Flush()
	$image.Dispose()
	[pscustomobject]@{ Size = $size; Bytes = $data.ToArray() }
}

$writer = New-Object IO.BinaryWriter([IO.File]::Create($icon))
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$entries.Count)
$offset = 6 + 16 * $entries.Count
foreach ($e in $entries) {
	$dimension = if ($e.Size -ge 256) { 0 } else { $e.Size }
	$writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([byte]0); $writer.Write([byte]0)
	$writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$e.Bytes.Length); $writer.Write([uint32]$offset)
	$offset += $e.Bytes.Length
}
foreach ($e in $entries) { $writer.Write($e.Bytes) }
$writer.Close()

Step "Building the $launcherName.exe launcher"
Invoke-Checked dotnet @('publish', (Join-Path $engine 'OpenRA.WindowsLauncher\OpenRA.WindowsLauncher.csproj'), '-c', 'Release',
	'-r', $platform, '--self-contained', 'true', '--nologo', "-p:TargetPlatform=$platform", "-p:LauncherName=$launcherName",
	"-p:ModID=$modId", "-p:FaqUrl=$($config['PACKAGING_FAQ_URL'])", "-p:InformationalVersion=$Tag", "-p:LauncherIcon=$icon",
	"-p:PublishDir=$build\")

Step 'Copying engine data'
# The engine's own build downloads this GeoIP database (fetch-geoip.sh); a fresh checkout may not have it yet.
$geoip = Join-Path $engine 'IP2LOCATION-LITE-DB1.IPV6.BIN.ZIP'
if (-not (Test-Path $geoip)) {
	Invoke-WebRequest -UseBasicParsing -OutFile $geoip `
		-Uri 'https://github.com/OpenRA/GeoIP-Database/releases/download/monthly/IP2LOCATION-LITE-DB1.IPV6.BIN.ZIP'
}

foreach ($file in 'AUTHORS', 'COPYING', 'IP2LOCATION-LITE-DB1.IPV6.BIN.ZIP', 'global mix database.dat') {
	Copy-Item -LiteralPath (Join-Path $engine $file) -Destination $build
}
Set-Content -Path (Join-Path $build 'VERSION') -Value $config['ENGINE_VERSION'] -NoNewline -Encoding ascii
Copy-Item -Recurse (Join-Path $engine 'glsl') (Join-Path $build 'glsl')
New-Item -ItemType Directory (Join-Path $build 'mods') | Out-Null
# common for every mod; common-content for the content installer screen (mods/pw-content).
foreach ($mod in 'common', 'common-content') {
	Copy-Item -Recurse (Join-Path $engine "mods\$mod") (Join-Path $build "mods\$mod")
}

Step 'Copying the mod (tracked files, excluding development maps)'
Push-Location $root
try {
	$tracked = git ls-files --cached -- mods
	if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed' }
}
finally { Pop-Location }

# Some campaign fixtures have numbered directories and more than one category.
$testMaps = @{}
foreach ($file in $tracked) {
	if ($file -match '^(mods/[^/]+/maps/[^/]+)/map\.yaml$') {
		$folder = $Matches[1]
		if (Select-String -LiteralPath (Join-Path $root $file) -Pattern '^Categories:\s*(?:[^,]+,\s*)*Test\s*(?:,|$)' -Quiet) {
			$testMaps[$folder] = $true
		}
	}
}

$copied = 0
foreach ($file in $tracked) {
	# The automated test maps (start-test, combat-test, ...) need the test harness and would only clutter the map list;
	# the Mod SDK's placeholder "Test Map" (maps/test) likewise.
	# The asset installer embeds the Lua helper it needs to export test maps onto locally converted terrain.
	if ($file -match '^mods/[^/]+/maps/([^/]+-test|test)/') { continue }
	if ($file -match '^(mods/[^/]+/maps/[^/]+)/' -and $testMaps.ContainsKey($Matches[1])) { continue }
	$target = Join-Path $build $file
	New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
	Copy-Item -LiteralPath (Join-Path $root $file) -Destination $target
	$copied++
}
Write-Host "    $copied files"

foreach ($manifest in "mods\$modId\mod.yaml", "mods\$modId-content\mod.yaml") {
	$path = Join-Path $build $manifest
	if (Test-Path $path) {
		# WriteAllText: UTF-8 without the byte order mark Windows PowerShell's Set-Content would add.
		[IO.File]::WriteAllText($path, ((Get-Content -Raw $path) -replace '(?m)^(\tVersion:).*$', "`$1 $Tag"))
	}
}

$portable = Join-Path $OutputDir "$($config['PACKAGING_INSTALLER_NAME'])-$Tag-x64-winportable.zip"
Step "Packing $portable"
if (Test-Path $portable) { Remove-Item $portable }

# The zip holds one folder: only the small OpenPW.exe (PortableLauncher.cs, which starts game\OpenPW.exe) and a readme
# at its top, the game in game\. It is portable: game\Support beside the game holds its settings, the converted
# content and the logs instead of %APPDATA%\OpenRA (the engine uses a Support folder when one exists beside it;
# Platform.InitializeSupportDir). Its settings ask for desktop OpenGL, as launch-game.cmd and the installer's shortcuts
# do: ANGLE, the engine's Windows default, crashed OpenPW at start. Not in the installed game, whose folder under
# Program Files isn't writable.
$top = $config['PACKAGING_INSTALLER_NAME']
$launcher = Join-Path ([IO.Path]::GetTempPath()) "$launcherName-portable-$PID.exe"
# The C# compiler of .NET Framework 4, which every Windows 10 and 11 PC (and the GitHub runner) has.
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /optimize+ "/win32icon:$icon" "/out:$launcher" (Join-Path $PSScriptRoot 'PortableLauncher.cs') | Out-Host
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }

$readme = @"
$($config['PACKAGING_DISPLAY_NAME']) $Tag

Run $launcherName.exe. Nothing needs installing: the game and its .NET runtime are in this folder.
OpenPW uses Russian by default. Set OPENPW_UI_LOCALE=en to launch in English.

On first launch it asks for your copy of Primitive Wars and converts its art, sounds, music and maps into
game\Support\Content: the folder the game is installed in, or a folder you copied the files of the CD into (the one
holding the Jw2_*.trc files). The original game files are not included.

Settings, replays and logs are kept in game\Support too, so deleting this folder removes everything.
If Windows says "Windows protected your PC", click "More info", then "Run anyway".
If the game crashes, please report it with the newest files from game\Support\Logs.

Some map titles and tooltips keep the language of the source files.
When upgrading, back up game\Support before converting your maps again. Older conversions can lack briefing pictures
and campaign result artwork.
"@

# Entries written one by one: Compress-Archive and ZipFile.CreateFromDirectory both store backslashes in the paths
# under Windows PowerShell, which other unzip tools mishandle.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
function Add-Text($zip, [string]$name, [string]$text) {
	$writer = New-Object IO.StreamWriter($zip.CreateEntry($name).Open(), (New-Object Text.UTF8Encoding($false)))
	try { $writer.Write($text) }
	finally { $writer.Dispose() }
}

$zip = [IO.Compression.ZipFile]::Open($portable, [IO.Compression.ZipArchiveMode]::Create)
try {
	foreach ($file in Get-ChildItem -Recurse -File $build) {
		$name = "$top/game/" + $file.FullName.Substring($build.Length + 1).Replace('\', '/')
		[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $name, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
	}

	[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $launcher, "$top/$launcherName.exe", [IO.Compression.CompressionLevel]::Optimal) | Out-Null
	Add-Text $zip "$top/README.txt" ($readme -replace "(?<!`r)`n", "`r`n")
	Add-Text $zip "$top/game/Support/settings.yaml" "Graphics:`n`tMode: PseudoFullscreen`n`tGLProfile: Modern`n"
}
finally {
	$zip.Dispose()
	Remove-Item -Force $launcher -ErrorAction SilentlyContinue
}

if ($makensisPath) {
	$setup = Join-Path $OutputDir "$($config['PACKAGING_INSTALLER_NAME'])-$Tag-x64.exe"
	Step "Building $setup"
	Invoke-Checked $makensisPath @('-V2', "-DSRCDIR=$build", "-DTAG=$Tag", "-DMOD_ID=$modId",
		"-DPACKAGING_WINDOWS_INSTALL_DIR_NAME=$($config['PACKAGING_WINDOWS_INSTALL_DIR_NAME'])",
		"-DPACKAGING_WINDOWS_LAUNCHER_NAME=$launcherName", "-DPACKAGING_DISPLAY_NAME=$($config['PACKAGING_DISPLAY_NAME'])",
		"-DPACKAGING_WEBSITE_URL=$($config['PACKAGING_WEBSITE_URL'])", "-DPACKAGING_AUTHORS=$($config['PACKAGING_AUTHORS'])",
		"-DPACKAGING_WINDOWS_REGISTRY_KEY=$($config['PACKAGING_WINDOWS_REGISTRY_KEY'])",
		"-DPACKAGING_WINDOWS_LICENSE_FILE=$(Join-Path $root $config['PACKAGING_WINDOWS_LICENSE_FILE'])",
		"-DOUTFILE=$setup", (Join-Path $PSScriptRoot 'buildpackage.nsi'))
}

Remove-Item -Recurse -Force $build
Step "Done. Output in $OutputDir"
