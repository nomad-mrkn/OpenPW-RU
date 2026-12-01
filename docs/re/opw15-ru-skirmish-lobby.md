# OPW-15: the Russian skirmish lobby display path

Task row OPW-15 (tick 763): localize the lobby title, the Random and
Easy AI slot values, the converted map display names and the mode names
in the Russian locale, with an English control, preserving map
binaries and stable identities.

Worktree `opencode-opw15-skirmish-locale-763`, branch
`agent/opencode-opw15-skirmish-locale-763`, based on `d295969e403b65eda86ea334b54cee7778e4d8a8`
(OPW-12 release), engine pin `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`,
archive SHA256 `10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3`
(`mod.config`). The OPW-10 operator review names the four defects in
`D:/PW/openpw-pilot-evidence/README-OPW10-20261130.md` item 4
(screenshot `opw10-22-lobby.png`): «Skirmish Game», «Random», «Easy AI»,
«(4) Jurassic Legend v2.0», «Conquest».

## Traced bindings (pinned engine, before the patch)

Every value was traced from the widget to its data source before any
change. Line numbers are the pinned engine tree.

| Value | Widget | Binding | Source |
|---|---|---|---|
| «Skirmish Game» | `Label@SERVER_NAME`, `common\|chrome/lobby.yaml` | `LobbyLogic.cs:197` `name.GetText = () => orderManager.LobbyInfo.GlobalSettings.ServerName` | `OpenRA.Game/Game.cs:1073` `CreateLocalServer` sets `ServerSettings.Name = "Skirmish Game"` (hardcoded; skirmish servers are not LAN-advertised, `AdvertiseOnLocalNetwork = !isSkirmish`) |
| «Random» | faction dropdown / faction cell, `lobby-players.yaml` | `LobbyUtils.cs:597` `FluentProvider.GetMessage(factions[clientFaction].Name)` | `mods/pw/rules/world.yaml` `Faction@Random` → Fluent `faction-random.name` (`pw\|fluent/rules.ftl`) |
| «Easy AI» | slot dropdown / slot label | `LobbyUtils.cs:71` `map.GetMessage(b.Name)` and `:432/:459` `map.TryGetMessage(c.Name)` (a bot client's `Name` is its Fluent key) | `mods/pw/rules/ai.yaml` `ModularBot@Easy` → `bot-easy.name`; Medium and Campaign bots resolve the same way |
| «(4) Jurassic Legend v2.0» | `MAP_TITLE`, `lobby-mappreview.yaml`; map chooser item `TITLE` | `MapPreviewLogic.cs:106` `titleLabel.GetText = () => titleCache.Update(getMap().Map.Title)`; `MapChooserLogic.cs:559` `TruncateLabelToTooltip(titleLabel, preview.Title)` | raw `Map.Title` in `map.yaml`, written by `OpenRA.Mods.Pw/AssetInstaller/Maps.cs:357` (`Header`), the title read CP949 from the map binary at `Maps.cs:119` |
| «Conquest» | `MAP_TYPE`, `lobby-mappreview.yaml`; chooser `GAMEMODE_FILTER` and `DETAILS` | `MapPreviewLogic.cs:117-119` first `Map.Categories`; `MapChooserLogic.cs:453` `ShowItem`, `:568` details | `Categories: Conquest` written by `Maps.cs:496` (`MapYaml`) |

Consequences of the trace:

- The faction and bot names resolve through the mod's Fluent catalogs
  (`FluentProvider.TryGetModMessage` first), so a Russian overlay entry
  is the whole fix for them. No engine change is involved.
- The lobby title, the map title and the map type are **raw data**, not
  Fluent lookups; the mod owns no code in that path. Localizing them
  requires an engine change, delivered as the standalone patch below.
- `Map.ComputeUID` (`OpenRA.Game/Map/Map.cs:285`) hashes `map.yaml` and
  `map.bin`, so map metadata (Title, Categories) must never be edited
  for display purposes: that would change every converted map's stable
  identity and break the pinned conversion receipts. Display names
  therefore resolve at display time only.

## The delivered mechanism

1. **Catalogs.** `mods/pw/fluent/chrome.ftl` gains an English base
   section: `label-skirmish-game`, `map-category-conquest` and
   `map-title-<slug>` for the 18 lobby maps of a fresh conversion (the
   `Visibility: Lobby`, `Categories: Conquest` maps of the tick759 RU
   conversion; the `MissionSelector` campaign and Test maps are
   OPW-13/14 territory). `mods/pw/fluent/ru/ui.ftl` appends the Russian
   overrides. The RU catalog is loaded last
   (`pw-ui|ui.ftl`, `PwFileSystemLoader` mounts `pw|fluent/<locale>`),
   and `FluentBundle` uses `AddResourceOverriding`, so an overlay entry
   replaces the base message wholesale: `faction-random` is redefined
   with **both** `.name` and `.description` because a partial override
   would drop the English description and break the faction tooltip.
2. **Engine patch** `tools/patches/openra-skirmish-lobby-locale.patch`
   (applies on top of the pinned engine plus the MP3Sharp and Eluant
   dependency patches, exactly like the viewport patch):
   - `OpenRA.Game/Game.cs`: `CreateLocalServer` resolves
     `label-skirmish-game` through `FluentProvider.TryGetMessage` with
     the stock literal `"Skirmish Game"` as the fallback, so mods
     without the key keep today's behavior.
   - new `OpenRA.Mods.Common/Widgets/MapDisplayNames.cs`:
     `Title(string)` / `Category(string)` look up
     `map-title-<slug>` / `map-category-<slug>` and fall back to the raw
     metadata. The slug rule is copied verbatim from the converter
     (`Maps.cs` `Slug`): lower-case, `[^a-z0-9]+` → `-`, trimmed — the
     same rule that names the converted map folders, so a title and its
     folder agree by construction.
   - `MapPreviewLogic.cs` (MAP_TITLE, MAP_TYPE) and `MapChooserLogic.cs`
     (chooser titles, `GAMEMODE_FILTER` items, `DETAILS` type) resolve
     through the helpers. Untranslated metadata falls back to the raw
     value, so stock mods and mission maps are unaffected.
3. **Inventory.** `tools/ui-locale-smoke/engine-inventory.tsv` gains
   the 24 new rows (18 map titles, the category, the lobby title,
   `faction-random`, three bots). `EngineCoverage` requires the RU
   catalog to equal the inventory exactly, so the rows are part of the
   delivery; each new row is fully validated by the extended check
   (EN base resolution, RU overlay resolution, attribute parity).

## Interpretation choices recorded before coding

- **Lobby title: data creation, not the display bind.** Localizing
  `Game.CreateLocalServer` (one line, `OpenRA.Game`) covers every
  `SERVER_NAME` consumer — the skirmish lobby and the editor-exit
  lobby, which open the same `SERVER_LOBBY` window — while patching
  `LobbyLogic`'s bind would leave the raw English name in the LAN
  server list and any other `ServerName` surface. The fallback literal
  keeps stock mods identical.
- **All three bot names, not only Easy.** The check names «Easy AI»,
  but Easy, Medium and Campaign bots render in the same slot
  dropdown; a mixed English/Russian list would be a defect on one
  surface. Three keys, one line each.
- **Slug-keyed display names, not Uid-keyed.** The display path knows
  the title string, not the map Uid; the converter's slug of that
  title is the map's folder name, a stable identity already visible in
  the conversion receipts. Keying by it needs no new metadata and
  keeps the fallback exact.
- **Multiline descriptions resolve with the continuation space
  stripped** (Linguini normalization): the RU description matches the
  English shape ("Случайная сторона\nПри начале игры…"), which is what
  the engine renders and what the parity checks compare.

## Terminology

No original Russian source exists for these strings: the 2001 release
keeps the skirmish map names inside its map binaries in English, and
its UI had no OpenRA-style lobby. Terms follow the established overlay
glossary (the OPW-10a note):

- «Skirmish Game» → «Схватка» — the existing main-menu term
  (`button-singleplayer-menu-skirmish`).
- «Random» → «Случайная» (feminine, agreeing with the faction column
  header «Сторона»).
- «Easy/Medium/Campaign AI» → «Лёгкий бот» / «Средний бот» /
  «Бот кампании» — the overlay uses «Бот» for bot players
  (`label-bot-player`).
- «Conquest» → «Завоевание».
- The 18 map titles are drafted translations, e.g.
  «(4) Юрасская легенда v2.0», «(6) Охота на динозавров (исправленная)»;
  player counts and version markers stay in their original form.

## Replay

Run once on the final delivery; about one minute (two MSBuild
invocations, two nodes, isolated NuGet/env roots):

```powershell
& D:/PW/primitive-wars-goal/.venv/Scripts/python.exe -B tools/ui-locale-smoke/check_skirmish_lobby_locale.py `
  --engine-zip D:/PW/primitive-wars-goal/.runtime/coordinator/tick700-20261129/openra-source.zip `
  --portable   D:/PW/primitive-wars-goal/.runtime/coordinator/tick759-20261201/b/dist/OpenPW-dev-opw12-d295969e403b-x64-winportable.zip `
  --sdk        D:/PW/primitive-wars-goal/.runtime/coordinator/tick759-20261201/b/sdk `
  --feed       D:/PW/primitive-wars-goal/.runtime/coordinator/tick759-20261201/b/s/.runtime/nuget/feed `
  --geoip      D:/PW/openpw-pilot-build/engine/IP2LOCATION-LITE-DB1.IPV6.BIN.ZIP
```

Working directory: the fork worktree root. The script verifies the
pinned hashes (`ENGINE_ARCHIVE_SHA256`, the tick759 portable
`7e3c9b43…`, SDK `b74c001a…`, GeoIP `0f3ee961…`), stages the engine,
applies the dependency patches and the skirmish patch (forward apply,
then a reverse check like `package-windows.ps1` does for the viewport
patch), builds the patched `OpenRA.Game` and `OpenRA.Mods.Common`
(Release, `-maxcpucount:2`, pinned feed), builds the `LocaleSmoke`
harness against them, copies the `OpenRA.Mods.Pw.dll` loader from the
pinned portable, and prints:

- `OPW15_RU_SKIRMISH_LOBBY PASS` — resolves, through the production
  `PwFileSystemLoader` with the locale unset, `en` and `ru`: the lobby
  title («Схватка» / `Skirmish Game`), `faction-random.name` and
  `.description`, `bot-easy/medium/campaign.name`, and
  `MapDisplayNames.Title/Category` for all 18 lobby maps plus the
  named display cases («(4) Юрасская легенда v2.0», «Завоевание») and
  the raw-metadata fallbacks («Test: Unmapped», «Unknown»).
- `Regression OPW2_FORK_RU_UI_SMOKE PASS` — the committed smoke and
  the extended `EngineCoverage` pass with the additions: 1,048
  inventory ids equal the RU catalog, 1,472 patterns resolve (the
  1,447 of tick723 plus the 25 new: 18 titles, the category, the
  lobby title, faction-random's two fields, three bot names), 81
  English fallback patterns unchanged, none of the OPW-15 keys
  resolves identical to English in RU.

Focused tests (synthetic fixtures only): 13 pass — the four existing
locale-tool tests plus nine for this lane (the pin reader over three
inputs, EN/RU key parity, the slug rule against the converter source,
patch/helper regex equality, the override attribute shape, no-BOM CRLF
catalogs, frozen paths unchanged). `ruff check` and
`ruff format --check` pass on the two new Python files and on the whole
`tools/ui-locale-smoke/` folder.

Evidence of the run on this lane:
`.runtime/opw15-skirmish-locale-763/check/{commands.json,inputs.json,result.txt}`
plus the step logs; the manual pre-checks that produced the same
receipts are under `.runtime/opw15-skirmish-locale-763/` (`build.log`,
`harness-build.log`, `coverage.json`).

## Pin conflict reported (coordinator decides)

`tools/ui-locale-smoke/check_engine_locale.py` `authenticate_fork`
byte-compares every tracked `mods/pw` `.cs/.yaml/.ftl` file against
fork `cb5be481…`. Before this lane the only file that differed was the
append-only `mods/pw/fluent/ru/ui.ftl` (allowed by its `startswith`
rule); this delivery edits `mods/pw/fluent/chrome.ftl`, so a replay of
the OPW-10a check as pinned fails with
`Fork input differs from cb5be481: mods/pw/fluent/chrome.ftl`. The
conflict is inherent to OPW-15, not an oversight: the committed parity
assertions (`Program.cs`, `EngineCoverage`) require an English base
definition for every RU key in a catalog loaded before `pw-ui|ui.ftl`,
and every such catalog under `mods/pw` is byte-pinned by that check. I
did not weaken or patch the pin. The established resolution is the
coordinator's: update the `FORK` constant to the integrated Stage-1
revision (the `ru/ui.ftl` append-only contract carries over) and
re-run; the alternative is exempting the edited catalog, which weakens
the check and is not proposed. The same replay's
`authenticate_sources` is unaffected: the new inventory rows reference
`tools/patches/…` paths, which both authenticators ignore, and the
unpatched engine files the rows reference (`LobbyUtils.cs`, the fork
rules YAMLs) digest-match their pins with or without the skirmish
patch applied.

## Engine patch wiring proposal (shared patch wiring)

The patch follows the existing `tools/patches/openra-viewport-edge-scroll.patch`
pattern and needs the same one wiring point. Proposal — in
`packaging/windows/package-windows.ps1`, immediately after the
viewport step (line ~92), using the existing `$patchArgs`:

```powershell
Step 'Checking the skirmish lobby locale fix'
$skirmishPatch = Join-Path $root 'tools\patches\openra-skirmish-lobby-locale.patch'
& git.exe @patchArgs --reverse --check --quiet $skirmishPatch
if ($LASTEXITCODE -ne 0) {
    Invoke-Checked git.exe ($patchArgs + @($skirmishPatch))
}
```

`fetch-engine.sh` needs no change (build-time patch, like the viewport
fix). A local dev build applies it by hand first:

```
git -C <fork-root> apply --directory=engine tools/patches/openra-skirmish-lobby-locale.patch
```

Replay after wiring: the command above must print
`OPW15_RU_SKIRMISH_LOBBY PASS` on a clean stage, and a rebuilt
portable shows the localized lobby without changing any converted
`map.yaml`/`map.bin` (the conversion outputs of tick759 remain
byte-identical; the OPW-12a/b/c checks are unaffected because the
converter, `Campaign.cs`, `mods/pw/missions`, `mods/pw-content`,
`packaging/windows` and `mods/pw/mod.locale.yaml` are untouched — the
named check asserts this via `git diff --quiet HEAD -- <paths>`).

The packaging README still lists the four values among the known
Russian gaps (`packaging/windows/package-windows.ps1` line ~236); the
coordinator drops that line when rebuilding the release candidate.
