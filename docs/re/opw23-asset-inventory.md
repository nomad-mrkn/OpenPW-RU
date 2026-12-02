# OPW-23 Stage 3A converted asset inventory

The shared OpenPW install contains 369 decodable RGBA PNGs, 69 terrain
inputs that need format-aware handling, and 911 files outside the graphics
inventory. All 438 graphics inputs match the fresh Stage 2 conversion by
relative identity and SHA-256. The fresh conversion also includes nine
developer test maps.

## Post-sync conversion baseline

For fresh Stage 3A conversions from `d8735328`, use the per-mode
manifest and inventory digests in the replacement pins. The OPW-24
pipeline takes its PNG inputs from the matching mode's input list,
identified by `modes.<mode>.opw24_png_inputs` in the same file.
Coordinator replay in tick 834 matched both modes, including the
inventory and PNG input-list digests. The inventory and commands
below document the earlier OPW-23 baseline.
[Replacement pins](opw25a-replacement-pins.json)
[Converter provenance](opw25a-converter-repin.md)

## Provenance and assumptions

The shared input was `C:/Users/user/AppData/Roaming/OpenRA/Content/pw`.
Its manifest identifies OpenPW content `v1` from `D:\Primitive Wars`.
The manifest, campaign roster, and three recorded chrome files match the
Stage 2 legacy reconversion receipt from tick 792. The shared audio
validation receipt has a different file hash and names manifest SHA-256
`e6bd823782ce77065e23a89e45a84e60ec241096b782f5dbcbb7bf9b9d8ae5cf`.
That discrepancy leaves the historical invocation that populated the
shared folder unverified.

The archived conversion tree was unavailable, so the public `v0.2-RU`
portable ZIP was downloaded into the lane's ignored runtime directory.
The ZIP matched the Stage 2 receipt SHA-256
`493b011e16d9905021bdda668288b9f2fb9d7072b9ed8890c1e27d203309d9ae`.
Its packaged `OpenRA.Utility.exe` converted the same source with `--out`
set to a fresh lane-local directory. The resulting manifest and audio
receipt both matched tick 789's clean RU conversion. The archive is pinned
to fork `4a8b183a553c0cd9ee916ad87c2323a88d6832c1` and engine
`a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.
[Stage 2 portable release](https://github.com/nomad-mrkn/OpenPW-RU/releases/tag/v0.2-RU)

The shared manifest lists a subset of the clean CLI conversion. The
converter defaults to generating developer maps, and the player installer
sets `testMaps: false`. That explains the 54 CLI-only paths. All 1,348
common content records apart from the audio receipt matched by SHA-256.
The two receipts list identical results for 680 audio assets. The
comparison establishes graphics byte equivalence and supports the
player-install explanation for the path difference. [Converter defaults](../../OpenRA.Mods.Pw/AssetInstaller/PwContent.cs) · [Player installer](../../OpenRA.Mods.Pw/Widgets/Logic/PwContentLogic.cs) · [Test maps](../../OpenRA.Mods.Pw/AssetInstaller/TestMaps.cs)

The manifest defines the intended file set. It lists paths and does not
include file hashes, so the inventory pins the raw manifest separately and
hashes each listed file. Relative paths preserve case and map directory
identity, including repeated filenames such as `map.png`. A path/file
mismatch, duplicate identity, unknown format/category combination, or
failed image decode prevents the PASS marker. The reported dimensions are
encoded sheet dimensions. Indexed and uniform frame metadata distinguish
sprite sheet layouts, with UI region and hotspot data supplied separately.

## Coverage and uses

| Category or use | Shared files | Verified Stage 2 CLI files | Stage 3A boundary |
|---|---:|---:|---|
| Unit and building sheets | 119 | 119 | Indexed-frame PNGs, all 2,048 px wide and 32–17,473 px tall. The tallest has 480 indexed frames. |
| Object sheets | 44 | 44 | Doodad, bush, and ground-item PNGs with indexed frames. All are 2,048 px wide and 34–236 px tall. |
| Effect sheets | 57 | 57 | Projectile, impact, and spell PNGs with indexed frames. All are 2,048 px wide and 15–948 px tall. |
| Chrome art | 34 | 34 | 18 uniform-frame sheets, four indexed button sheets, and 12 other UI images. Examples include a 64 × 16 resource strip, a 2,048 × 2,048 campaign selector, and an 8,500 × 50 portrait strip. |
| Cursor art | 1 | 1 | One 3,200 × 32 uniform-frame PNG with 100 frames of 32 × 32 px. Cursor YAML supplies hotspot offsets. |
| Map previews | 66 | 75 | Loose map-package `map.png` files, one pixel per terrain cell, consumed in lobby, map chooser, and mission browser. They range from 64 × 64 to 256 × 256 px and match the corresponding PWT1 grid dimensions in all maps. The nine developer previews carry the `test_map` flag. |
| Campaign illustrations | 48 | 48 | Map-local `briefing-0.png` sheets, all 1,024 × 1,024 px. The briefing trait and widget resolve them through the map package. |
| Terrain tilesets | 3 | 3 | Headerless TRT RGB565 files. Each is 7,372,800 bytes and stores 3,600 consecutive 32 × 32 tiles. |
| Terrain composition cells | 66 | 75 | PWT1 `terrain.bin` grids. These provide material and overlay inputs to the terrain renderer. |
| Outside graphics | 911 | 947 | OpenRA movement/template grids, metadata, scripts, audio, and the audio validation receipt. |
| **Total manifest records** | **1,349** | **1,403** | `install-manifest.txt` is the index for these records. |

The PNGs are renderable image inputs. Consumer context determines what
needs to travel with them. OpenRA mounts converted content and selects
`PngSheet`. Unit, object and effect sequence definitions refer to the
converted filenames, with packed frame bounds and offsets in PNG text
chunks. Chrome region definitions and cursor YAML specify additional
layout separately. The briefing widget opens and crops its map-local
illustration. [Mod manifest](../../mods/pw/mod.yaml) · [Unit sheets](../../OpenRA.Mods.Pw/AssetInstaller/Units.cs) · [Object sheets](../../OpenRA.Mods.Pw/AssetInstaller/Objects.cs) · [Effects](../../OpenRA.Mods.Pw/AssetInstaller/Effects.cs) · [Chrome and cursor export](../../OpenRA.Mods.Pw/AssetInstaller/Chrome.cs) · [Chrome definitions](../../mods/pw/mod.chrome.yaml) · [Briefing widget](../../OpenRA.Mods.Pw/Widgets/PwBriefingWidget.cs)

Each map is an OpenRA package backed by a directory in these installs.
There are no packed `.oramap` files. `Terrain.ExportTilesets` copies the
TRT payloads from `Jw2_03.trc` as-is. The renderer composes those tiles
using PWT1 cell words. Materials, animation frames, overlay pieces,
blend masks, and alpha tiles share the TRT layout, so a terrain conversion
must preserve their distinct roles. For example, `2-one-vs-one` has a
64 × 64 preview and PWT1 grid, while OpenRA's movement/template grid
includes a one-cell border and is 66 × 66 cells. That grid carries
template indices, including for fallback rendering. It is inventoried
outside graphics along with YAML map definitions and campaign roster,
Fluent text, Lua scripts, 115 MP3s (96 narrations and 19 music tracks),
565 WAVs (effects and voices), and the audio validation JSON. The shared
install has 68 YAML and 48 Lua files. The CLI conversion has 77 YAML
and 66 Lua files because of the test maps. [Map export](../../OpenRA.Mods.Pw/AssetInstaller/Maps.cs) · [Campaign export](../../OpenRA.Mods.Pw/AssetInstaller/Campaign.cs) · [TRT export](../../OpenRA.Mods.Pw/AssetInstaller/Terrain.cs) · [TRT layout](../formats/trt.md) · [Terrain renderer](../../OpenRA.Mods.Pw/Traits/World/PwTerrainRenderer.cs)

## Reproduce the inventory

Run from the fork worktree with the shared Python environment and Pillow.
Use the full manifest hash from an authenticated receipt when inventorying
a different conversion.

```bash
python=/d/PW/primitive-wars-goal/.venv/Scripts/python.exe
lane=.runtime/opw23-asset-inventory-812
"$python" -B tools/stage3a_asset_inventory.py \
  --content 'C:/Users/user/AppData/Roaming/OpenRA/Content/pw' \
  --expect-manifest-sha256 c3c25fd56d6fafda8c7f8dce59d5119db738c88402e3bf7fe2863d3fa43c84b4 \
  --output "$lane/shared-inventory.json"
"$python" -B tools/stage3a_asset_inventory.py \
  --content "$lane/stage2-content" \
  --expect-manifest-sha256 07212f87c5231223451128eae227d26f3e798ffeb5a07ec203d0d96a59ab3d63 \
  --output "$lane/inventory.json"
"$python" -B -m pytest -q -p no:cacheprovider --basetemp "$lane/pytest" tools/test_stage3a_asset_inventory.py
"$python" -B -m ruff check --no-cache tools/stage3a_asset_inventory.py tools/test_stage3a_asset_inventory.py
```

Each inventory was generated twice and compared byte for byte. Expected
marker `OPW23_STAGE3A_ASSET_INVENTORY PASS`. The two inventories and
`delivery.json` are under the ignored lane directory. Inventory and
provenance checks ran offline. OPW-21 world-sprite and OPW-22 comparison
results are carried forward from coordinator replays in ticks 806 and 810.
The tick 812 owner decision guides the separate upscale lane.
