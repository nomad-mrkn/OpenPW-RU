# OPW-13/OPW-14: source-backed Russian campaign names and briefings

Scope: the mission browser group, the mission list, the in-game info (objectives)
header and every briefing surface show the source edition's own campaign names,
with real line breaks. Delivered on the pinned engine
`a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`; the mod repo never
changes engine code. Artifacts and original-derived text stay under
`.runtime/opw13-14-campaign-locale-763/`.

## What the two editions actually say

The campaign text of each scenario is one P_SCENA section in `JW2_06.TRC`
(docs/formats/campaign.md): the header at +8, the intro story at +0x808, the
ending at +0x1808. Both local editions were read read-only:

- Russian: `D:\Primitive Wars\Jw2_06.trc`, SHA-256
  `8c102e86e6c8611b4600207ee78b9a686f8302433546e9063799cd73f52d733b`
  (Windows-1251, `Pw.exe` of the 2001 «Доисторические войны» release by Wizard
  Soft / Руссобит-М; its `Readme.txt` hashes to the OPW-10a-pinned
  `1e4db3f0441d7a725aa08388ae7da2e2cce2d57d6748b6b4f814ea433c87d851`).
- English: `D:\PW\game-src\Jw2_06.trc`, SHA-256
  `57697f389d99953c30e3f431b72d94cc0f4e7fae0921f5d1e2c62218127e06b3`
  (CP949/ASCII).

The Russian header does not use the English field labels. Across all 48
scenarios (checked, `.runtime/.../campaign-fields.txt`):

- the title is under «Название :» (48 of 48);
- the objective is under «Цель :» (9 missions, among them P08 and P10) or
  «Цели :» (39 missions); the label is kept per mission in the briefing;
- the Russian edition adds a «Место :» (place) line the English one has no
  counterpart for — recorded, not shown (the briefing template never had a
  place line);
- the first header line is the stage heading: «Первобытные Этап 1» (P01),
  «Эльфы Этап 1» (E01), «Тиранос Этап 1» (T01), «Демоны Этап 1» (D01). Those
  four race names are what the converter's `RaceTitles` map uses; the English
  headings ("The Primitives Stage 1", "Elves Stage 1", …) name no race beyond
  the word itself, so the English conversion keeps titling the race with its
  id ("Primitive 1: Battle at Sellbaros"), exactly as before.

Before the fix the converter looked for `Title`/`Objective` only, so every
Russian conversion fell back to the scenario code: map titles «Primitive N:
PNN», briefing «Первобытные Этап 1\nTitle: P01\nObjective: P01\n\n…» — and the
English briefing rendered the same literal two-character `\n`, because a
MiniYaml value cannot carry a line break at all (`Campaign.YamlLine` wrote
`\n` literally and nothing in the engine turns it back; `WidgetUtils.WrapText`
splits on real '\n' only).

## How the briefing gets real line breaks

`MissionData.Briefing` is a Fluent reference on every briefing surface:
`MissionBrowserLogic`, `LobbyLogic` and `GameInfoBriefingLogic` all call
`TryGetMessage(briefing)` and use the raw value only when it does not resolve.
The pinned engine resolves a map's references through a bundle built from the
map's own `FluentMessages:` files (MapPreview.cs for the browser, the loaded
map's bundle in game). A probe against the production `FluentBundle`
(`.runtime/.../probe/FluentProbe.csproj`, engine DLLs of the pinned build)
confirmed Linguini 0.8.1's block semantics: one indented line resolves to one
line, a blank line to a paragraph break, no parse errors on Cyrillic.

So the converter now writes each mission's briefing as a generated
`maps/<folder>/map.ftl` and points map.yaml at it (`FluentMessages: map.ftl`,
`Briefing: pw-campaign-briefing`; stock OpenRA campaign maps use the same
`map.ftl` pattern). The map's catalog is edition-derived: a Russian install
converts to Russian briefing lines with the source's own labels, an English
install to English ones. No shared catalog is touched: `mods/pw/fluent/*/ui.ftl`
and `mods/pw/mod.locale.yaml` are untouched, and the committed files carry no
original text — the names only exist in converted output and synthetic test
fixtures.

## The mission browser group

`MissionBrowserLogic` shows the group header as the raw key of the missions
manifest node — no Fluent, no engine hook a mod can reach. Two mechanisms
were considered:

1. *Locale-driven*: `pw-ui|missions/pw.yaml` under the existing
   `pw|fluent/{en,ru}` mounts. Rejected: it duplicates the 12-folder list in
   two committed files and can pair a Russian group header with English
   mission names (or the reverse), since the names themselves follow the
   converted edition.
2. *Edition-driven* (delivered): the campaign stage writes
   `missions/pw.yaml` into the converted content — the manifest already
   reaches converted content this way (`content|sounds`, `content|music`,
   `~content|maps`). The group key is the race's name in the source edition's
   own words: "Primitive Campaign" for an English conversion, «Кампания
   Первобытных» for a Russian one (the race name from the Russian headings;
   "Кампания" is this project's translation of the mod's own group label —
   the 2001 release materials carry no campaign wording, its CHM content is
   LZX-compressed and its ReadMe has no «кампания»). This needs one shared
   wiring line, applied and flagged for review:
   `mods/pw/mod.content.yaml` `Missions: pw|missions/pw.yaml` →
   `content|missions/pw.yaml`, and the now-unused
   `mods/pw/missions/pw.yaml` is deleted. The pw mod only starts after a
   completed conversion (RequiredContentFiles gates it on
   `content|install-manifest.txt`), so the file always exists when the
   browser can be opened; partial `--only` dev conversions that skip the
   campaign stage would need a re-run.

Map titles keep the existing construction, now with the Russian race name:
«Первобытные 1: Битва в Сельбаросе» (P01). The alternative — the source's own
heading «Первобытные Этап 1: …» — was not taken, to keep the two editions'
lists structurally identical ("Primitive 1: …" / «Первобытные 1: …»); both are
recorded here for the coordinator.

## Surfaces covered by the named checks

- Mission browser list: `MapPreview.Title` from map.yaml.
- In-game info (objectives) window header: `GameInfoLogic` prints
  `Categories.FirstOrDefault() + ": " + world.Map.Title`; the harness
  replicates that expression.
- Briefing: the resolved message's lines are exactly what
  `WidgetUtils.WrapText` splits on '\n' and renders — the harness asserts the
  resolved briefing line by line, with no literal `\n` in it.
- Objectives panel text: `mission.lua`'s `Mission.Objective` now carries the
  Russian objective (the pytest asserts it); the objectives list itself is
  unchanged Lua plumbing.

## Checks

- Focused pytest (synthetic RU and EN sources through the built utility and
  the production-path harness): `tools/test_campaign_text.py`, 12 passed.
- Real-source cross-check, both read-only editions:
  `tools/check_campaign_locale.py` re-derives every title, objective and
  briefing line from each edition's P_SCENA and drives the harness over the
  fresh conversions: `OPW13_RU_MISSION_NAMES PASS` and `OPW14_RU_BRIEFING
  PASS` for the Russian and the English edition (receipt:
  `.runtime/opw13-14-campaign-locale-763/check-final/receipt.json`).
- English control against the authenticated tick759 conversion of this same
  base commit: all 60 `mission.lua`/`intro.mp3`/`outro.mp3`/`map.bin`/
  `terrain.bin` files byte-identical, all 12 map.yaml `Title:` lines
  identical. The only English map.yaml change is the deliberate OPW-14 one:
  `Briefing:` is now the catalog reference instead of raw text with literal
  `\n` (plus the `FluentMessages:` line and the new `map.ftl`).
- The engine loads converted campaign maps as `Folder` packages through the
  same classes at startup; the harness exercises that path offline.

## Pin conflicts and residuals (for the coordinator)

- OPW-6b's "unchanged EN campaign output" pin no longer holds byte-for-byte:
  the EN briefing format changes on purpose (OPW-14 requires the EN control
  to render clean line breaks too, which the old raw MiniYaml value never
  could). Everything else in the EN campaign output is byte-identical
  (see above). Reporting, not patching, per the working principles.
- `make.cmd check`'s `-warnaserror` Debug build fails at the base commit
  already in four untouched files (`Effects.cs` SA1515, `InstallAssetsCommand.cs`
  SA1513, `InstallContext.cs` SA1515, `PwFileSystemLoader.cs` IDE0005); this
  lane's own code adds no violations. Left as found.
- The in-game info header still prefixes the English category word
  ("Campaign: …") from map.yaml `Categories: Campaign`, and the objectives
  list labels the objective with the engine-default English type "Primary"
  (`AddObjective`'s default; campaign.lua passes no type). Neither string
  is part of OPW-13/14's named surfaces; both would need map or engine-side
  changes and stay open.
- The Russian «Место :» place line has no English counterpart and no place
  in the briefing template; it is recorded here and unused.
- A conversion made before this change lacks `missions/pw.yaml` and the
  per-map `map.ftl`; re-run `--install-assets` (fresh conversions are what
  the checks exercise).
