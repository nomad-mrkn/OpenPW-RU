####### The starting point for the script is the bottom #######

###############################################################
########################## FUNCTIONS ##########################
###############################################################
function All-Command
{
	If (!(Test-Path "*.sln"))
	{
		Write-Host "No custom solution file found. Aborting." -ForegroundColor Red
		return
	}

	if ((CheckForDotnet) -eq 1)
	{
		return
	}

	Write-Host "Building $modID in" $configuration "configuration..." -ForegroundColor Cyan
	dotnet build -c $configuration --nologo -p:TargetPlatform=win-x64

	if ($lastexitcode -ne 0)
	{
		Write-Host "Build failed. If just the development tools failed to build, try installing Visual Studio. You may also still be able to run the game." -ForegroundColor Red
		exit 1
	}
	else
	{
		Write-Host "Build succeeded." -ForegroundColor Green
	}
}

function Clean-Command
{
	If (!(Test-Path "*.sln"))
	{
		Write-Host "No custom solution file found - nothing to clean. Aborting." -ForegroundColor Red
		return
	}

	if ((CheckForDotnet) -eq 1)
	{
		return
	}

	Write-Host "Cleaning $modID..." -ForegroundColor Cyan

	dotnet clean /nologo
	Remove-Item ./*/obj -Recurse -ErrorAction Ignore
	Remove-Item env:ENGINE_DIRECTORY/bin -Recurse -ErrorAction Ignore
	Remove-Item env:ENGINE_DIRECTORY/*/obj -Recurse -ErrorAction Ignore

	Write-Host "Clean complete." -ForegroundColor Green
}

function Version-Command
{
	if ($command.Length -gt 1)
	{
		$version = $command[1]
	}
	elseif (Get-Command 'git' -ErrorAction SilentlyContinue)
	{
		$gitRepo = git rev-parse --is-inside-work-tree
		if ($gitRepo)
		{
			$version = git name-rev --name-only --tags --no-undefined HEAD 2>$null
			if ($version -eq $null)
			{
				$version = "git-" + (git rev-parse --short HEAD)
			}
		}
		else
		{
			Write-Host "Not a git repository. The version will remain unchanged." -ForegroundColor Red
		}
	}
	else
	{
		Write-Host "Unable to locate Git. The version will remain unchanged." -ForegroundColor Red
	}

	if ($version -ne $null)
	{
		$mod = "mods/" + $modID + "/mod.yaml"
		$replacement = (gc $mod) -Replace "Version:.*", ("Version: {0}" -f $version)
		sc $mod $replacement

		$prefix = $(gc $mod) | Where { $_.ToString().EndsWith(": User") }
		if ($prefix -and $prefix.LastIndexOf("/") -ne -1)
		{
			$prefix = $prefix.Substring(0, $prefix.LastIndexOf("/"))
		}
		$replacement = (gc $mod) -Replace ".*: User", ("{0}/{1}: User" -f $prefix, $version)
		sc $mod $replacement

		Write-Host ("Version strings set to '{0}'." -f $version)
	}
}

function Test-Command
{
	if ((CheckForUtility) -eq 1)
	{
		return
	}

	Write-Host "Testing $modID mod MiniYAML..." -ForegroundColor Cyan
	InvokeCommand "$utilityPath $modID --check-yaml"
}

function Check-Command
{
	If (!(Test-Path "*.sln"))
	{
		Write-Host "No custom solution file found. Skipping static code checks." -ForegroundColor Cyan
		return
	}

	Write-Host "Compiling $modID in Debug configuration..." -ForegroundColor Cyan

	dotnet clean -c Debug --nologo --verbosity minimal
	dotnet build -c Debug --nologo -warnaserror -p:TargetPlatform=win-x64

	if ($lastexitcode -ne 0)
	{
		Write-Host "Build failed." -ForegroundColor Red
	}

	if ((CheckForUtility) -eq 0)
	{
		Write-Host "Checking $modID for explicit interface violations..." -ForegroundColor Cyan
		InvokeCommand "$utilityPath $modID --check-explicit-interfaces"

		Write-Host "Checking $modID for incorrect conditional trait interface overrides..." -ForegroundColor Cyan
		InvokeCommand "$utilityPath $modID --check-conditional-trait-interface-overrides"
	}
}

function Check-Scripts-Command
{
	if ((Get-Command "luac.exe" -ErrorAction SilentlyContinue) -ne $null)
	{
		Write-Host "Testing Lua scripts..." -ForegroundColor Cyan
		foreach ($script in ls "mods/*/maps/*/*.lua")
		{
			luac -p $script
		}
		Write-Host "Check completed!" -ForegroundColor Green
	}
	else
	{
		Write-Host "luac.exe could not be found. Please install Lua." -ForegroundColor Red
	}
}

function CheckForUtility
{
	if (Test-Path $utilityPath)
	{
		return 0
	}

	Write-Host "OpenRA.Utility.exe could not be found. Build the project first using the `"all`" command." -ForegroundColor Red
	return 1
}

function CheckForDotnet
{
	if ((Get-Command "dotnet" -ErrorAction SilentlyContinue) -eq $null)
	{
		Write-Host "The 'dotnet' tool is required to compile OpenRA. Please install the .NET 6.0 SDK and try again. https://dotnet.microsoft.com/download/dotnet/6.0" -ForegroundColor Red
		return 1
	}

	return 0
}

function Apply-EngineUiPatches($directory)
{
	$patchDirectory = "--directory=$($directory.Replace('\', '/'))"
	foreach ($name in 'openra-campaign-settings-ui.patch', 'openra-singleplayer-messages.patch', 'openra-ru-ui-polish.patch',
		'openra-high-resolution-world-rendering.patch', 'openra-sprite-texture-scale.patch', 'openra-language-settings.patch',
		'openra-local-campaign-ack-drain.patch', 'openra-key-event-modifiers.patch', 'openra-notification-bounds.patch', 'openra-window-parent.patch', 'openra-load-save-filters.patch', 'openra-skirmish-lobby-locale.patch', 'openra-save-preview-locale.patch', 'openra-save-labels.patch', 'openra-save-timing.patch', 'openra-save-filter-combination.patch', 'openra-replay-player-match.patch', 'openra-convoy-wait.patch', 'openra-assault-assembly.patch', 'openra-assault-resume.patch', 'openra-hunt-save.patch', 'openra-hold-contact.patch', 'openra-hold-order.patch', 'openra-campaign-menu.patch', 'openra-campaign-menu-aliases.patch', 'openra-campaign-menu-active-stage.patch', 'openra-verify-solo-replay.patch', 'openra-solo-replay-outcome.patch', 'openra-record-solo-orders.patch', 'openra-record-solo-checksums.patch', 'openra-solo-replay-tail.patch')
	{
		$patch = "tools/patches/$name"
		$applyOptions = @($patchDirectory)
		# Existing Windows checkouts may still have CRLF copies of these patches.
		if ($name -in 'openra-high-resolution-world-rendering.patch', 'openra-key-event-modifiers.patch') {
			$applyOptions += '--ignore-space-change'
		}
		git.exe -c core.autocrlf=input apply @applyOptions --reverse --check --quiet $patch
		if ($LASTEXITCODE -eq 0) { continue }

		if ($name -eq 'openra-campaign-settings-ui.patch')
		{
			# Check both patches in one input so Git can reverse the overlapping launcher edits in memory.
			$languagePatch = "tools/patches/openra-language-settings.patch"
			((Get-Content -Raw -LiteralPath $patch) + (Get-Content -Raw -LiteralPath $languagePatch)) |
				git.exe -c core.autocrlf=input apply @applyOptions --ignore-space-change --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
		}

		if ($name -in 'openra-ru-ui-polish.patch', 'openra-campaign-menu.patch')
		{
			# Check each installed prefix of the overlapping menu patches.
			$combined = Get-Content -Raw -LiteralPath $patch
			if ($name -eq 'openra-ru-ui-polish.patch')
			{
				$combined += Get-Content -Raw -LiteralPath "tools/patches/openra-campaign-menu.patch"
				$combined | git.exe -c core.autocrlf=input apply @applyOptions --reverse --check --quiet
				if ($LASTEXITCODE -eq 0) { continue }
			}

			$combined += Get-Content -Raw -LiteralPath "tools/patches/openra-campaign-menu-aliases.patch"
			$combined | git.exe -c core.autocrlf=input apply @applyOptions --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
			($combined + (Get-Content -Raw -LiteralPath "tools/patches/openra-campaign-menu-active-stage.patch")) |
				git.exe -c core.autocrlf=input apply @applyOptions --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
		}

		if ($name -eq 'openra-verify-solo-replay.patch')
		{
			$outcomePatch = "tools/patches/openra-solo-replay-outcome.patch"
			$combined = (Get-Content -Raw -LiteralPath $patch) + (Get-Content -Raw -LiteralPath $outcomePatch)
			$combined | git.exe -c core.autocrlf=input apply @applyOptions --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
			($combined + (Get-Content -Raw -LiteralPath "tools/patches/openra-solo-replay-tail.patch")) |
				git.exe -c core.autocrlf=input apply @applyOptions --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
		}

		if ($name -eq 'openra-save-preview-locale.patch')
		{
			# Check both patches in one input so Git can reverse the overlapping save label edits in memory.
			$labelsPatch = "tools/patches/openra-save-labels.patch"
			((Get-Content -Raw -LiteralPath $patch) + (Get-Content -Raw -LiteralPath $labelsPatch)) |
				git.exe -c core.autocrlf=input apply @applyOptions --reverse --check --quiet
			if ($LASTEXITCODE -eq 0) { continue }
		}

		git.exe apply @applyOptions $patch
		if ($LASTEXITCODE -ne 0)
		{
			throw "Could not apply $patch."
		}
	}
}

function WaitForInput
{
	Write-Host "Press enter to continue."
	while ($true)
	{
		if ([System.Console]::KeyAvailable)
		{
			exit
		}
		Start-Sleep -Milliseconds 50
	}
}

function ReadConfigLine($line, $name)
{
	$prefix = $name + '='
	if ($line.StartsWith($prefix))
	{
		[Environment]::SetEnvironmentVariable($name, $line.Replace($prefix, '').Replace('"', ''))
	}
}

function ParseConfigFile($fileName)
{
	$names = @("MOD_ID", "ENGINE_VERSION", "ENGINE_BASE_VERSION", "ENGINE_ARCHIVE_SHA256",
		"AUTOMATIC_ENGINE_MANAGEMENT", "AUTOMATIC_ENGINE_SOURCE",
		"AUTOMATIC_ENGINE_EXTRACT_DIRECTORY", "AUTOMATIC_ENGINE_TEMP_ARCHIVE_NAME", "ENGINE_DIRECTORY")

	$reader = [System.IO.File]::OpenText($fileName)
	while($null -ne ($line = $reader.ReadLine()))
	{
		foreach ($name in $names)
		{
			ReadConfigLine $line $name
		}
	}
	$reader.Close()

	$missing = @()
	foreach ($name in $names)
	{
		if (!([System.Environment]::GetEnvironmentVariable($name)))
		{
			$missing += $name
		}
	}

	if ($missing)
	{
		Write-Host "Required mod.config variables are missing:"
		foreach ($m in $missing)
		{
			Write-Host "   $m"
		}
		Write-Host "Repair your mod.config (or user.config) and try again."
		WaitForInput
		exit
	}
}

function InvokeCommand
{
	param($expression)
	# $? is the return value of the called expression
	# Invoke-Expression itself will always succeed, even if the invoked expression fails
	# So temporarily store the return value in $success
	$expression += '; $success = $?'
	Invoke-Expression $expression
	if ($success -eq $False)
	{
		exit 1
	}
}

###############################################################
############################ Main #############################
###############################################################
if ($PSVersionTable.PSVersion.Major -clt 3)
{
    Write-Host "The makefile requires PowerShell version 3 or higher." -ForegroundColor Red
    Write-Host "Please download and install the latest Windows Management Framework version from Microsoft." -ForegroundColor Red
    WaitForInput
}

if ($args.Length -eq 0)
{
	Write-Host "Command list:"
	Write-Host ""
	Write-Host "  all             Builds the game, its development tools and the mod dlls."
	Write-Host "  version         Sets the version strings for all mods to the latest"
	Write-Host "                  version for the current Git branch."
	Write-Host "  clean           Removes all built and copied files."
	Write-Host "                  from the mods and the engine directories."
	Write-Host "  test            Tests the mod's MiniYAML for errors."
	Write-Host "  check           Checks .cs files for StyleCop violations."
	Write-Host "  check-scripts   Checks .lua files for syntax errors."
	Write-Host ""
	$command = (Read-Host "Enter command").Split(' ', 2)
}
else
{
	$command = $args
}

# Set the working directory for our IO methods
$templateDir = $pwd.Path
[System.IO.Directory]::SetCurrentDirectory($templateDir)

# Load the environment variables from the config file
# and get the mod ID from the local environment variable
ParseConfigFile "mod.config"

if (Test-Path "user.config")
{
	ParseConfigFile "user.config"
}

$modID = $env:MOD_ID

$env:MOD_SEARCH_PATHS = "./mods,$env:ENGINE_DIRECTORY/mods"
$env:ENGINE_DIR = ".." # Set to potentially be used by the Utility and different than $env:ENGINE_DIRECTORY, which is for the script.

# The engine's NuGet.CommandLine tooling package has a known advisory (NU1901) that newer .NET SDKs report; the
# -warnaserror check builds (ours and the engine's) would fail on it. MSBuild reads this as the NuGetAudit property.
$env:NuGetAudit = "false"

# Fetch the engine if required
if ($command -eq "all" -or $command -eq "clean" -or $command -eq "check")
{
	$versionFile = $env:ENGINE_DIRECTORY + "/VERSION"
	$currentEngine = ""
	if (Test-Path $versionFile)
	{
		$reader = [System.IO.File]::OpenText($versionFile)
		$currentEngine = $reader.ReadLine()
		$reader.Close()
	}

	if ($currentEngine -ne "" -and $currentEngine -eq $env:ENGINE_VERSION)
	{
		if ($command -ne "clean") { Apply-EngineUiPatches $env:ENGINE_DIRECTORY }
		cd $env:ENGINE_DIRECTORY
		Invoke-Expression ".\make.cmd $command"
		Write-Host ""
		cd $templateDir
	}
	elseif ($env:AUTOMATIC_ENGINE_MANAGEMENT -ne "True")
	{
		Write-Host "Automatic engine management is disabled."
		Write-Host "Please manually update the engine to version $env:ENGINE_VERSION."
		WaitForInput
	}
	else
	{
		Write-Host "OpenRA engine version $env:ENGINE_VERSION is required."

		if (Test-Path $env:ENGINE_DIRECTORY)
		{
			if ($currentEngine -ne "")
			{
				Write-Host "Deleting engine version $currentEngine."
			}
			else
			{
				Write-Host "Deleting existing engine (unknown version)."
			}

			rm $env:ENGINE_DIRECTORY -r
		}

		Write-Host "Downloading engine..."

		if (Test-Path $env:AUTOMATIC_ENGINE_EXTRACT_DIRECTORY)
		{
			rm $env:AUTOMATIC_ENGINE_EXTRACT_DIRECTORY -r
		}

		$url = $env:AUTOMATIC_ENGINE_SOURCE
		$url = $url.Replace("$", "").Replace("{ENGINE_VERSION}", $env:ENGINE_VERSION).Replace("{ENGINE_BASE_VERSION}", $env:ENGINE_BASE_VERSION)

		mkdir $env:AUTOMATIC_ENGINE_EXTRACT_DIRECTORY > $null
		$dlPath = Join-Path $pwd $env:AUTOMATIC_ENGINE_EXTRACT_DIRECTORY
		$dlPath = Join-Path $dlPath (Split-Path -leaf $env:AUTOMATIC_ENGINE_TEMP_ARCHIVE_NAME)

		$client = new-object System.Net.WebClient
		[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
		$archiveStream = $null
		$sha256 = $null
		try
		{
			$client.DownloadFile($url, $dlPath)
			$archiveStream = [System.IO.File]::OpenRead($dlPath)
			$sha256 = [System.Security.Cryptography.SHA256]::Create()
			$archiveHash = [System.BitConverter]::ToString($sha256.ComputeHash($archiveStream)).Replace("-", "")
		}
		catch
		{
			throw
		}
		finally
		{
			if ($archiveStream) { $archiveStream.Dispose() }
			if ($sha256) { $sha256.Dispose() }
		}
		if ($archiveHash -ne $env:ENGINE_ARCHIVE_SHA256)
		{
			throw "Downloaded OpenRA archive does not match engine base $env:ENGINE_BASE_VERSION."
		}

		Add-Type -assembly "system.io.compression.filesystem"
		[io.compression.zipfile]::ExtractToDirectory($dlPath, $env:AUTOMATIC_ENGINE_EXTRACT_DIRECTORY)
		rm $dlPath

		$extractedDir = Join-Path $env:AUTOMATIC_ENGINE_EXTRACT_DIRECTORY "OpenRA-$env:ENGINE_BASE_VERSION"
		git.exe apply "--directory=$($extractedDir.Replace('\', '/'))" packaging/mp3sharp/openra-1.0.5-opw7.1.patch
		if ($LASTEXITCODE -ne 0)
		{
			throw "Could not apply OpenRA downstream pin $env:ENGINE_VERSION."
		}
		git.exe apply --unidiff-zero "--directory=$($extractedDir.Replace('\', '/'))" packaging/eluant/openra-1.0.23-opw6.697.patch
		if ($LASTEXITCODE -ne 0)
		{
			throw "Could not apply OpenRA Eluant dependency pin $env:ENGINE_VERSION."
		}
		Apply-EngineUiPatches $extractedDir
		Move-Item -LiteralPath $extractedDir -Destination $env:ENGINE_DIRECTORY -ErrorAction Stop

		rm $env:AUTOMATIC_ENGINE_EXTRACT_DIRECTORY -r

		# HACK: Remove bogus lint check that the Example mod can't possibly pass
		# because to do so it would need to define a lot of excess things surrounding resources.
		rm $env:ENGINE_DIRECTORY/OpenRA.Mods.Common/Lint/CheckFluentReferences.cs

		cd $env:ENGINE_DIRECTORY
		Invoke-Expression ".\make.cmd version $env:ENGINE_VERSION"
		Invoke-Expression ".\make.cmd $command"
		Write-Host ""
		cd $templateDir
	}
}

$utilityPath = $env:ENGINE_DIRECTORY + "/bin/OpenRA.Utility.exe"

$configuration = "Release"
if ($args.Contains("CONFIGURATION=Debug"))
{
	$configuration = "Debug"
}

$execute = $command
if ($command.Length -gt 1)
{
	$execute = $command[0]
}

switch ($execute)
{
	"all" { All-Command }
	"version" { Version-Command }
	"clean" { Clean-Command }
	"test" { Test-Command }
	"check" { Check-Command }
	"check-scripts" { Check-Scripts-Command }
	Default { Write-Host ("Invalid command '{0}'" -f $command) }
}

# In case the script was called without any parameters we keep the window open
if ($args.Length -eq 0)
{
	WaitForInput
}
