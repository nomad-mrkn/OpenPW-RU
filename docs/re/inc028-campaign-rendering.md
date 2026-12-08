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
