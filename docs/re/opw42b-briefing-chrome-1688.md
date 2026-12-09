# OPW-42b campaign briefing chrome

The reference is the installed Russian edition in `D:/Primitive Wars`. The separate RU copy agrees on the briefing inputs. The English archive also has the same layout of campaign pictures and common menu records. The converter reads the owned archives and writes local PNGs through the existing `chrome` install stage.

## Archive evidence

`Jw2_06.trc` holds two 800×600 JPEGs per mission. `_0.JPG` is a campaign map with mission-specific annotations. `_1.JPG` is an illustration. Both include the race surround through the bottom of the screen. `_2.JPG` through `_9.JPG` are one-byte placeholders in the checked editions. Each race has 12 distinct map JPEGs and 12 distinct illustrations. The first mission supplies the race fallback when the map package has no picture.

| Race | First mission | `_0.JPG` member | `_1.JPG` member | Local fallback atlas |
|---|---|---:|---:|---|
| Primitive | P01 | 22 | 23 | `chrome/briefing-primitive.png` |
| Elf | E01 | 54 | 55 | `chrome/briefing-elf.png` |
| Tyrano | T01 | 86 | 87 | `chrome/briefing-tyrano.png` |
| Demon | D01 | 118 | 119 | `chrome/briefing-demon.png` |

`Jw2_02.trc` has a single `Brief.mnt` at member 100 and a `Continue.mnt` at member 99. The two 130×36 frames in `Brief.mnt` are the source of the existing common sheet. All four stock campaign screens use a 103×35 Continue image at `(354, 550)`. Palette member 52 and sprite member 54 match that image. Member 76 gives the same observed pixels. Members 55 and 77 differ from the idle image. Moving the pointer over Continue did not expose either alternate image in the sampled frames. The race atlases use the observed image for both pointer positions.

Two interpretations of the dark lower region were plausible. A separate race control panel would require another menu sprite under Continue. The stock pictures agree with the JPEGs on both sides of Continue and down to the last row, which supports a baked-in surround and one button overlay. The decoded race fallback backgrounds are byte-identical to the existing first-mission PNGs within the 800×600 picture. The widget gives the current mission's picture priority. A content directory with the common sheet alone still uses the published layout.

## Layout and regression boundary

The race collections in `mods/pw/chrome/briefing.yaml` define the header `(204, 85, 272, 125)`, crawl `(180, 210, 400, 256)`, and Continue `(354, 550, 103, 35)` rectangles in the 800×600 layout. The sampled stock title ink begins on rows 85–87. The header uses a 20-pixel pitch and leaves room for six lines above the crawl. The crawl keeps the tick 1608 clock and 23-pixel pitch. The four art comparisons use the initial stock map. The authenticated P01 reference switches to the illustration about 15 seconds after showing the map. The candidate keeps the existing mission picture sequence and authored text conversion. The stock header includes a location field and uses different line breaks.

The archived tick 1608 early-click assertion uses `(400, 548)`. Fresh stock P01 and E01 captures held simulation at tick 0 after that click and reached tick 2 after clicking `(400, 568)`. E01, T01 and D01 also ignored `(400, 540)` and accepted `(400, 568)`. The fresh candidate replay fails the unchanged tick 1608 assertion at the pinned coordinate. Its clock, clipping, typography, and licensed glyph checks pass. The four-race visual tests exercise the measured Continue point and check that `(400, 548)` leaves the briefing open.

The opt-in tests in `tools/tests/BriefingReveal/test_briefing_chrome.py` check the installed atlases against stock frames, rendered race and mission art, the two Continue points, and P01 Enter and Escape. Set `OPW42_BRIEFING_CHROME_PAIR` to the private visual comparison manifest before running the focused pytest file. The lane receipt records the original inputs, generated outputs, build, captures, and exact commands. The integrated gate also requires the OPW-42a audio regression on the same build.

## Verification

On pinned OpenRA `c544bb8307000ad8d9c5e4ae5647cba2297ab933`, each atlas background exactly matched the RGB bytes of its installed first-mission picture. The largest per-channel mean absolute difference between an original frame and an installed art sample was 3.253 levels on a scale of 255. The largest difference over the opaque Continue pixels was 4.175 levels. All four candidate renders matched the installed art byte for byte in the sampled regions and passed the native title and Continue checks.

The direct atlas fallback uses OpenRA's linear filtering. Its rendered comparison allows a two-level difference per channel. The common fallback and the mission picture priority check compare the sampled RGB bytes exactly.

All 15 visual tests passed against the same candidate build. The archived tick 1608 pair passed all four pinned tests. The final candidate pair passed three, with the early-click coordinate accounting for the fourth result. The coordinator's combined build still needs the OPW-42a audio check.
