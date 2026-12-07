# OPW-40b/c desktop placement (Tick 1423)

The authenticated Tick 1422 pairs show a stock radar between the portrait and
commands, whereas OpenPW puts it to their right. Both action notices appear
above the stock HUD near play, but in the lower-left message area in the
candidate. The frames differ in scale and capture phase. They establish the
need for distinct, readable controls and an action-notice location separate
from messages, not a prescribed control order, exact coordinates, or new timing.

One interpretation would reproduce the stock control order. Instead, the
OpenPW dock keeps its tested selection ? orders ? radar order, slate and teal
wells, and existing button art. It centers the cluster at the bottom, capped
at 800 of OpenPW's existing layout units. Its side margins remain available
to the playfield. Nothing from the stock frames is used as shipped art or copy.

The existing transient panel starts at the right edge of the selection well
(clamped to fit the viewport). Its bottom sits 214 UI pixels above the dock:
194 for the chat panel's height, 4 for its existing gap, and 16 for clear space.
Chat stays on its own anchor. Attack and training still use the same publisher,
audio, filtering, localization, four-second display duration and five-line stack.

At unit engine UI scale, these are the viewport-relative bounds `(x, y, w, h)`:

| Viewport | HUD dock | Action notices | Chat panel |
| --- | --- | --- | --- |
| 1920 ? 1080 | `(392, 870, 1136, 210)` | `(839, 576, 550, 80)` | `(685, 672, 550, 194)` |
| 1280 ? 720 | `(240, 572, 800, 148)` | `(554, 278, 550, 80)` | `(365, 374, 550, 194)` |

## Focused check

Run `tools/tests/Opw40Hud/run_focused.py` with `--placement-engine` pointing to
the staged Tick 1422 archive's `OpenPW/game` files (`mods`, `glsl` and `VERSION`
at the engine root and managed binaries/manifests under `bin`). The lane receipt
records the exact command, other fixture paths and hashes. The candidate and
legacy fixtures report the same version string but have different binary hashes.
The legacy replay's pinned engine lacks `HighResolutionWorldRendering` used by
the integrated base. The new mode verifies separate candidate hashes without
changing the historical pins and adapts copies of the candidate dependency
manifests for the SDK-hosted Null probe.

The probe loads P01 through the real UI at both sizes. It checks the existing
selection and command assertions, live left-click camera centering and right-click
order routing through the minimap, and localized notices triggered by enemy damage
and successful queued production. Both notices must use the playfield anchor and
stay out of chat; a real chat line must stay in chat. The receipt does not assert
drawn-pixel readability or desktop behavior. Paired desktop acceptance remains a
coordinator check.
