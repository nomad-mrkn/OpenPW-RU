# OPW-25d Russian UI follow-up

The focused checks cover the Russian catalog, the default-language lookups,
conversion stage wiring, and the forum-account row at 1920×1080.
The task receipt `OPW25D_RU_UI_POLISH PASS` also requires the coordinator's
live acceptance on the rebuilt release candidate.

## Display paths and terminology

| Surface | Normal path and change |
| --- | --- |
| Units, buildings and neutral actors | Selection and command panels, production tooltips, and world tooltips already resolve the actor name keys through Fluent. The new locale catalog supplies the missing Russian `.name` attributes. The smoke covers all 127 actor name keys from the base rules catalog, including the existing Russian imp and berry-bush entries. |
| Commander | First-run and Gameplay settings display `Settings.SanitizedPlayerName`. Local sessions and the multiplayer handshake also use that lookup. A missing nickname uses «Командир» once the PW Fluent bundle is ready. The saved field stays unset for a default nickname. Reset restores this behavior, and explicitly stored and command-line names still pass through the usual sanitizer. |
| Conversion | The installer progress callback supplies the stage description for `pw-content-converting`. The conversion dialog resolves all nine IDs from `Stages.All` via its existing Russian overlay. The stage descriptions in `Stages.All` supply the fallback and the CLI output. |
| Campaign prefix | The in-game information title prefixes the map title with its first category. The engine resolves the display string «Кампания» for the existing `Campaign` category, including on previously converted maps. |
| Objective marker | The feedback could refer to the objectives list's `Primary` type or the action 13 script message with speaker `Objective`. The list now shows «Главная» in the type column and the script uses «Задание» for the speaker. Objective order, type, and description still use the existing mission data. |
| Battlefield Control | System, transient, feedback, join, and leave notifications obtain the localized default speaker «Командование» when emitted. The most recent mod bundle supplies the label after the conversion screen opens PW. Custom ChromeMetrics labels and explicit message speakers retain precedence. |
| Forum account | Settings → Gameplay reaches the common settings panel and its linked forum-account description. At 1920×1080 the 900-unit settings panel leaves a 646-unit label. When the current text exceeds that width, the logic enables wrapping, fits the label height, and grows the row before the usual scroll-panel reflow. A one-line description that fits retains its original geometry. |

`docs/glossary_ru.md` is absent, as recorded in
`docs/re/openpw_ru_engine_fluent.md`. Terminology follows the checked-in
Russian UI and the original Russian reference where they agree, including
«Строитель», «Силач», «Вертушка», «Баллиста», «Дино-боец» and
«Дино-разведчик». The welcome text uses «командир» and the campaign briefing
uses «Задание». «Командование» is the editorial translation for the default
system speaker. The Russian help uses «Дилофозавр» for the wild
`Dilophosaurus` where the actor display field says «Диплодок». The help
name agrees with the actor ID and its dinosaur type, so the catalog uses it.
Other wild names use standard Russian spellings where the display field
varies, for example «Паразауролоф» and «Рамфоринх». Local source extracts
are in the lane's ignored runtime folder.

The integration patch is `tools/patches/openra-ru-ui-polish.patch`.
`fetch-engine.sh`, `make.ps1`, and the Windows packager apply it after the
campaign-settings and single-player message patches. The locale catalog is
registered through `mod.chrome.yaml` before the existing Russian UI
overlay. This gives the lane its own files and leaves the OPW-31 locale
overlay, OPW-29 player globals, OPW-33 actor YAML and OPW-34 command panel
available to their owners. No merge hunk for a reserved file is needed.

## Focused check receipt

| Input | Pin |
| --- | --- |
| Published fork | `c2dd5d33f07277decfb08d78d06b9bbf8de18729` |
| Effective OpenRA baseline | `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697` |
| `tick700-20261129/openra-source.zip` | SHA-256 `10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3` |
| `tick868-20261202/package/OpenPW-v0.3-RU-x64-winportable.zip` | SHA-256 `10161ca298f0fb1e8a818e8a57af6b6afb3b5a49cb09bfa64784ef0e0e1c3fb2` |
| Shared SDK `dotnet.exe` | SHA-256 `b74c001a6f6f5c979f88eda19a8f782346ee17ecea6add3647ad05f5c6e2b8bd` |
| Russian terminology reference files | `Jw2_09.trc` SHA-256 `0d808f18f620fcc8a17eacc77bb5984e86084cd21af0c1d7ab74d88a6fc5fd90`, `PwHelp.chm` SHA-256 `992727cd8fee1c9687d1d5a8bfbd22cc6242fc596f77f930dc84ed1e58fabe11` |

The existing production Fluent loader smoke printed
`OPW2_FORK_RU_UI_SMOKE PASS` and `OPW25D_RU_UI_LOCALE_FOCUSED PASS`.
It checked all 127 actor name keys under unset, `en`, `fr`, and `ru`,
the five labels, and all nine Russian progress strings.

The local `ContentProbe` compiled the changed `PwContentLogic.cs` against
the published assemblies and printed
`OPW25D_PRODUCTION_STAGE_FALLBACK PASS`. It called the production stage
and status methods after switching through unset, Russian, English,
French, uppercase Russian, and unset again.

The focused pytest replay authenticated the source archive, applied the seven
existing patches from the published fork, and checked forward application and
reverse application of the new patch. It printed
`OPW25D_ACCOUNT_LAYOUT_FOCUSED PASS` and passed all 19 selected cases,
including the existing OPW-16 assertions. With the pinned FreeSans at UI
scale 100%, the English description measured 526 units and the Russian
description measured 836 units across a 646-unit label. The Russian lines
measured 608 and 225 units after wrapping. The row grew from 10 to 24 units
and moved the username and password controls down by 14 units. Ruff passed.

The shorter fetch/bootstrap patch stack also applied and reversed in order.
The existing campaign-settings patch needed LF in this Windows checkout to
apply to the archive. Its worktree bytes match the published blob and
`.gitattributes` now specifies LF for fresh checkouts.

Run the layout replay and regression checks from the fork root in Git Bash.
Pytest 9.1.1 uses Pillow 13.0.0 and PyYAML 6.0.3 from the shared environment.

```bash
set -o pipefail
lane=.runtime/opw25d-ru-ui-polish-877
export OPW25D_ENGINE_ARCHIVE=D:/PW/primitive-wars-goal/.runtime/coordinator/tick700-20261129/openra-source.zip
export PYTHONDONTWRITEBYTECODE=1
export PYTHONIOENCODING=utf-8
D:/PW/primitive-wars-goal/.venv/Scripts/python.exe -m pytest -q -p no:cacheprovider --basetemp="$lane/pytest-pass" tools/opw25d-ru-ui-polish/test_polish.py tools/first-run-settings-smoke/test_check_opw16.py
D:/PW/primitive-wars-goal/.venv/Scripts/ruff.exe check --no-cache tools/opw25d-ru-ui-polish/test_polish.py
```

Run the production loader smoke from the fork root in PowerShell. The build
compiles the test harness against the published assemblies.

```powershell
$lane = '.runtime/opw25d-ru-ui-polish-877'
$zip = 'D:/PW/primitive-wars-goal/.runtime/coordinator/tick868-20261202/package/OpenPW-v0.3-RU-x64-winportable.zip'
$sdk = 'D:/PW/primitive-wars-worktrees/codex-opw28b-singleplayer-message-panel-854/.runtime/opw28b-singleplayer-message-panel-854/sdk/dotnet.exe'
if ((Get-FileHash $zip).Hash -ne '10161ca298f0fb1e8a818e8a57af6b6afb3b5a49cb09bfa64784ef0e0e1c3fb2') { throw 'Portable hash mismatch' }
if ((Get-FileHash $sdk).Hash -ne 'b74c001a6f6f5c979f88eda19a8f782346ee17ecea6add3647ad05f5c6e2b8bd') { throw 'SDK hash mismatch' }
& D:/PW/primitive-wars-goal/.venv/Scripts/python.exe -m zipfile -e $zip "$lane/portable"
$game = (Resolve-Path "$lane/portable/OpenPW/game").Path
$env:DOTNET_CLI_HOME = Join-Path $PWD "$lane/dotnet-home"
$env:DOTNET_PROCESSOR_COUNT = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:NUGET_PACKAGES = Join-Path $PWD "$lane/nuget"
& $sdk build tools/ui-locale-smoke/LocaleSmoke.csproj "-p:OpenRABin=$game" "-p:BaseIntermediateOutputPath=$(Join-Path $PWD "$lane/smoke-obj/")" -p:UseSharedCompilation=false -p:NuGetAudit=false -m:1 -o "$lane/smoke-bin" --nologo
if ($LASTEXITCODE) { throw 'Locale smoke build failed' }
Copy-Item -LiteralPath "$game/OpenRA.Mods.Pw.dll", "$game/OpenRA.Mods.Pw.deps.json" -Destination "$lane/smoke-bin"
& $sdk "$lane/smoke-bin/LocaleSmoke.dll" mods $game "$lane/locale-support" --ru-ui-polish
```

With the same PowerShell variables, replay the production stage probe
from the ignored lane folder. The probe compiles the worktree source
alongside the published type. The build suppresses that expected
duplicate-type diagnostic and binds the test to the worktree source.

```powershell
$probe = "$lane/content-probe"
& $sdk build "$probe/ContentProbe.csproj" "-p:OpenRABin=$game" "-p:RepoRoot=$PWD" -p:NoWarn=CS0436 -p:UseSharedCompilation=false -p:NuGetAudit=false -m:1 -o "$probe/bin" --nologo
if ($LASTEXITCODE) { throw 'Content probe build failed' }
& $sdk "$probe/bin/ContentProbe.dll" $game
```

## Coordinator live acceptance at 1920×1080

Use the rebuilt candidate in Russian with a disposable support profile.

1. Open a fresh profile's game-files dialog, browse to a licensed copy,
   and install. Capture Russian labels while conversion is running.
2. Open the first-run introduction and Settings → Gameplay. Verify
   «Командир» with a fresh or reset nickname. Enter a custom name, reopen
   Settings and the skirmish lobby, and verify that name. Return to Gameplay
   and capture the complete forum-account description above the login fields.
3. In a mission or skirmish, select units and hover production slots and
   world actors. Spot-check a unit from each faction and a wild actor.
4. Open an active campaign mission's in-game menu and select «Задания».
   Capture the «Кампания» title and «Главная» type marker. When a mission
   emits an action 13 message, check «Задание» in the message history.
5. In the skirmish lobby, change a map option such as fog of war. Check
   the system line's «Командование» speaker in the lobby chat.

The coordinator still needs a candidate build of the patched engine, the
1920×1080 live receipt, and `step_check` before closing OPW-25d.

## Release names from the tick 1000 review

The operator saw English names in the OPW-37 completion notices on `4b2dc66`,
whose manifest predates the OPW-25d overlay. OPW-37 completion notices and
the production panel resolve `Tooltip.Name` through `FluentProvider`. This
check treats the reported names as the House actor and the Sanctuary research
entry. The research entry and the Chief's separate ability button have distinct
keys.

| Configured name key | English | Russian |
| --- | --- | --- |
| `actor-primitive-house.name` | House | Дом |
| `actor-primitive-upgrade-fall-out-for-chief.name` | Improve Fall out for Chief | Исследовать умение вождя насылать порчу |

The House translation already agrees with the Russian `Jw2_09.trc` member
`House.chr` at `0x10c`. The Russian `Jw2_10.trc` member `Upgrade.upi` supplies
the research label as a CP1251 string at `0x398`. The same offset in the English
archive gives the existing English label. Russian `Chief.chr` and `Fall out.maz`
confirm the terminology «Вождь» and «Порча».

`LocaleSmoke --ru-ui-polish` reads both configured `Tooltip.Name` keys with
OpenRA's MiniYaml loader and checks their resolved labels. The focused pytest
checks the Builder's construction list and the research entry's Sanctuary queue.
`OPW25D_RELEASE_NAMES_FOCUSED PASS`, the execution commands, source pins, and
logs are recorded under `.runtime/opw25d-release-names-1018/`. The combined pilot
will verify both names in the completion notices.
