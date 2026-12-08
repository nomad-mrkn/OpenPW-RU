# OPW-41f licensed briefing face

The Russian campaign installer reads `Fe1218rd.fnt` and `Font.pnt` from
the player's `Jw2_01.trc`. It copies them to the local content directory
and enables the bitmap renderer on the converted briefings. Re-run campaign
conversion for existing content. An edition without those members, older
maps, or a missing or incorrectly sized local file uses the existing
FreeSans heading and story with the measured fallback advances.
The candidate's mounted filesystem check exercised an older content
directory and missing or truncated copies of each optional file.

The font begins with 256 advance bytes and stores 256 successive 12 × 18
row-major cells. The Russian briefing addresses those cells using
Windows-1251. The atlas uses the supplied palette and RGB565 channel
expansion. A palette index could have specified coverage for blending over
the picture. In the stock heading and two story samples, each nonzero
index yielded the same RGB value across different backgrounds. The
renderer uses opaque palette colors for these indices and leaves index
zero transparent. It keeps the atlas in memory for the briefing. The asset
installer reads the source installation without modifying it.

The Windows check reuses the authenticated tick 1600 stock P01 capture.
It measures both renderers from the first visible title and retains the
timing, 23 px pitch, bottom entry, top clip and control assertions. The
candidate observation uses the bitmap palette's foreground color. The
additional check reads the pinned archive member directly and locates
representative Cyrillic glyphs individually on the captured heading and
two crawl lines. It reports their screen positions, palette pixel counts
and advances. It checks the candidate's transparent pixels against the
briefing picture and the stock story's transparent pixels against the
pre-entry capture of that picture.

| From first visible title | Stock | OpenPW |
| --- | --- | --- |
| First crawl ink | 1.260–1.345 s | 1.298–1.384 s |
| Last crawl change | 32.558–32.644 s | 32.493–32.583 s |

Completed Enter, early mouse Continue and Escape each reached a positive
P01 simulation tick. An outside click during the crawl left the briefing
open.

Replay the focused check with the shared Windows Python and the lane pair
manifest. The receipt records the build, captures, input and source pins.

```powershell
$env:OPW41_BRIEFING_CRAWL_PAIR = (Resolve-Path '.runtime/opw41f-licensed-font-1605/pair.json').Path
& 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe' -B -m pytest -q -p no:cacheprovider tools/tests/BriefingReveal/test_crawl_windows.py
```

The paired measurements cover Russian P01 in an 800 × 600 client. The
Windows stock heading has no matching text-free frame, so that check
compares palette-colored glyph pixels and visible foreground. Other missions
and viewport scales were outside the capture. Tick 1462 retains the
historical reveal and skip evidence at its original pins.
