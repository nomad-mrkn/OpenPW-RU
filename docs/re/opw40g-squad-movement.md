# OPW-40g P01 squad movement comparison

Item 23 asks whether the same squad stays together during an ordinary move. This paired capture uses the three starting BuildMen in P01 and one right-click per game. The focused check requires the same stock source map, exact selection, accepted move, contiguous position samples and a stationary tail for every worker. The check prints `OPW40_SQUAD_MOVEMENT_COMPARISON_FOCUSED PASS` when it writes the measurement receipt. The release source, tree and effective OpenRA version match the tick 1374 dispatch pins.

## Pairing and measurement

Stock object offsets `16240`, `17632` and `25520` are `Unit35`, `Unit38` and `Unit55` in the converted map. `Jw2_06.trc` identifies P01 through `P01_S.MP3`. Its OBC entries supply the type, owner and opening coordinates. Both converted terrain layers match the source 96 × 96 region byte for byte. The converted movement terrain is also pinned by hash. OpenPW adds a one-cell border and places actors at cell centers, which accounts for the small opening spacing difference. Stock pixels are divided by 32 and shifted by one cell on both axes. OpenPW world positions are divided by 1024.

The stock click at client `(480,405)` maps to world pixel `(2419,2624)` with the captured camera. That point belongs to the stock cell equivalent of OpenPW `(76,83)`. Both runs used window messages directed to the lane's owned HWND. The stock tick probe observed all three actors entering dispatch 21. The OpenPW startup hook opened P01 and set the initial camera, then sampled the world and selection. The OpenPW replay carries one `Move` per worker for the same cell in client 0's frame 21. Three distinct stock route targets support formation assignment at order time. Identical OpenPW command targets support a shared destination cell with individual final offsets. Arrival timing is measured from positions because a stock worker can move again during separation after leaving dispatch 21.

Spacing is the Euclidean distance between actor centers. The midpoint is halfway by elapsed simulation time between the pre-move tick and the last squad displacement in each run. Travel speed is total per-tick path length divided by elapsed time from the first through the last displacement, including intervening stationary ticks. The receipt also gives speed over displacement ticks alone. Arrival is the last displacement before at least 30 stationary ticks. Stock uses the documented 71 ms scale and the fresh trace median is 71.08 ms. OpenPW reports a 36 ms timestep.

## Results

| Measure | Stock | OpenPW v0.5-RU |
| --- | ---: | ---: |
| Starting mean pair spacing | 3.589 cells | 3.721 cells |
| Midpoint mean pair spacing | 4.056 cells | 4.289 cells |
| Peak pair separation | 7.219 cells | 5.968 cells |
| Settled mean pair spacing | 0.778 cells | 0.427 cells |
| Per-worker travel speed, min–max | 1.482–1.913 cells/s | 2.163–2.170 cells/s |
| Per-worker moving-tick speed, min–max | 1.908–2.063 cells/s | 2.163–2.170 cells/s |
| Time to last arrival | 7.952 s | 5.868 s |
| Spread between order completion ticks | 1.633 s | 1.332 s |
| Spread between last displacements | 0.213 s | 1.332 s |

Stock assigned `(2402,2625)`, `(2424,2607)` and `(2402,2607)` in slot order. OpenPW finished all three workers in `(76,83)`. OpenPW's trajectory was more compact at peak separation and at rest, and its three workers sustained nearly equal travel speeds. `Unit55` nevertheless arrived 1.332 s before `Unit35` after covering 9.657 cells versus 12.700 cells. On this route the largest loss of cohesion was in arrival timing. The squad contains a single unit type, so the speed figures characterize same-type behavior.

The fresh stock capture is `stock-5`. Its first 102 post-order position samples match the retained `run41a_retry` after aligning dispatch ticks. Late movement diverges during the settling phase, so the measurements use the fresh run through its stationary tail. `stock-4` accepted the same move and matched the first 44 retained position samples. Its earlier driver stopped at a timeout while waiting on the wrong actor field. Stock attempts 1–3 and OpenPW attempts 1–2 supply no movement comparison. The stock source inventory verified unchanged after capture. Both comparison processes exited.

## Recompute from retained captures

Run from the worker checkout in PowerShell. The command reads the stock source and the private portable extraction and writes results inside the lane. The capture drivers, raw samples and cleanup logs are retained under the lane directory. The stock fixture and historical capture method are described under Run 41 in the coordinator's `docs/re/movement.md`.

```powershell
$lane = '.runtime/opw40-squad-movement-1374'
$coordinator = 'D:/PW/primitive-wars-goal'
$game = 'C:/Users/user/AppData/Local/OpenPW-Tick1374/opw40-squad-movement-1374/OpenPW/game'
& "$coordinator/.venv/Scripts/python.exe" -B tools/opw40_squad_movement.py `
  --lane $lane --coordinator $coordinator --game $game `
  --stock D:/PW/game-src --output "$lane/receipt.json"
```
