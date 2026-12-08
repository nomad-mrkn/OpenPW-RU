# OPW-41f Russian P01 briefing crawl

Tick 1599 authenticated a mismatch on `9577098e` with OpenRA `c544bb83`.
The stock pixels show a moving block of text. At 800 × 600 the ink enters at
row 465, rises in one-pixel steps about every 80 ms, and clips at row 210.
The line pitch is 23 px. The crawl preserves the line breaks authored in the
intro story. Previously converted paragraphs can still wrap by measured
advances. The final text holds in place for Continue.

The prior 1.44–1.48 s measurement included the campaign selection click and
used fully opaque ink. A second possible clock starts when the briefing
title first becomes visible. The new pair uses the title because it gives
both games the same visible event after entry loading, and the renderer starts
the crawl clock on the overlay's first draw. The replay brackets story onset
using the entry edge, including antialiased pixels, and completion using the
last change to the story ink.

| From first visible title | Stock | OpenPW |
| --- | --- | --- |
| First story ink | 1.260–1.345 s | 1.364–1.451 s |
| Crawl completion | 32.558–32.644 s | 32.488–32.580 s |

The comparison allows one 80 ms crawl step beyond the capture intervals.
It checks the row boundaries, successive upward clipping, 23 px line pitch,
and sampled Cyrillic advances in the title and body. Completed Enter,
early mouse Continue after an outside click, and early Escape reached
P01 Lua tick 129 through ordinary window input.

OpenPW uses the measured `Fe1218rd.fnt` advances with the bundled FreeSans
rasterization. The exact `Fe1218rd.fnt` face remains an open acceptance item.
The local paired marker covers the assertions above. The tick 1462 receipt
continues to cover the historical reveal and skip behavior on its original
pins.

To replay the saved pair from this worktree in PowerShell:

```powershell
$env:OPW41_BRIEFING_CRAWL_PAIR = (Resolve-Path '.runtime/opw41f-briefing-crawl-repair-1600/pair.json').Path
& 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe' -B -m pytest -q -p no:cacheprovider tools/tests/BriefingReveal/test_crawl_windows.py
```
