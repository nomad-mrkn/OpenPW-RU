# OPW-60 item 30. Demon I recap timing

We kept the OpenPW row positions. The [OPW-55 comparison](OPW-55-campaign-results.md)
puts the first row at y = 393 in the original capture labelled seven seconds.
The original needs at least 7,040 ms on its own timer to reach that row.
The label measures time from Escape. We cannot recover the exact timer
value at capture from that label.

## Original draw loop

We identified both x86 executables with REA. Their SHA-256 digests match
the [OPW-55 references](OPW-55-campaign-results.md#verification-and-reproduction).
We compared the following half-open virtual address ranges byte for byte
with pefile and read the instructions with Capstone. EN and RU match in
all five ranges.

| Address range | Operation |
| --- | --- |
| `0x466724..0x4667b7` | At width 800, set the top and bottom to 210 and 465. |
| `0x466835..0x4668a9` | Set the offset to top minus bottom minus 16. Save the initial clock sample. Draw, increment the offset unless stopped, present, wait and poll input. |
| `0x4669f1..0x466a6a` | The second loop uses the same offset, draw order and wait. |
| `0x466c18..0x466d52` | Wait until the unsigned clock delta reaches 80. Add the full delta to the previous sample. Draw at top minus offset, checking the terminator before clipping. |
| `0x4881c0..0x4881fd` | Read `timeGetTime` through import slot `0x12bf7d4` and store the result at `0x1296748`. |

Both loops draw **before** the first wait. The first row starts at
`210 - (210 - 465 - 16) = 481`, outside the clip. Before the stop,
after n completed waits its top is `481 - n`. The first eligible draw
at the inclusive clip boundary occurs after 16 waits, at least 1,280 ms
from the initial sample. The glyph itself may have blank pixels at the top.

The instruction at `0x466c2d` advances the baseline by the elapsed delta,
including any delay beyond 80 ms. A slow iteration therefore postpones
later steps. It cannot explain an extra pixel of progress at 7,000 ms
on a shared clock. [OpenPW](../../OpenRA.Mods.Pw/Widgets/PwBriefingCrawl.cs)
computes the step from elapsed page time and can catch up after a late
frame. We have no paired frame timestamps that measure this difference.

## Check

We ran a private Release copy of [BriefingReveal](../../tools/tests/BriefingReveal/Program.cs)
with three extra recap samples. All checks passed, including y = 394
at 7,000 and 7,039 ms and y = 393 at 7,040 ms. We did not launch either
game or record new frames. A comparison of live timing still needs the
initial timer sample and the capture instant on the same clock.
