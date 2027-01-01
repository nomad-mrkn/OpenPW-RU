# Character file (`.chr`, `JW2_09.TRC`)

One file per unit or building type: game data, palette, animation frames and sounds. `JW2_09.TRC` holds 170
entries (`0xaa`), loaded by index into a table of type records. Entries named `Null.chr` are 1-byte empty slots.

## Layout

| Offset | Size | Content |
|---|---|---|
| 0x0000 | 0x24bc (9404) | Type record, copied as-is into the game's type table (`0x677248 + index * 0x24bc`) |
| 0x24bc | 0x400 | Palette: 256 × (R, G, B, 0) |
| 0x28bc | | Frames: 14 groups, each `count` × (32-byte header + data) |
| | | Sounds: 9 groups, each `count` complete `RIFF/WAVE` files back to back, up to the end of the file |

### Type record (known fields)

The game loads record *n* to `0x677248 + n * 0x24bc`, so a field at offset *o* is the address `0x677248 + o` in
Ghidra. `research/tools/ghidra/TableRefsPw.java` lists every code reference by offset (139 distinct fields are
used); `research/tools/chr_stats.py` dumps the fields below to CSV. Indices below 96 are units, 96 and up are
buildings.

Confidence: **C** confirmed in the reference program's code (static analysis of the owner's own copy), **D** deduced from the values only.

| Offset | Type | Field | | Evidence |
|---|---|---|---|---|
| 0x0000 | `u32` + text | 100, then the artist's source path (`D:\Jwar2\0 Character\...`) | C | |
| 0x010c | text | Name (`BuildMan`, `Soldier (Fire Arrow)`) | C | `LEA` in `0x46e035`… |
| 0x014c | `i32` | Kind: 0 combat unit, 1 wild, 2 non-combat (buildings, Revolver) | D | `FUN_004613f9` tests `!= 2` |
| 0x0154 | `i32` | Hit points (base) | C | `FUN_00458b2c` level-up, `FUN_004613f9` spawn |
| 0x0158 | `i32` | Attack (base) | C | same |
| 0x015c | `i32` | Armour (base) | C | same |
| 0x0160, 0x0164 | `i32` | Two more levelled stats (zero in the sampled units) | C | same |
| 0x0168–0x0178 | `i32[5]` | Level-9 caps of the five stats above | C | `FUN_00458b2c` |
| 0x017c | `i32` | Movement class: 0 ground, 1 building, 2 hover (Insect, Rhamphos, Warlock, Alien1-2), 3 air. It picks the step check (`0x45cb18` table in `FUN_0045cae0`: ground needs the walkable bit; hover the walkable or water bit; air anything) and the weapon target-mask bit (`FUN_00457c40`, [effect.md](effect.md) 0x154) | C | `== 1` starts construction in `FUN_004613f9` |
| 0x0180 | `i32` | Bubble frame group (0 small, 1 medium, 2 large) | C | [Weapon 39 draw path](../re/OPW-60-bubble.md) |
| 0x0184 | `i32` | Population used (units) / provided (House 10, Nest 10, Sanctuary 9) | D | AI divides its budget by it, `FUN_0041e670` |
| 0x018c | `i32` | Build / training time; construction runs `0x18c / 10` steps | C | `FUN_004613f9` |
| 0x0190 | `i32` | Cost (main resource) | C | subtracted from the player's resource, `FUN_0041e670` |
| 0x0194 | `i32` | Second cost; zero in every record so far | C | added to the statistics with 0x190 |
| 0x0198 | `i32` | Sight, pixels (224–384) | D | |
| 0x01a0, 0x01a4 | `i32` | Weapon, index into `JW2_12.TRC` (19 = `Velocis hit`, 37 = `Stone.wpn`) | D | names match for every unit |
| 0x01b0, 0x01b4 | `i32` | Attack range, pixels (32 melee) | D | |
| 0x0188 | `i32` | Transport size (1 workers, 2 soldiers) | C | subtracted from a transport's space, `0x45f334` |
| 0x01c0 | `i32` | Automatic Cure priority, lowest first (50, 75, 100 for living targets) | C | `0x457730` reads `0x677408` |
| 0x01e8 | `i32` | Experience per level | C | `FUN_00458b2c` |
| 0x01ec | `u32` | Flags, copied to unit +0x58: 0x20 armed (an AI move order becomes an attack-move, `FUN_00417b70`; the unarmed Warlock lacks it), 0x40 worker (Insect 0x22f3; the AI's worker squad, `FUN_00421f30`). Skeleton, Soldier, RedElf: 0x2233 | C/D | The AI counts a type as army when 0x40 is clear and it has 0x20 or one of the spells 0x7242 (`FUN_0041c7e0`) |
| 0x01f0 | `u32` | Spells: bit *n* = JW2_11 record *n* (RedElf 0x2 Thunder bolt, Warlock 0x7000) | C | copied to unit +0xf0, `0x460108`; tested in `FUN_0046c3a5` |
| 0x01f4 | `u32` | Flags. 0x2 allows levels, 0x10 marks living targets for Cure and Demon kill points, 0x400 allows the Chief's morale bonus | C | `FUN_00458b2c`, `FUN_004578a9`, `0x4576d7` |
| 0x01f8 | `u32` | Flags; bit 0x1 = detector (sees invisible units over its sight); 0x2 = invisible from the start (unit flag 0x40); 0x20 = gains kill points from kills (Demon); 0x4 ManaSpread, 0x8 Chief, 0x10 Unicorn (D). The AI gives detectors and the Unicorn squads of their own that follow its attacks (`FUN_00421f30`) | C/D | `0x46832b`, `0x460118`, `FUN_004578a9` |
| 0x01fc, 0x0200 | `i32`, `i32[]` | Number and list of required buildings | D | Knight needs Blacksmith; Chief needs all six |
| 0x0240, 0x0244 | `i32`, `i32[]` | Workers: buildings they can build | D | Buildman: the 10 Primitive buildings |
| 0x0284, 0x0288 | `i32`, `i32[]` | Buildings: units they train | D | PowerHouse: Powerman, Giant |
| 0x02c8, 0x02cc | `i32`, `i32[]` | Buildings: upgrades they research (`Upgrade.upi` index) | D | LandIncreaser: 2–6 |
| 0x030c | `u8` | Hotkey letter | D | `B`uildman, `S`oldier, `K`night… |
| 0x030f, 0x0310 | `u8`, `u8[]` | Buildings: items they sell (`Item.itm` index) | D | Blacksmith: 9, 5, 6, 7 |
| 0x0330, 0x0334 | `i32` | Building footprint in 32-pixel cells (width, height) | D | Sanctuary 6 × 4 matches its 199 × 136 frame |
| 0x0350–0x035c | `i32[4]` | Additional bounds; meaning not confirmed | | |
| 0x0360 | `i32` | Actor collision rectangle left offset from its position; used by mode-4 projectiles | C | `FUN_0047afc0` |
| 0x0364 | `i32` | Actor collision rectangle top offset from its position; used by mode-4 projectiles | C | `FUN_0047afc0` |
| 0x0368 | `i32` | Actor collision rectangle width; used by mode-4 projectiles | C | `FUN_0047afc0` |
| 0x036c | `i32` | Actor collision rectangle height; used by mode-4 projectiles | C | `FUN_0047afc0` |
| 0x0370–0x037c | `i32[4]` | Attack rectangle (left, top, width, height from the position). With `JW2_12` 0x14c = 0, a weapon reaches a target whose own rectangle overlaps this one doubled (Kelpa −22, −17, 51, 40). | C | `FUN_00457ac3` |
| 0x0380–0x0388 | `i32` | Other bounds; meaning not confirmed | | |
| 0x038c–0x03c8 | `(i32, i32)[8]` | Muzzle offsets in pixels, clockwise from north | C | `0x47ac0c`, `0x47ac13`, `0x47ac1a` |
| 0x03cc + 0x200·(f−1) | `(i32, i32)[64]` | Walk step displacement in pixels for facing *f* = 1…8, one pair per walk frame | D | see [Movement](#movement) |
| 0x13cc | `i32` | Attack delay (Soldier 11, Buildman 19); `Level.lvt` row 0 reduces it by a % per level | C/D | `FUN_004594d2` |
| 0x13d0 | `i32` | Body time in ticks after the die animation: 320 for most ground units, 480 for Tyranosaurus and PicaTyrano, 0 for flyers, hovering Rhamphos/ManaSpread/BowMachine and Wizard (they vanish once fallen) | C | `0x460b10` → `0x461faa`, `0x45a2da` |
| 0x13d4 + 4·g | `i32[14]` | Length of the frame sequence of group *g* | D | matches every sequence |
| 0x140c + 0x100·g | `i32[64]` | Frame sequence of group *g*: frame (within the direction block) shown at each step | C | `0x459e79` |
| 0x2210 | `i32` | Total frame count | D | sum of 0x2214 |
| 0x2214 | `u32[14]` | Frame count per animation group | C | `FUN_004030e0` |
| 0x2248 + 0x20·g + 4·b | `i32` | First frame of direction block *b* = 1…5 in group *g* (entries 6–8 repeat the last) | C | `0x459e69` |
| 0x240c | `i32` | Facing offset into the direction tables (9 for most units, 0 for the non-rotating Revolver) | C | `0x459e53` |
| 0x2410, 0x2414 | `i32` | Unknown point (x, y), maybe the sprite centre (Rhamphos 53, 52; Blacksmith 72, 115) | | `FUN_0041cde0` |
| 0x2420 | `i32` | Attack sound chance: played 1 in *n* times | C | `FUN_004626c7` |
| 0x2424 | `u32[9]` | Sound count per sound group | C | `FUN_004030e0` |
| 0x2448, 0x244c, 0x2454, 0x2458 | `i32` | Building sounds in `JW2_05` (−1 means silent). Selection uses 0x244c during construction (20–22), then 0x2454 below 75% HP (22–25), otherwise 0x2448 (18 for SkyHouse alone). Destruction uses 0x2458 (26–28). | C | `0x462520`, `FUN_00462616` |
| 0x245c | `i32` | Frame of the work animation that plays the work sound | C | `FUN_004627e1` |
| 0x247c | `i32[]` | Attack steps that strike (damage or launch the projectile), ended by −1: Soldier 13 of 18, Chief 5 and 12 | C | `FUN_00457a94`, `FUN_00457920` |
| 0x249c | `i32[]` | Attack frames that play the attack sound, ended by −1 | C | `FUN_004626c7` |

Tyrano merged units cost 0 (`TwinVelocis`, `TwinRhamphos`, `Mutant`): they are made by merging two units, never
built. Primitive equipped forms (`Soldier (Fire Arrow)`, …) have their own records: a unit becomes one when it
equips a Blacksmith item.

### Frame header (32 bytes)

For this header, **C** marks offsets checked in original frames or placement measured in the game. **D** marks
behavior traced in the decompiled renderer.

| Offset | Field |
|---|---|
| 0x00 | `i32` width |
| 0x04 | `i32` height |
| 0x08 | `i32` x offset |
| 0x0c | `i32` y offset |
| 0x10 | `i32` x offset when drawn mirrored (`1 − width − x offset` in the checked frames, C) |
| 0x14 | `i32` y offset when drawn mirrored (equal to the normal y offset in the checked frames, C) |
| 0x18 | `i32` data size |
| 0x1c | `i32` zero |

The renderer adds the signed frame offsets to the unit's screen position to find the top-left. The mirrored draw
uses the second offset pair and writes each row from right to left (D, decompiled `Pw.exe` path from `0x45a63c`
to `0x464589`). In a 23 × 33 mirrored Buildman frame, the checked draw put the top-left at `(108, 491)` for a
unit at `(123, 508)` (C).

The installer stores an OpenRA centre anchor per frame (`Units.Sheet`): on each axis, the offset plus half the size
rounded down. At scale 1, `SpriteRenderable` subtracts the same whole-pixel half size to recover the original top-left
for odd and even frames. Fractional half sizes previously shifted odd-sized frames by a pixel and made
animations shake as their frame sizes changed.

### Frame data

Row by row, `height` rows. Each row is a `u16` byte length followed by codes:
- `00 n`: skip `n` transparent pixels;
- any other byte: one pixel with that palette index.

Every row decodes to exactly `width` pixels.

### Palette conventions

| Index | Use |
|---|---|
| 0 | Never drawn (transparency is a skip run) |
| 1 | Shadow (`255, 0, 255`); drawn translucent by the game |
| 245–254 | Player colour ramp (bright green in the files), the same for all four races (seen in game) |

The game draws to a 16-bit screen: each type's palette is converted once, index 1 halves the pixel under it, and
the others are copied (`FUN_0045ac5b`).

### Directions

Units face 8 ways, numbered 1–8 clockwise from north: N, NE, E, SE, S, SW, W, NW (screen y points down). A group
stores **5 direction blocks**, N, NE, E, SE, S; SW, W and NW draw SE, E and NE mirrored. The game looks up
`facing + record[0x240c]` in two tables in `Pw.exe`: the block number (`0x564444`) and a mirror flag (`0x56448c`).

| Facing | 1 N | 2 NE | 3 E | 4 SE | 5 S | 6 SW | 7 W | 8 NW |
|---|---|---|---|---|---|---|---|---|
| Block | 1 | 2 | 3 | 4 | 5 | 4 mirrored | 3 mirrored | 2 mirrored |

Block *b* of group *g* starts at frame `record[0x2248 + 0x20·g + 4·b]`. Blocks are usually equal (Soldier: 0, 12,
24, 36, 48), but not always: Buildman's carrying walk has 8 frames facing north and 16 in the other directions. A
converter must read the table, not divide by 5. Groups that are not directional (flyer deaths, building groups) have
a single block.

### Frame sequences

The frame shown at animation step *s* is

    group start + block start + record[0x140c + 0x100·g + 4·s]

for *s* below the sequence length `record[0x13d4 + 4·g]`. The sequence sets the timing: Soldier's stand repeats
each of its 12 frames twice (24 steps), and its attack holds frame 10 for three steps (18 steps for 16 frames).
OpenRA sequences need `Frames:` lists (or `Length` with repeats) built from these.

### Movement

Each facing has a list of (dx, dy) pixel steps, one per walk frame (`0x03cc + 0x200·(facing − 1)`). The walk speed
is in the data: Soldier moves 70 px per 12-frame cycle north (8, 6, 5, 5, 6, 8, …: faster on the stride), and (44, 44)
diagonally; Buildman moves 5 px per frame; Rhamphos 7. A diagonal step is the straight one divided by √2 with the
fraction dropped (8 → 5, 7 → 4, 6 → 4, 5 → 3), so most units walk 5 to 21% slower on diagonals; OpenPW's walk evenly.
Two units differ by direction: the Ranger walks 7.67 px per tick straight but 5.33 east, the Tyranos 8.25 east and
west but about 4.5 north and south.

### Animation groups

The four common groups are 0 **stand**, 1 **walk** (flying units: fly), 2 **attack**, 3 **die**. Units that only fly
have no stand group, and their death (6 frames) has no direction. Workers use more groups (`Buildman`):

| Group | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 |
|---|---|---|---|---|---|---|---|---|---|---|
| Buildman | stand | walk | attack | die | gather | walk carrying load A | walk carrying load B (fruit basket) | stand carrying A | stand carrying B | build |

Buildings: group 0 holds the construction stages and the finished building as the last frame (`Landincrease`: 4
frames). Group 11 is the working animation (`SkyHouse` 20, `Blacksmith` 21), and group 2 the attacking part of a
defence (`StoneTower` 1, `Bubble` 8).

## Sounds

Nine groups of standard `RIFF/WAVE` files, mono 16-bit at 11,025, 22,050 or 44,100 Hz, one after the other;
counts at `0x2424`. The game picks one at random from the group (`FUN_0046950d`).

In this section, **C** marks checks against original sound data or events recorded in the sound queue. **D** marks
playback routes traced in the decompiled executable.

| Group | Event | Trigger in `Pw.exe` | Evidence |
|---|---|---|---|
| 0 | Selection or a wild creature's hit reaction | `FUN_004624a3` handles selection. `FUN_00458278` handles hits on idle wild creatures (types 64 to 90) that do not fight back. The creature flees to a random spot within 64 px and has a 1-in-4 chance to roar. Selection and order acknowledgement each have a separate 1,000 ms cooldown. | C/D |
| 1 | Order acknowledgement, including a move order | `FUN_00462561` is called from about 20 order handlers. An ordinary Buildman move queued a group 1 clip. | C/D |
| 2 | Attack voice | `FUN_004626c7` matches an attack animation step against the list at `0x249c` up to the first `−1`. Values above 1 at `0x2420` give a 1-in-*n* chance. | C/D |
| 3, 6 | Unused in the checked code | No playback code reads the counts at `0x2430` and `0x243c`. Wizard has a group 3 sound in the data. | C/D |
| 4 | Death | `FUN_00462616` chooses a clip and uses positional playback via `0x4623b2`. | C/D |
| 5 | Work (gathering or building) | `FUN_004627e1` matches the step at `0x245c`. The berry paths call it from `0x45e5f9` (physical worker) and `0x45f60b` (Wizard). | C/D |
| 7 | Training completed for a local unit | `0x457375` calls `0x4625cf` with the newly trained unit. A Buildman trained at the Sanctuary queued a clip from his group 7. | C/D |
| 8 | Construction completed for a local worker | `0x45e436` and `0x45fbbd` call `FUN_00462680` with the builder. | C/D |

Buildings use [global sounds](trc.md#jw2_05trc-global-sounds) via the indices at `0x2448`–`0x2458`. Weapon sounds
are in [`JW2_12`](effect.md). The level-up sound is the clip in `JW2_11` effect 23, using the sound offset at
`0x834` (C). The natural level increment at `0x458b79` leads to effect 23 at `0x458c13`, with playback at
`0x478d21` (D). A PowerMan's first level gain queued this clip after a Hunt kill (C).

**Mod change** — `PwAttackVoice` requests the attack voice at the weapon attack callback. `GatherBerries` requests
the work voice when a worker reserves the bush and starts gathering.

Some units have group 2 clips that are never played, because their `0x249c` list starts with −1: Knight, Knight
(Spear of Justice), Soldier (Fire Arrow), Soldier (Venom Arrow), Velocis (4 clips; its step 7 comes after the −1),
TwinRhamphos and both RiseZombies (C, the data). The Knight's is a recording of its own, not a copy of any of its other
nine sounds (compared as 16-bit audio: best match 0.17 of 1); the Spear of Justice Knight's is the same recording at
about 40% of the volume. The Velocis's four are separate recordings too (best match 0.17). **Mod change:** OpenPW
plays them, as every unit's attack voice (`PwAttackVoice`).

## Confirmed by

- Ghidra: `FUN_004030e0` (record, palette, 14 frame groups with the size at `+0x18`, 9 sound groups).
- `research/tools/chr_probe.py`: `Landincrease` ends exactly after its frames.
- `research/tools/chr_preview.py`: contact sheets in `research/previews/chr/`. RGB order checked visually (BGR is
  wrong).
- `research/tools/chr_groupsheet.py`: one direction block per group; direction order checked visually on Tyranos.
- `research/tools/chr_sounds.py`: exports the WAVs. All 69 files with sounds (368 WAVs) end exactly after the
  last one.
- Ghidra `DecompileAtPw.java` and `research/tools/disasm.py` (capstone) for the frame selection at `0x459e40`,
  which has no regular function.
