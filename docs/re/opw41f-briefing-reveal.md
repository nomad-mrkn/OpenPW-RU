# OPW-41f campaign briefing reveal

The tick 1361 `OPW40_BRIEFING_REFERENCE_FOCUSED PASS` sampled the Russian
Primitive Stage I briefing in an 800 × 600 client. Its header stayed fixed.
Story lines entered from the bottom at full horizontal width and moved up
through a clip. The median of 45 sampled single-pixel steps was 123 ms,
and consecutive lines had 23 px between their starts. The retained
observations put the first partial line at +5.799 s from the recorded
faction click. The passage was still advancing at +49.033 s and had
settled by +90.392 s. Those observations bracket behavior in the sampled
host session.

The task calls for a stationary, character-by-character reveal in the
candidate. An exact reconstruction of the observed effect would use a
vertical crawl. The reference supplies a line interval and the candidate
uses that value, 23 × 123 ms = 2,829 ms, to reveal each nonempty wrapped line
in reading order. The number of text elements in a line determines their
spacing in time. Empty lines give paragraph spacing. Wrapping happens
before reveal. The clock starts on the first draw of each page and uses
monotonic UI time through the mission pause. The resulting completion time
depends on the project's line wrapping. The original entry delay, scroll
geometry and completion time are outside this candidate measurement.

The candidate uses the existing 14 px Bold header and Regular story with
the project's outline and colors. Those font aliases load FreeSans Bold
and FreeSans Medium, respectively. The header appears from the first frame.
Existing campaign pages, translations and images supply the presentation
content. The ending story shown via the release cheat keeps its immediate text.

A click outside Continue left the reference briefing open. Continue
started the transition during the crawl and after completion. The
candidate preserves the controls: Continue, Enter and Space advance the
page, and the last page starts the mission regardless of reveal progress.
Escape closes the briefing.

On the Windows candidate at 1920 × 1080, the first line had 23 distinct
partial samples. The first sampled ink on line two was at +3.067 s, and
the last story-pixel change was at +11.357 s in the completed run, both
relative to the first briefing frame. The fixed header and the completed
Russian paragraphs were readable in the recorded frames. In the early
run, an outside click left the reveal active. Continue was pressed
at +2.33 s and reached play. In the separate completed run, Enter reached
play. Both routes recorded the first P01 campaign trigger at simulation tick 129
after the overlay closed and exited with code 0.

The exact-font request for the Russian `Fe1218rd.fnt` proportional bitmap
face remains pending. The reference measured 12 × 18 px cells. Stock pixel
matching and exact motion parity would require further acceptance. The
reference sampled one mission. Alternate keyboard behavior, other mission
timings and the audio mix remain unmeasured. The D08 opening and locale
catalog retain their tick 1444 and tick 1449 acceptance evidence.

## Wave 2 paired Windows result

`OPW41_BRIEFING_PAIRED_WINDOWS MISMATCH` on Wave 2 `ecbe45f8` and
OpenRA `c544bb83`. The paired sample used Russian Primitive Stage I in two
800 × 600 clients. The stock observer and the OpenPW observer used the same
owned-window `PrintWindow` capture. Times below are host monotonic seconds
after mouse-down on the final action that opens the briefing: stock faction
selection at (642, 180), OpenPW mission Play at (540, 518). Click release
followed mouse-down by about 71 ms in both runs. Each interval extends from the
start of the preceding capture to the end of the first capture showing the
change. The click time includes host input queuing and game loading.

| Observation | Stock | OpenPW |
| --- | --- | --- |
| First partial story line | 1.4408–1.4825 s. First foreground pixel at (235, 465). | 10.6865–10.7314 s. First foreground pixel at (101, 128). |
| Viewport and line motion | Rows 210–465 contained moving ink. The first line entered at y=465 and widened vertically as rows appeared. At +21.875 s a line occupied y=210–225. At +21.974 s its pixels had moved up one row and the row that would have moved above y=210 was clipped. | The first line grew rightward from x=101 at a fixed baseline y=134. Completed story ink lay at y=126–258 with no upward movement or viewport crossing. |
| Last story-pixel movement | 32.6414–32.6828 s. The first visible band moved from y=213–225 to y=212–224. | 27.4194–27.4644 s. The final horizontal reveal finished at a fixed baseline. |
| Completed display | Body foreground stayed unchanged for 62.37 s after the last sampled change. Earlier lines had passed out of view. | Body foreground stayed unchanged for 6.59 s after the last sampled change. All six wrapped lines remained in view. |

The stock runs agree on the upward direction, clipping and 23 px normal line
pitch. The fresh run yielded a median sampled one-pixel step interval of 67.6 ms
in 104 matched steps. Tick 1361 yielded 123 ms and bounded completion between
49.033 and 90.392 s in its retained run. Continuous sampling narrows completion
to a 41.4 ms window for the fresh run. The non-overlapping host times indicate
that the old bracket cannot serve as a portable completion target. The data
establish within-run pixel motion and host timing. They leave timer source and
the cause of the between-run timing difference open.

Tick 1361 matched the stock header and story pixels to `Fe1218rd.fnt` with
12 × 18 px cells and zero extra advance. The table pairs advance pixels in
that face with the 14 px glyphs read through the candidate's pinned OpenRA
FreeType rasterizer at scale 1. On the completed candidate capture, all opaque
probe pixels matched at three first-word positions in the body and one in the
header. The body positions gave baselines of y=134, 157 and 180. Exact glyph
usage remains open. The current licensed FreeSans faces supply the candidate
glyphs. The stock font and raw reference captures remain local evidence.

| Glyph | Fe1218rd | FreeSans story | FreeSans Bold header |
| --- | ---: | ---: | ---: |
| А | 9 | 9 | 10 |
| К | 8 | 9 | 10 |
| П | 9 | 10 | 11 |
| д | 7 | 8 | 10 |
| и | 7 | 8 | 9 |
| м | 10 | 9 | 9 |
| о | 7 | 8 | 8 |
| щ | 12 | 10 | 14 |
| ё | 12 | 8 | 8 |
| Space | 12 | 4 | 4 |

The compatible code change sets the distance between consecutive nonempty
campaign story lines to 23 UI pixels, measured at scale 1. The unit test
checks the pitch and retains every grapheme and duration assertion. The tick
1462 Windows assertions require accumulation at the final first-line position
and second-line ink at 2,829 ± 350 ms from the first briefing frame. A clipped
crawl enters at the lower edge, moves ink away from each sampled row and drops
earlier lines at the upper edge. Replacing the stationary reveal would conflict
with those assertions. Their disposition stays with the coordinator.

Run `python -m pytest -q tools/tests/BriefingReveal/test_paired_briefing.py`
with `OPW41_BRIEFING_PAIR` set to the lane evidence directory to verify the
Windows observations. The three tests validate the measured pair, including the
mismatch. The lane receipt binds local captures, render inputs and command
exits to the delivery. D08 opening and locale catalog evidence retain their
existing pins.
