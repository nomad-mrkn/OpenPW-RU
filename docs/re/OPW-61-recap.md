# OPW-61 item 30. Demon I recap after a delayed frame

The campaign end screen calls `recap.DrawPage(true)` during the story phase.
The widget already starts page time on that first draw. We now read
`Game.RunTime` once so the first frame always samples zero.

The [EN and RU loops](OPW-60-recap.md#original-draw-loop) advance one
pixel after a wait, even when the wait spans several 80 ms intervals.
OpenPW used to jump four pixels between draws at 80 and 400 ms.
For recaps with trailing-line metadata we now advance one pixel and
start the next wait at 400 ms. The following step occurs at 480 ms.
Opening briefings and illustration timing still use page time.

OpenRA samples the crawl on render frames. When only one step falls due,
we keep its scheduled deadline as the baseline. Discarding the remainder
on every frame would slow the crawl on a 60 Hz display. This approximates
the original blocking wait. A single late step can leave less than 80 ms
until the next draw advances the text.

We ran [BriefingReveal](../../tools/tests/BriefingReveal/Program.cs) in
Release and built the mod in a private work copy. The tests cover a 320 ms
gap, 420 frame intervals at 60 Hz, and the first row at y = 394 at 7,000
and 7,039 ms and y = 393 at 7,040 ms without missed steps. We did not
capture live frames. The old seven-second screenshot lacks paired clock
samples, so we cannot attribute its one-pixel difference to a delay.
