# OPW-46a HUD measurements

On 2026-12-30 we compared the original Primitive 1 mission with v0.7.4-RU
(`fca4cdb`) and the mod rebuilt with `4601de2` and `dcf5a94`. We measured
both locales at 800×600, UI scale 1. We used isolated copies of the owner's
EN and RU games with the windowed DirectDraw wrapper. We kept the original
executables unchanged. The measurements cover all 16 private speeds in EN.
“Rebuilt” in both tables refers to the code at `22d00b5`, before review.
We tested the revised scheduling in `a47a4f4` headlessly. We have no new live timing
measurements for that revision.

## Minimap placement

Run `Opw40Hud` with its four paths (engine, mod search paths, support, output)
and then append `800,600` as a fifth argument. Repeat with
`OPENPW_UI_LOCALE=en` and `ru`. In a local copy of the v0.7.4 test we logged
the following rectangles just before the conditional call to `CheckPlacement`.
All four runs gave the same values in client pixels.

| Region | X | Y | Width | Height |
|---|---:|---:|---:|---:|
| Viewport | 0 | 0 | 800 | 600 |
| Side shelf | 0 | 495 | 800 | 105 |
| Raised section | 213 | 439 | 352 | 161 |
| Radar area and minimap event bounds | 331 | 477 | 112 | 112 |
| Minimap widget render bounds | 331 | 477 | 0 | 0 |
| Selection | 16 | 509 | 294 | 80 |
| Commands | 462 | 509 | 322 | 80 |
| Controls | 230 | 464 | 312 | 32 |

Both four-argument runs passed because they skip the optional check.
Both five-argument runs failed at “The raised minimap is centered and extends
above the side shelf”. The raised section and radar centers lie at X=389
and X=387. The test requires both within one pixel of X=400. The radar
starts 18 px above the shelf. The same test outcomes persisted after both
timing fixes. Later placement assertions remain untested in those runs.

We aligned the converted Primitive HUD art to all six live screenshots.
We searched ±16 px around (0,439), counting opaque pixels with differences
of at most 8 per RGB channel. For each screenshot the trim around the radar,
the raised section and the side shelf matched best at (0,439). Of 5,372 trim
pixels, 5,348 matched in EN stock, 5,339 in RU stock and 5,359 in each mod
capture. This locates the visible art. We did not observe the original game's
internal event rectangles. We kept [the native layout](opw43-hud-geometry-1710.md)
and the test unchanged for placement.

## Cursor frames

At client position (325,259) we captured a 40×40 square for 2.5 seconds
idle, then 10 seconds each after selecting a unit and after pressing A.
We classified samples by mean RGB error on the opaque pixels of all 16
candidate frames. The runner-up exceeded the best error by over 20 on a
0–255 scale. We used the midpoint between samples at each transition and
excluded incomplete holds at the ends. Display refresh and capture latency
limit precision. Each idle series showed only frame 64. Move cycled through
64–71 and attack through 40–47 in order, with no skipped frames observed.

Mean duration in ms for each frame at normal speed, in ascending frame ID.
Column 0 denotes move frame 64 or attack frame 40.

| Locale | Build | Mode | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| EN | Stock | move | 143.6 | 143.7 | 140.4 | 138.5 | 145.1 | 145.6 | 138.4 | 140.3 |
| EN | Stock | attack | 143.3 | 135.6 | 151.4 | 136.0 | 144.9 | 137.6 | 142.9 | 142.5 |
| EN | v0.7.4 | move | 140.5 | 144.3 | 146.6 | 137.6 | 142.1 | 143.2 | 145.9 | 140.2 |
| EN | v0.7.4 | attack | 141.1 | 143.4 | 140.4 | 144.0 | 143.2 | 142.9 | 137.7 | 147.4 |
| EN | Rebuilt | move | 147.2 | 140.6 | 147.1 | 143.8 | 141.0 | 146.3 | 144.9 | 142.2 |
| EN | Rebuilt | attack | 144.3 | 143.2 | 146.5 | 143.2 | 144.8 | 143.0 | 141.8 | 145.5 |
| RU | Stock | move | 141.1 | 145.9 | 137.7 | 141.4 | 143.6 | 144.2 | 143.6 | 138.1 |
| RU | Stock | attack | 143.0 | 136.8 | 140.3 | 146.7 | 138.6 | 145.4 | 141.0 | 143.8 |
| RU | v0.7.4 | move | 143.5 | 140.5 | 144.7 | 142.9 | 143.9 | 141.7 | 143.4 | 141.2 |
| RU | v0.7.4 | attack | 140.7 | 141.6 | 146.4 | 138.8 | 144.6 | 140.3 | 141.4 | 146.9 |
| RU | Rebuilt | move | 147.2 | 145.2 | 139.6 | 147.1 | 143.7 | 142.7 | 140.6 | 144.6 |
| RU | Rebuilt | attack | 143.1 | 145.4 | 141.8 | 144.7 | 144.6 | 138.4 | 147.4 | 146.4 |

We averaged the time between transitions eight frames apart. The EN
move/attack periods in ms were 1136.2/1135.4 for stock, 1139.8/1139.9 for
v0.7.4 and 1152.2/1152.0 after rebuilding. RU gave 1136.0/1135.8,
1140.1/1139.5 and 1152.6/1151.7. At normal speed the old timer was closer.

A separate attack sweep showed one original tick per highlight at 125 ms,
two at 71 ms and usually three at 45 ms. At 100 and 50 ms we saw mixed
counts. We inferred a 100 ms threshold. At `22d00b5` we sampled elapsed
wall time once per observed original tick. Across the 16 rows
below the mean absolute difference from the stock fitted period was 30.0 ms
for the rebuilt mod versus 135.7 ms for the former fixed 1140 ms setting.
We measured the release at normal and fastest speed, and used its nominal
constant for this aggregate. The rebuilt cursor holds when ticks stop.
We have no paired pause or low frame rate measurement.

## Private speed steps

We used EN Primitive 1 with stock seed 283435492 at tick 0 after 560 RNG
calls. We selected speeds with keypad minus and plus in stock and invoked
`PwLocalSpeedLogic.Select` in a private client running the normal game loop.
We read the stock tick and speed without writing to the process. For the
client we logged the high-resolution counter after each world tick.
We matched the 48 stock intervals in each row to the corresponding 96 world
intervals, starting at twice the first stock tick. We checked the selected
step throughout each window. These are single runs aligned by simulation
time. We did not establish equal RNG progression or gameplay state.

The first three time columns give elapsed ms per original tick. Delta is
rebuilt minus stock. The last two columns give the fitted attack cycle in
ms from the separate speed sweep, eight times the slope of transition time
against frame number. We matched those captures by speed only.

| Step | Stock ticks | Stock | v0.7.4 | Rebuilt | Delta | Stock cycle | Rebuilt cycle |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 464–512 | 142.06 | 142.02 | 142.00 | -0.06 | 1134.7 | 1135.4 |
| 2 | 523–571 | 125.00 | 125.87 | 126.03 | +1.03 | 999.2 | 1009.3 |
| 3 | 583–631 | 111.00 | 112.31 | 111.98 | +0.98 | 888.3 | 910.6 |
| 4 | 643–691 | 99.99 | 99.66 | 99.99 | +0.01 | 1177.0 | 1254.0 |
| 5 | 703–751 | 90.00 | 89.23 | 89.94 | -0.06 | 1431.1 | 1341.0 |
| 6 | 763–811 | 83.00 | 84.37 | 84.03 | +1.03 | 1294.9 | 1320.1 |
| 7 | 823–871 | 76.00 | 75.87 | 75.87 | -0.13 | 1215.5 | 1217.1 |
| 8 | 884–932 | 70.97 | 72.06 | 72.05 | +1.08 | 1135.6 | 1152.4 |
| 9 | 944–992 | 66.01 | 66.32 | 65.97 | -0.04 | 1054.4 | 1056.5 |
| 10 | 1004–1052 | 62.00 | 62.50 | 62.14 | +0.14 | 992.0 | 992.3 |
| 11 | 1065–1113 | 58.02 | 58.69 | 57.99 | -0.03 | 928.8 | 938.8 |
| 12 | 1126–1174 | 54.96 | 56.41 | 55.90 | +0.95 | 880.8 | 914.6 |
| 13 | 1187–1235 | 51.98 | 52.77 | 52.07 | +0.09 | 879.7 | 933.2 |
| 14 | 1249–1297 | 50.01 | 50.69 | 49.99 | -0.02 | 984.8 | 966.4 |
| 15 | 1310–1358 | 47.04 | 48.96 | 48.08 | +1.04 | 1122.1 | 1025.2 |
| 16 | 1371–1419 | 45.03 | 46.88 | 46.01 | +0.98 | 1067.7 | 1046.5 |

In v0.7.4 we saw 62 returns to the default 36 ms world interval while a
different step remained selected. The engine processes server corrections
after the UI tick. At `22d00b5` the player HUD checked the private interval
again before rendering. We saw zero unexpected returns in that run.
We kept the existing private-session guard. `SpeedNetworkIsolation` checks
a late correction, a second human, replay, multiplayer and dedicated
sessions without opening a live multiplayer match. We did not measure a
hidden HUD or a client skipping renders.

[The two-tick design](../history/tickrate-plan.md) rounds half of each
odd stock interval up to a whole millisecond. This adds 1 ms per original
tick at steps 2, 3, 6, 8, 12, 15 and 16. We preserved that contract.
The other nine measured mean differences stayed within 0.145 ms.

## Review follow-up

In the headless P01 test at `22d00b5`, we advanced three original ticks
at 125 ms without reading the cursor. We then read `pw-move-4` where we
expected `pw-move-7`. In the private speed test we delivered a timing
correction and advanced logic without rendering. The clock reverted to
the server interval while the fast step remained selected.

We now count complete pairs of world ticks from the world tick of the
cursor change. An odd starting tick gets the same full first hold as an
even starting tick. For each elapsed pair we add the current original
interval, advance one highlight at 100 ms or more, and reset the counter.
On speed changes we process completed pairs at the old speed first. The
next pair to complete uses the new speed. A pause adds no world ticks.

For a selected private speed we check the interval at the end of
`World.Tick`, after `TickImmediate`. We rearm the check on the next
logic tick because the world drains its entire frame-end queue. We check
session eligibility again before applying a correction and stop on HUD
disposal. We removed the player widget's render callback and its cached
logic lookup. If orders stall and `TryTick` returns false, the engine
skips `World.Tick`. We did not measure scheduling during a network stall.

With the revised code we ran `Opw40Hud` in EN and RU using the P01
player widget. We checked one, two and three original ticks per highlight
at 125, 71 and 45 ms, respectively. We also checked an odd-tick switch,
all eight attack highlights, repeated reads, skipped observations,
pause/resume and speed changes within a hold. We injected a late 36 ms
correction and checked that logic restored 63 ms without a render.
Both default-size runs passed. Both explicit-size runs passed these checks
and then failed at the same minimap assertion.

`SpeedNetworkIsolation` exercises three consecutive corrections without
UI ticks or renders, an uninitialized player widget, HUD disposal and
replacement, and loss of private-session eligibility. We ran these checks
offline. We have no live capture of a suspended window or a paired stock
pause, and the mixed holds at 100 and 50 ms remain unexplained.

## Local evidence

The lane receipt at `.runtime/OPW-46a/receipt.json` identifies the builds,
commands, capture directories and hashes. Use `speed.csv` for paired means,
`attack.csv` for the separate sweep, `cursors.csv` for periods and
`frames.csv` for counts and hold distributions. Each capture directory
contains timestamped samples. See `review-red2` and `review-green3` for
the same focused tests against the reviewed and revised builds. We kept
the original receipt and manifest under `rework/`. All images and
converted art stay local.
