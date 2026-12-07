# OPW-40i bottom panel placement

The retained P01 stock frame is 800 × 600. The lower shelf runs from x=0
through x=799. Its side trim starts around y=497, giving a height of about
103 px (17.2%). The center rises to about y=450, giving a height of about
150 px (25%). The selected unit portrait sits at the left, the minimap
occupies the raised center, and command icons sit at the right.

Commit `642fccb7` capped the shell to 800 scaled layout units. The tick
1450 repair regained full width but kept the 1,136 px compact dock and a
flat 210 px shell at 1920 × 1080. The tick 1451 review rejected that
placement. Item 27 could be read as restoring only edge-to-edge coverage
or as restoring the stock panel zones as well. The owner decision at
tick 1452 calls for both, with the existing OpenPW presentation and input.

The shelf and raised section use 17% and 25% of viewport height rounded
to whole pixels. The tolerance for each section is two percentage points.
The paired captures establish vertical proportions and zone order. Control
sizes follow OpenPW's scaled layout. The portrait well starts near the
left edge and ends at one third of the screen, keeping the existing notice
logic within its tested horizontal range. The commands and utility buttons
share a right-aligned column. The raised area centers the minimap and
consumes input across the area it paints. The HUD reports the raised top
as its outer edge so the existing chat and notice anchors clear it.

| Viewport | Shelf (x, y, width, height) | Raised center | Minimap aperture |
| --- | --- | --- | --- |
| 1920 × 1080 | `(0, 896, 1920, 184)` | `(847, 810, 226, 270)` | `(859, 822, 202, 246)` |
| 1280 × 720 | `(0, 598, 1280, 122)` | `(565, 540, 150, 180)` | `(573, 548, 134, 164)` |

`tools/tests/Opw40Hud/run_focused.py` in placement mode exercises both
resolutions and prints `OPW40_FULL_WIDTH_PANEL_FOCUSED PASS`. The probe
checks the shelf and raised geometry, the live portrait and command
bounds, and both shell edges through UI input. It also exercises portrait
HP and mana, command and training controls, both minimap buttons, and
localized attack and training notices alongside independent chat.

The lane receipt records the paired native captures, paint measurements,
source and binary pins, and the Windows run results.
