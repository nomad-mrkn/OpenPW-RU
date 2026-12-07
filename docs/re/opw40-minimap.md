# OPW-40h minimap colors and orders

The palette receipt `tick1367-20261206/minimap-authentication.json` authenticates the Primitive Man Stage I frames, renderer analysis and OPW-30 damage marker reference. The order receipt `tick1377-20261206/minimap-orders-replay.json` records four click outcomes for a single unit and a squad. The paired desktop review is reserved for the combined candidate.

## Palette and visibility

The stock terrain pass composites ground, overlays, water and ordinary doodads. OpenPW's converter produces a one-pixel-per-cell preview of that composition. The minimap reads it when its dimensions match the playable bounds and the map has no live radar terrain layer. Other maps use the engine's remembered terrain. The previous converter approximated the stock composition and produced the P01 color differences below.

| P01 cell | Pre-repair preview RGB | Stock RGB |
| --- | --- | --- |
| Plain ground `(12,20)` | `57,60,8` | `74,81,16` |
| Upland `(66,70)` | `82,89,16` | `49,52,8` |
| Shore water `(86,56)` | `49,56,49` | `66,85,66` |

The runtime palette has separate viewer and owner entries, and each has separate mobile and building colors. The implementation treats converted campaign player colors as slot identifiers. The P01 frames confirm RGB565 `07c2` for local mobiles, `05e2` for local buildings, `ea85` and `e9c4` for the slot 2 hostiles, `8430` for neutral wildlife and `149f` for the visible berry bush. The remaining campaign slot entries come from the retained runtime table. Owners without a recognized campaign slot keep their engine signature color. Cross-mission palette changes and multiplayer ownership combinations were outside the observations.

The engine's shroud determines visibility. Unexplored terrain is black. Fogged terrain and last-seen buildings use `(rgb565 & 0xf7de) >> 1`. Visible mobiles use a 2×2 mark clipped to explored cells. The retained frames did not measure the live berry mark after sight loss, so it follows the engine's actor visibility rule. The stock observations cover one tileset and reference scale with fog enabled.

The existing OPW-30 damage producer and HUD overlay supply the attack marker position and presentation. The 118 × 127 radar aperture, HUD artwork, radar pings and notice producers retain their existing bindings.

## Input and focused check

In the default mouse style, the minimap's left click centers the viewport. Right click queues a cell-targeted Move through the existing unit order targeter. In Attack mode, left click queues a grouped AttackMove and right click invokes the Attack generator's cancel path. Targeting acts on button release. Other mouse styles in the default order mode, other command modes and world input keep the existing engine routing. The stock order receipt covers unmodified clicks and leaves modifiers, alternate mouse settings, fogged or blocked destinations, larger formations, pathing and arrival unmeasured.

Run `tools/tests/Opw40Minimap/run_focused.py` with `--engine` pointing to the Wave 1-compatible engine from the tick 1378 HD replay, `--fixtures` pointing to the tick 907 HUD replay's `engine` directory, and `--dotnet` and `--compile-recipe` pointing to the dispatch's SDK executable and recipe. Both engine builds have the same effective version string. The older HUD replay binaries produce four `CS1061` errors on the integrated HD controls because they lack `GraphicSettings.HighResolutionWorldRendering`. The runner verifies the newer Game and Common hashes from the HD replay, pins the sibling Null platform hash, and builds the full mod using the supplied recipe.

The Null probe loads the production radar and exposure bindings in a synthetic 64 × 64 playable map at a fixed aperture. It checks terrain, ordinary doodad and berry RGB, shroud and fog, local and hostile footprints, mobile and wildlife marks, and building destruction across sight loss and return. It inspects damage-triggered ring vertices at ages `0, 1, 2, 4, 6, 8, 10, 12, 14, 16, 160, 161`. It also clicks a clear interior target with one selected unit and with two selected units, then checks the viewport, targeting mode and real queued orders. Terrain swatches use the observed RGB values as inputs to the channel and composition checks. GPU output, the converter's RGB mismatch, other scales, audio playback and simulation after the orders are queued are outside the focused check.

## P01 terrain color repair

Tick 1500 reproduced the pre-repair values above in both the installed preview
and visible radar. Tick 1440 traces the three stock pixels to RGB565 words
0x4a82, 0x31a1 and 0x42a8. The converter now follows the tile summary at
Pw.exe 0x40b3b0 and the layer-zero overlay lookup at 0x4099a0. The summary
averages every sixteenth texel in RGB565 channels after excluding green and
magenta keys. Large-ramp piece 63 uses the minimap lookup's tiles 2443 through
2446. The previous hilltop fallback remains for unknown custom-map pieces.

The grain writer at 0x407c39 calls the CRT generator at 0x4a14c0 across
256 cells per row. Starting its recurrence at the default state of 1 and
using liquid phase 0 reproduces all 9,216 playable bitmap words in the
retained P01 capture. The other five tested phases reproduce 8,903 to 8,963.
The three sampled colors alone constrain the grain to 8, 6 and 7 eighths
and leave the water phase ambiguous. The seed and phase describe the
matching model for this capture. Their runtime values were inferred from
the bitmap. The static preview uses this deterministic startup model.

The optional fourth argument to the Opw40Minimap probe is the local source
game directory. It runs P01 through Maps.Read and Maps.WriteTerrain and
checks the generated PNG and the fully visible radar raster against Ground
(74, 81, 16), Upland (49, 52, 8) and Water (66, 85, 66). The three-argument
invocation runs the synthetic minimap, fog, attack blink and order checks.

```bash
dotnet exec --additional-deps "$bin/OpenRA.Game.deps.json" \
  --additional-deps "$bin/OpenRA.Mods.Pw.deps.json" \
  "$bin/Opw40Minimap.dll" "$engine" "$mods" "$support" "$GAME_SRC_DIR"
```

A successful P01 run prints `OPW40_P01_TERRAIN_COLOR_REPAIR_FOCUSED PASS`.
Tick 1501's worker receipt records the pinned inputs, build, and fixture
paths used for the baseline and repaired runs.
