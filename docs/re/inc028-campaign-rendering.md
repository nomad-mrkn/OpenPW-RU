# INC-028 campaign grid and pause rendering

The focused check uses the tick 1631 converted Russian content from the
v0.6-RU portable. It compares the retained executable and catalog with the
rebuilt mod and restored catalog in one private copy. The OpenRA base and
the campaign and pause art stay pinned. The desktop uses a 1920×1080
borderless window and captures the game's own framebuffer through its
screenshot hotkey.

## Campaign selector

The Russian catalog had lost both grid messages and the race names they
use as Fluent arguments. Restoring the prior definitions gives P01
`Кампания — Первобытные` and E01 `Кампания — Эльфы`, both with
`Миссия 1`. The packaged English catalog still gives `Primitive Campaign`,
`Elf Campaign`, and `Mission 1`.

The clipped text could come from texture sampling or from a stale source
rectangle. Matching the failing framebuffer to the decoded PNG placed
the bad pixels at the rectangles in the checked-in YAML. The exporter
packs sprites in the same order for both editions. The English Elf and
Exit frames are 65 and 85 pixels wide. Their Russian counterparts are
113 and 110 pixels wide. The changes move the Tyrano and Demon states,
the Exit states and the first campaign portrait. For example, the
checked-in `pic-0` starts at (1224, 601) while the Russian portrait
starts at (1480, 601). The stale rectangle begins in the Exit states
and ends inside the portrait.

The renderer recovers the frame boundaries from the opaque runs and
transparent gutters written by the converter. This assumes the
converter's frame order and one-pixel separators. The existing region
order and both the retained PNG and the English shelf layout support
that assumption. Button art uses its recovered width around the existing
center and the hitbox follows the art. Locale switches continue to use
the art from the installed content edition.

### Trailing Elf and Exit glyphs

Tick 1639 showed a dark fragment beside the selected Elf and highlighted
Exit. The retained captures match the converted selector PNG composed
with the centered overlays. The background frame itself contains the
dark labels. A texture sampling defect would put the fragment at the
sprite edge. The matching pixels extend beyond that edge into the
background draw.

Matching the idle label to the background over the glyph mask gives
Elf at (614, 254) and Exit at (610, 495). Matching just the border of the
sprite instead favors unrelated texture patches and leaves part of the
label exposed. The repair uses the glyph alignment when the atlas has
the observed Russian button widths. The packaged locale switch uses
this same atlas in Russian and English.

`check_selector_glyphs.py` compares complete rows through the right
letterbox, with separate assertions over the strip that exposed the
dark label. The older `check_frames.py` still pins the centered Elf and
Exit rectangles. At those rectangles the repaired frame exceeds its
mean error threshold of 9 (Elf 12.87, Exit 14.27). The two assertions
and their source and destination pins remain intact for coordinator
review.

## Pause and abort confirmation

The stock in-game menu's `LOGO` points to the first 256×256 region of
`chrome/assets/loadscreen.png`. That region contains the black
placeholder glyphs `Ex`. The pause menu also remains visible behind the
abort confirmation. Black fog conceals the glyphs, so the controlled
replay pans P01 until the logo position has visible terrain behind it.
The HUD Menu button reaches the layout through OpenRA's
`MenuButtonsChromeLogic`. Allies and Messages load the same layout from
`InterfaceBarLogic`, so a visibility change in that method leaves Menu
and its abort confirmation displaying the glyphs. The mod supplies
the pinned stock menu layout with the placeholder image widget removed.

## Focused checks

Build `tools/tests/Inc028ReleaseRepair/Inc028ReleaseRepair.csproj` with
`-p:GameDir=<private-portable-game-dir>` and run the resulting DLL with
the same directory as its argument. It mounts the packaged Fluent
resources and reads the production campaign atlas regions. It also
checks that the English shelf layout retains every rectangle.

Run `python tools/tests/Inc028ReleaseRepair/check_frames.py <game-dir>
<failing-frames> <fixed-frames>` on the Russian desktop captures. The
check compares selector labels and the P01 portrait against the loaded
atlas. It measures the black pixel coverage of the placeholder glyphs
in the P01 pause and abort confirmation.
