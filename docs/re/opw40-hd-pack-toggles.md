# OPW-40a startup HD pack controls

Settings → HD Pack controls the current release pack. OpenPW looks for the
published directory layout under `Support/Content/pw-hd` in the active OpenRA
support directory. `OPENPW_HD_PACK` can point at a different root. The root
contains `player-opw24-png-inputs.json` alongside `hd/manifest.json` and the
`hd/` asset tree. Existing `OPENPW_HD_PACK` launches opt in until an explicit
global choice is saved. At the default location, players enable the pack in
settings. The four category choices default to enabled and are retained when
the global choice is off.

The settings window saves choices and uses OpenRA's restart prompt. A loader
captures its selected categories at startup, so sprites already in use keep
their current resolution until restart. Editing the global checkbox also
updates the existing world compositor preference for the next launch. The
compositor applies its existing camera and viewport conditions. The panel
disables controls when the pack is unavailable and disables individual
categories with no installed eligible sheets. The loader checks the release
metadata and checks the standard and replacement digests for each selected
sheet it loads. Missing sheets and digest mismatches fall back to standard
art. The generic `PwPackMount<T>` can select entries from another validated
expansion package by that package's own entry metadata.

The pack stores both units and buildings under `units/`. The apparent folder
category and the original actor type are two possible interpretations. The
shipped sequences retain the original CHR slot in their portrait index, and
the converter treats slots 96 and above as buildings. That evidence separates
44 buildings, including five wild structures, from 75 units. The doodads
control covers the existing `objects/` group, which contains scenery, berry
bushes and item sprites. Effects follow the global switch. The two portrait
assets are uniform sheets used by the selection and production sequences.
They use the same 2× texture sampling and logical size as the world sheet
route, with frame regions taken from the standard PNG's uniform slicing.

| Category | Entries in the release pins | Eligible |
| --- | ---: | ---: |
| Units | 75 | 61 |
| Buildings | 44 | 44 |
| Doodads | 44 | 44 |
| Portraits and production icons | 2 | 2 |
| Effects | 57 | 57 |

Both `chrome/portraits.png` and `chrome/portraits-large.png` are covered by
the authenticated input list and manifest. Their RGBA PNG header dimensions
also agree with the 4× producer scale. The comparison with the shipped actor,
object and portrait sequences found zero missing entries across the four
requested categories. Fourteen entries are present in the pack and exceed
the existing 64 Mi-pixel decode cap. They use standard art.

- `units/demon-devil.png`
- `units/demon-kingdemon.png`
- `units/elf-dragon.png`
- `units/primitive-chief.png`
- `units/primitive-flattop.png`
- `units/tyrano-eggthrower.png`
- `units/tyrano-mutant.png`
- `units/tyrano-tyranos.png`
- `units/wild-brachiosaurus.png`
- `units/wild-ceratosaurus.png`
- `units/wild-picatyrano.png`
- `units/wild-stegosaurus.png`
- `units/wild-triceratops.png`
- `units/wild-tyranosaurus.png`

The metadata digests are the v0.5-RU digests authenticated by the OPW-24
packaging and loader receipts. The focused check builds
`tools/tests/HdPackToggles/HdPackToggles.csproj` against the patched OpenRA
assemblies using the `EngineBin` MSBuild property. Run its DLL with the
checkout root, a fresh lane-local fixture directory, and the root of the
authenticated installed pack. It checks settings persistence, restart-time
routing, absent and partial installations, the digest fallbacks, category
counts and portrait geometry. `OPW40_HD_PACK_TOGGLES_FOCUSED PASS` is the
success marker. The focused pytest checks settings registration and Fluent
catalog coverage. Desktop restart and rendering remain for a game lane.
