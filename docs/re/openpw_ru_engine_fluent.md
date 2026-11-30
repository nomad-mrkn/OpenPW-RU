# Russian OpenPW engine UI

The offline OPW-10a check covers the fork at
`cb5be481bcc3870b52811d89114d5e053eedd47e` and the production engine at
`a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`. The coordinator's
2026-11-29 owner decision defines the player-facing scope. Its applied copy is
`.runtime/coordinator/tick712-20261130/owner-decision-full-ru-ui.md` in the
coordinator checkout. Its SHA256 is
`453813a370d95d77af82f5a95b17c91c969e68e71cbfe7863b355b858533c07f`.

## Inventory

A key is reachable when the shipped PW layouts, registered hotkeys, or logic
used by those screens request it. The layout and code scan starts at
[mod.chrome.yaml](../../mods/pw/mod.chrome.yaml) and
[mod.yaml](../../mods/pw/mod.yaml). Following logic classes covers identifiers
selected at runtime, including settings defaults and dropdown choices, lobby
state and connection notices, save filters, replay compatibility, hotkey
contexts and keycodes. Fluent references are followed into terms. The
[inventory](../../tools/ui-locale-smoke/engine-inventory.tsv) records each ID,
its English definition, and the source locations that establish its use. Its
prefixes identify the engine source tree, the PW fork, and the base OPW-2
overlay. The check reads this inventory independently of the Russian catalog.

The inventory covers Gameplay, Input, Display, Audio, Hotkeys and Advanced.
It also covers first-run setup, pause and in-game menus, save and load, lobby
and multiplayer, common dialogs, and mission browser actions. Extras can
reach the editor and asset browser, and a lobby can enable the in-game debug
panel, so their labels and notifications are included. The locale manifest
registers the engine's English debug catalog before the existing overlay, as
the engine's stock mods do. The original 54 OPW-2 messages retain their text.
The inventory totals 1,023 messages and one referenced term.

The [fallback list](../../tools/ui-locale-smoke/engine-fallback.tsv) records
61 English entries and why the shipped PW UI does not request them. Examples
include the stock main menu replaced by the fork, and lobby options provided
by optional engine traits absent from PW rules and maps. All 61 resolve to
English through the production provider. Technical names, key names and
punctuation can match the English result. The coverage file lists those
patterns so reviewers can distinguish them from missing resolutions.

The source audit found no unresolved Fluent IDs in the covered entry points.
The corresponding source files are under `OpenRA.Mods.Common/Widgets/Logic/`.
The pinned binary draws several player-visible strings outside Fluent.

- InputSettingsLogic.cs uses raw enum names for the selected mouse scroll
  and zoom modifier values. The mouse scroll dropdown choices have localized
  strings. The selected scroll value can still show `Standard` or `Inverted`.
- InputSettingsLogic.cs and IntroductionPromptLogic.cs replace the literal
  `MODIFIER` with a fixed engine key name in the zoom help. The check preserves
  that substitution token.
- DisplaySettingsLogic.cs uses the enum name for the OpenGL profile choices
  and selected profile. Device names, network and map data, and user-entered
  strings come from their respective runtime sources.

## Terminology and provenance

The 2001 Russian release's Windows-1251 `D:/PW/ru-game/Readme.txt` supplies
«Опции», «Сохранить игру», «Загрузить игру», «Создать группу»,
«Перейти к последнему событию» and «Перемещать карту». Its SHA256 is
`1e4db3f0441d7a725aa08388ae7da2e2cce2d57d6748b6b4f814ea433c87d851`.
The coordinator checkout and its visible Git history lack
`docs/glossary_ru.md`. ADR-0004 and `docs/localization.md` reference it.
The candidate uses the release's wording where the concepts match and
translates engine additions in the existing overlay's terminology. It
preserves English Fluent selectors and defaults so the pinned engine's
manifest culture continues to work. Counts whose original variants only
distinguish one and other use count labels or abbreviations where needed
in Russian.

The production runtime comes from the hosted portable ZIP authenticated by
coordinator tick708, GitHub Actions run 46288948349, artifact 15320944284.
The check verifies the ZIP hash, the packaged `VERSION`, and the layout and
catalog bytes against the unpacked engine inputs. Each cited engine C#
source is checked against the SHA256 document checksum in a portable PDB
whose ID and stamp match the corresponding packaged DLL. The same check
binds `PwFileSystemLoader.cs` to the packaged PW assembly. Fork inputs
are checked against the base commit, with the candidate overlay and its
debug catalog registration checked separately.

## Offline replay

Run from the fork worktree using the shared Python and a .NET 10 SDK. The
paths below identify the inputs used in the worker replay.

```powershell
$localeArgs = @(
    '--portable', 'D:/PW/openpw-hosted-pilot/OpenPW-dev-cb5be48-x64-winportable.zip',
    '--engine-source', 'D:/PW/openpw-pilot-build/engine',
    '--ru-readme', 'D:/PW/ru-game/Readme.txt',
    '--dotnet', 'D:/PW/primitive-wars-worktrees/codex-opw6-p12-slots017-031-578/.runtime/inputs/sdk/dotnet.exe'
)
& D:/PW/primitive-wars-goal/.venv/Scripts/python.exe -B tools/ui-locale-smoke/check_engine_locale.py @localeArgs
```

The runner builds only the console harness against authenticated assemblies.
It runs the OPW-2 content fallback assertions on a disposable fixture and
the fork smoke with the locale unset, English, French and Russian. It checks
exact Russian catalog membership, Fluent values, attributes, references,
variables and select variants. Each message pattern is resolved through
the production loader and compared with the Russian overlay. The check
also resolves every excluded English pattern and requires an empty Fluent
diagnostic log before emitting `OPW10_RU_ENGINE_FLUENT PASS`.

Each run writes `commands.json`, `inputs.json`, `coverage.json` and the smoke
logs under `.runtime/opw10a-ru-engine-fluent-714/check-*/`. The worker
replay covered 1,447 Russian message patterns, 1,476 Russian resolution
scenarios and 81 English fallback patterns. Removing the Gameplay tab
translation in a disposable copy made the inventory check fail before it
wrote coverage. OPW-10 covers the GUI review of the integrated build.
