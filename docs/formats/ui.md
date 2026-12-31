# Interface art (`JW2_01.TRC`, `JW2_02.TRC`, `JW2_07.TRC`)

All 8-bit images use a separate 1,024-byte palette (256 × R, G, B, 0): `.pnt`, `.pn` or `.p`, usually the entry
just before the image. Pure green (`0x00ff00` in palettes, `0x07E0` in 16-bit art) is the transparent key in
interface panels.

## Sprites: `.spz`, `.sp`, `.s`

One or more [`.chr` frames](chr.md#frame-header-32-bytes) back to back, with no palette. Interface sprites store 0
in the mirrored-offset fields. This covers all 683 `.spz` and 63 `.sp`/`.s` files: buttons, icons, result titles
(`Win`, `Defeat`), resource icons (`Food`, `Water`, `Stone`, `House`), the minimap dot (`Icondot`), effects in
`JW2_07` (`Debs` debris, `Elfspark`, `Undatt`, berry bushes `Bery<v><s>`).

## Raw 8-bit sheets

No header; tiles stored one after the other, each `w × h` bytes.

| File | Tile | Count | Content |
|---|---|---|---|
| `Char_small.t` (+ `.p`) | 38 × 38 | 170 | Small portraits, by unit type index (see [chr.md](chr.md)) |
| `Char_middle` | 50 × 50 | 170 | Larger portraits, same order, palette of `Char_small.p` |
| `Action.trt` | 38 × 38 | 74 | Command buttons (move, attack, stop, gather, build, …) |
| `Upgrade.trt` | 38 × 38 | 48 | Upgrade buttons |
| `Item.trt` | 38 × 38 | 32 | Item buttons (Blacksmith items) |
| `Magic.trt` | 38 × 38 | 16 | Spell buttons |
| `Tech.trt` | 38 × 38 | 10 | Tech buttons |
| `*.scr` | 800 × 600 | 1 | Full screens: `Loading`, victory and defeat per race (`P/E/T/D_win`, `_def`) |
| `Fogmask1/2.trt` | 512 × 512 | 1 | Fog-of-war edge masks (D) |

`JW2_02` has these portraits and button sheets four times, in 13-entry blocks starting at entries 0, 13, 26 and
39: one block per race (Primitive, Elf, Tyrano, Demon). The images are the same; each race's block has the
button frames in its own style.

## `Intfbg.spr`: interface bar

`u16` width (800), `u16` height, 8 zero bytes, then `width × height` bytes. One per race, each after its palette
(`Primitive.pn`, `Elf.pnt`, `Tyrano.pnt`, `Demon.pnt`): the bottom bar, with a green surround and a black hole
for the minimap. Heights differ: Primitive 161, Elf 164, Tyrano 179, Demon 148; each has its hole about 8–10 pixels
above its bottom edge, and blank plaques where the Menu, Allies and Msg buttons go (the buttons are separate
`.spz` frames). The original Elf and Demon Menu buttons carry a picture, not the word; the mod's installer makes its
own lettered Menu buttons on each race's plaque (`MenuButtons.cs`, with open-licence fonts).

## Menus: `.mnt` and the per-race menus

`Main.mnt`, `Single.mnt`, `Select.mnt`, `Mainload.mnt`, `Brief.mnt`, `Continue.mnt`, and per race (`P_`, `E_`,
`T_`, `D_`) `game_menu`, `load_menu`, `save_menu`, `end_menu`, `yesno_menu`, `mission_menu`, `option_menu`,
`allies_menu`, `message_menu`, `wait_menu`.

- Header: `u32` widget count, `u32` record count (the widgets with a record), −1, 4.
- Widget records (in `Main.mnt` 0x2a4 bytes each from 0x10; the size varies between files): `i32` 6–9 the screen
  rectangle x1, y1, x2, y2 (inclusive, on the 800x600 screen), `i32` 10–13 the frames of a button's states
  (normal, hover, pressed, disabled; indexes into the frames of the chain, −1 when none), the name at +0x9c.
  `Main.mnt`: `bg`, the buttons `single`, `multi`, `replay` (the Intro picture), `credit`, `quit`, an unnamed text
  area at the bottom right (675, 578, 789, 598), and `bink`, where its video plays (68, 168, 738, 450).
  The installer exports `Main.mnt` as `chrome/main-menu.png` and `mods/pw/chrome/main-menu.yaml` (Chrome.cs).
- Resource chain, up to the end of the file: blocks of `u32` type, `u32` byte size, data.
  - 1: palette (1,024 bytes);
  - 2: one `.chr` frame (the background and every button state; English text is part of the images);
  - 4: a Bink video (`BIKi`): the animated backgrounds of `Main.mnt` and `Single.mnt`. `Main.mnt`'s is 668x277,
    15 fps, 20 s: a slideshow of the races' artwork in the panel.

`Brief.mnt`, the campaign's briefing screen: three widgets, the header text (99, 25 - 700, 100), the story text
(99, 120 - 700, 510) and `button` (336, 532 - 465, 563), CONTINUE, whose normal and hover images are the file's two
frames; no background (the page's picture fills the screen). The installer exports the button and the areas as the
chrome collection `briefing` (Chrome.cs); PwBriefingWidget draws the screen.

`Select.mnt`, the tribe selection before a campaign ("TRIBE SELECTION"): 7 records of 0x2a4 bytes (the last cut short
at the resource chain): `bg`; the buttons `pri` (577, 147 - 719, 211), `elf`, `tyr`, `demon`, `exit` (613, 495 - 697,
529), four states each (frames 1-20; their normal frames are the dark text the background shows); and `pic` (73, 144
- 531, 528), no frames of its own: the five frames after the buttons are its pictures, 459x385, in order the
Primitive Man (the Chief), the Elf (an AngelElf), the Tyrano, the Demon and a landscape. The background shows a
dinosaur skull there. In the original, hovering a tribe shows its picture. The installer exports it as the chrome
collection `campaign-select` (Chrome.cs); the mod's Campaign button opens it (PwMainMenuLogic), with the chosen tribe's
missions on a panel over its picture.

`Credit.mnt` is a stub ("this is null data").

## Cursors: `Mouse100.mcs`

The EN and RU installations contain identical art in slot 11 of `Jw2_01.trc`. The 206,416-byte
file starts with four little-endian u32 values (16, 100, 32, 32). Frame i starts at
`16 + i * 2064`. Read four little-endian i32 values (hotspot X and Y from the top left, 0, 0),
then 32 × 32 row-major little-endian RGB565 pixels. Zero leaves the background visible.
Expand each channel by copying its high bits into its low bits. No palette applies.
The chrome installer writes a single 3,200 × 32 RGBA strip and subtracts (16, 16) from
each hotspot for OpenRA. The executable reads slot 10 (`Mousec.dat`) as a network identifier.

| Stock use | Zero-based frames | OpenPW cursor |
|---|---|---|
| Menu, idle, hover before selection, placement, minimap | 0 (same image and hotspot as 64) | default, pw-idle, select, move-minimap |
| Scroll | top 1, right 2, bottom 4, left 8, add adjacent directions for corners | scroll-t through scroll-tl |
| Wait, hand, harvest, build or repair | 13, 7, 36, 72 | wait, sell, harvest, repair |
| Attack, patrol, pink spell, move | 40–47, 48–55, 56–63, 64–71 | attack, attackmove, ability, move |
| Pick up, enter, unload | 80–83, 92–95, 96–99 | capture, enter, deploy |

The RU executable dispatches world modes at 0x4742d4. It advances by one frame in ascending
order and wraps each range independently. It checks elapsed time on game ticks, using 110 ms for
patrol, pickup and both transport loops and 100 ms for move, attack and spells. Spell modes
can also select the blue sequence (48–55). The hand and transport names describe the OpenPW
bindings. The stock game uses the ordinary pointer on invalid building previews and at a fully
blocked edge with nothing selected. The red no-entry drawings in the file have no confirmed
live trigger. The world widget uses the single-frame aliases in `cursors/world.yaml` to follow
the game clock.

## Fonts: `.fnt`

`Fe0809rd` (8 × 9), `Fe1011rd` (10 × 11) and `Fe1218rd` (12 × 18) store
256 metric bytes followed by 256 row-major indexed cells. `Fh1818ad`
holds 2,400 Korean 18 × 18 glyphs.

In the Russian briefing, `Fe1218rd.fnt` selects cells by Windows-1251
byte and uses the corresponding metric byte as its horizontal advance.
Index zero leaves the backdrop visible. Other indices select opaque
colors from `Font.pnt` (RGB plus one unused byte per entry). The stock
Windows render expands those colors from RGB565. The campaign importer
copies the face and palette from the player's `Jw2_01.trc` for local use.

## Confirmed by

`research/tools/sniff.py` (classification), `raw_preview.py`, `mnt_parse.py` (every menu file ends exactly with
its chain), and the previews in `research/previews/ui/` and `research/previews/menus/`.
