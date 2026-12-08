# OPW-41d native building damage animations

The Russian installation supplies nine damage banks in `Jw2_07.trc`, with SHA-256
`bd81c5f961a6f4d7247610e13df462ab861f171b1dfb81a59d710fa99aa5f45e`. The stock
oracle baseline has the same archive bytes. OpenPW opens the local archive through
the installer readers and places the decoded frames in a graphics sheet in memory.
The source lookup uses `GAME_SRC_DIR`, the conversion manifest, then installer
detection. The final capture exercised the manifest path.

## Format and playback

For family `f`, member `40 + 64*f` is the RGBx palette. The following 63 SPZ members
are three 21-phase bands in severity order. Families 0–4 use the palettes
`5.pnt`, `2.pnt`, `3.pnt`, `1.pnt`, and `4.pnt` in that order. Families 5–8
use the four Elf spark banks. The original draw selects a family per anchor.
The Russian `Jw2_09.trc` CHRs store the anchor count, ordered family IDs, X offsets,
and Y offsets at `0x13e0`, `0x170c`, `0x180c`, and `0x190c`. Signed SPZ offsets
move each frame's top-left relative to the CHR anchor. The installed source test
checks all 38 current building bindings and decodes all 567 SPZs.

The stock draw at `0x45af96–0x45b054` reaches the blitter dispatch at `0x48e435`.
CHR field `0x338` selects mode 4 for Primitive and Elf and mode 6 for Tyrano
and Demon. With channel levels `n` of 32, 64, and 32, source `s`, and before-draw
value `d`, the observed mode 4 output is
`min(n-1, max(s, floor(d*n/(n-s))))`. Mode 6 is `floor(d*(n-s)/n)`.
Index zero leaves the background intact. I considered whether the SPZ pixels
were conventional alpha overlays or destination-dependent effects. The captured
before and after pixels resolve both modes to the formulas above. The OpenPW
shader applies them to the RGB565 channels of its own framebuffer background.

The original actor phase advances modulo 21 at `0x456c2a`, persists across bands,
and follows simulation ticks on the measured map actors. OpenPW advances that
clock at one phase per two 36 ms world ticks and retains its position through
repairs. Tier boundaries subtract the integer quarter of maximum HP repeatedly
and advance on strict inequality. Tick 1461 authenticates the stock onset at
2249 HP for PowerHouse and 3749 HP for Sanctuary, with the effect cleared on repair
to 2250 and 3750 respectively. The candidate equivalents are 1874/1875 for the
2500-HP PowerHouse and 2999/3000 for the 4000-HP Sanctuary. The 350-HP Bubble
crosses at 263, 176, and 89, inclusive on the milder side.

## Paired evidence

`stock4race3/events.jsonl` and `capture-final/paired/frames.jsonl` in the lane
runtime pair PowerHouse (type 100), Sanctuary (96), Tyrano Nest (130), ElfTree
(114), and Demon Volcano (147). The three non-Primitive stock actors came from
authenticated stock campaign records planted in the isolated P01 fixture. The
hook held HP one point below each of the three thresholds. Each of the seven
anchors yielded one full consecutive cycle in each band, for 441 frame pairs.
The earlier `stock4race2` set missed the Tyrano Nest's band-three tick 64 sample
and caught its phase at tick 85. The repeat resolved that sampling gap.

The comparison aligns source pixels using each anchor and signed offset, at one
framebuffer pixel per native pixel. The stock viewport is 800×600 and OpenPW is
1000×720. It checks frame and palette content and the before-to-after RGB565
mapping on each game's own background. The measured mean phase intervals span
70.90–71.15 ms for stock and 69.64–70.38 ms for the sampled candidate cycles,
against nominal periods of 71 and 72 ms. Every paired sequence advances
consecutively across all 21 phases. The focused probe additionally covers
threshold equality, persistence, stepped and full repair, several extra
families, anchor order, body sprites, workers, construction sites, and Trap.

`comparison-final.json` records the paired frame, source, capture, and trace
hashes. The runtime comparison covers the five actors above in the Windows
Modern GL renderer at native zoom. Other supported buildings have CHR binding
evidence and the extra focused examples have OpenPW draws. The initial phase of
a newly completed stock building and high-DPI or zoomed presentation remain
open evidence points. Alien4 (CHR 164) has native damage anchors and currently
has no OpenPW actor binding.
