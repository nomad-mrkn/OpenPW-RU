# OPW-40f stock minimap orders

In the English Primitive Man Stage I campaign, an unmodified right-click
on the minimap issued **Move** in the default mode. With the **Attack**
button armed, left-click issued **attack-move** and right-click canceled
the mode. A default-mode left-click panned the camera with the same
selection and issued no actor order. The Attack button was at client
`(483, 531)` and set the observed mode word to 5. Both Attack outcomes
returned it to 0. The captured order dispatches occurred on button-down,
before the corresponding button-up.

| Selection and mode | Button and client pixel | Stock tick | Result |
| --- | --- | ---: | --- |
| One PowerMan, default | Left `(418, 551)` | 23 | Camera origin `(1939, 2219)` to `(2144, 1984)` |
| One PowerMan, default | Right `(417, 556)` | 39 | Move, code 4, to `(2496, 2432)` |
| One PowerMan, Attack | Left `(420, 556)` | 62 | Attack-move, code 5, to `(2592, 2432)` |
| One PowerMan, Attack | Right `(419, 556)` | 86 | Cancel Attack, camera stays at `(2144, 1984)`, no order |
| Two PowerMen, default | Left `(423, 553)` | 118 | Camera origin `(2208, 2048)` to `(2272, 2048)` |
| Two PowerMen, default | Right `(419, 555)` | 134 | Move toward `(2560, 2400)`. Unit offsets `17168` and `25984` got `(2569, 2381)` and `(2541, 2381)`, respectively. |
| Two PowerMen, Attack | Left `(417, 555)` | 156 | Attack-move toward `(2496, 2400)`. The same offsets got `(2500, 2410)` and `(2484, 2388)`, respectively. |
| Two PowerMen, Attack | Right `(416, 555)` | 178 | Cancel Attack, camera stays at `(2272, 2048)`, no order |

Positions are stock world pixels. The 800 × 600 client put P01's
96 × 96 minimap at `(339, 480)`. Each client pixel in the minimap
represented one cell. Subtracting that origin and multiplying each axis
by 32 reproduced all four dispatch points. The squad dispatches
carried a single point into the order routine and emitted two packets
with distinct ground destinations. The order packets had a zero actor
target. The selected units entered action 21 after code 4 and action 33
after code 5, with the packet's coordinates retained in the actor
record. Their world positions changed while the camera stayed fixed.

Two interpretations fit a click that makes the world viewport change.
It could move the camera, or it could send a movement order that takes
effect under the current camera. The default left-click states showed
only the camera change, and the selected actors stayed still. The Move
and attack-move cases each had a dispatch, actor packets and movement
under a fixed camera. The stock call sites at `0x475b33` and
`0x47596c` carry the ground point to the order routine. The
`0x46d93f` and `0x46d9a6` packet probes and actor state samples
follow the order through to individual units.

The fixture used reachable ground in one square campaign minimap. The
capture leaves keyboard modifiers, other targeting modes, fogged or
blocked destinations, map scaling, and larger formations unmeasured.
The squad coordinates describe the sampled formation at issue time.
Tick 1367 supplies the authenticated color and radar warning reference
for the shared work on items 8 and 19.
[Tick 1367 authentication](../../../../primitive-wars-goal/.runtime/coordinator/tick1367-20261206/minimap-authentication.json)

The trace came from an isolated baseline-verified stock copy using the
existing parallel window launcher. Inputs were window-targeted
`PostMessageW` messages. The receipt binds the owned PID and HWND, source
and copy inventories, input timestamps, camera and unit state, and
before-and-after frames. The trace SHA-256 is
`7fe677557923adb2e101556f51ea828ca202f54c7e5797c219d1bdf36b6e5f2c`.
[Tick 1374 receipt](../../.runtime/opw40-minimap-orders-1374/receipt.json)

From this worktree, check the retained capture with the shared virtual
environment. Set `OPW40_MINIMAP_ORDERS_CAPTURE` to the absolute path to
the retained `p01-observed` directory when checking from another
checkout.

```bash
r=.runtime/opw40-minimap-orders-1374
OPW40_MINIMAP_ORDERS_CAPTURE="$r/p01-observed" \
  D:/PW/primitive-wars-goal/.venv/Scripts/python.exe -B -m pytest -q -p no:cacheprovider \
  tools/tests/test_opw40_minimap_orders_reference.py &&
  echo 'OPW40_MINIMAP_ORDERS_REFERENCE_FOCUSED PASS'
```
