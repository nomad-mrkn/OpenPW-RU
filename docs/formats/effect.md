# Weapon and spell effects (`JW2_12.TRC`, `JW2_11.TRC`)

`JW2_12` holds the weapons (`.wpn`, names cut to 12 characters: `Soldier arro`, `Fire-arrow.w`); `JW2_11` holds
the spells (`.maz`, `.ma`, `.m`). Both use one layout, read by `FUN_00413ae0` (weapons, table `0xe79bd8`) and
`FUN_00413de0` (spells, table `0xe9c798`), with 0xadc-byte records.

| Offset | Size | Content |
|---|---|---|
| 0x000 | 0xadc | Record: `u32` 100, artist path, name at 0x108, fields below |
| 0xadc | 0x400 | Palette (256 × RGB0), present only when the frame count is non-zero |
| | | Frames: one flat list of [`.chr` frames](chr.md#frame-header-32-bytes) |
| | | Sounds: `RIFF/WAVE` files, back to back, up to the end of the file |

Known record fields:

| Offset | Content |
|---|---|
| 0x148 | Own index: the number units use for their weapon ([chr.md](chr.md) 0x1a0; 37 = `Stone`) |
| 0x14c | Reach test at `0x457b43`. Zero selects the doubled attack rectangle. A nonzero value selects the range check. The launch table at `0x477bc4` selects the effect by weapon index. |
| 0x150 | Draw style: picks the effect's draw routine (C, `FUN_0047a8e0`); 2 for most, 0 for the fire and poison arrows and the trap |
| 0x154 | Target mask, one bit per target movement class (`.chr` 0x17c; C, `0x457c6d`): 1 ground, 2 buildings, 4 hovering units, 8 air. Melee and the egg thrower have 23 (no air), arrows 31, `PhonixFire` 8 (air only), the Trap 1 (ground units only), the Bubble 29 (no buildings) |
| 0x190 | Projectile mode. 2 tracks the target (`FUN_0047aee5`, `FUN_0047acd6`). 4 tests each step against eligible actors' collision rectangles (`.chr` 0x360–0x36c), keeps a 16-entry hit list and continues along the path (`FUN_0047afc0`, `0x4772f1`, `0x477377`). 0 flies to a fixed point (`FUN_0047acd6`) and applies any splash there (C). |
| 0x194 | Number of steps per original tick in the flight loop at `0x477347`. Each step advances two pixels along the major axis and zero or two along the other axis (vector table at `0x66b05c`). BowMachine uses 18 steps, Kelpa 4. |
| 0x1f8 | **Impact splash radius** in pixels; 0 = no impact splash. Loaded at `0x47713d` and applied by the area-damage routine `FUN_00457d4b` (C), which limits damage by distance and reduces it farther from the impact point. Buildings are tested by whether the impact point lies inside their bounds. Path-piercing mode-4 projectiles may still hit multiple actors with zero splash. Examples: fire arrow 40, egg and bomb 48, dragon fire 64 |
| 0x1fc | 1 = the flight frames are directional (arrows, bolts): 8 blocks of flight / 8 frames, clockwise. Most start at north (block k points at facing k: Skeleton arrows, Alien, AngelRing, Bow machine, fire and poison arrows, Pteras axe, Shoot sword sprit, Squadron, Wizard firebolt); `Soldier arrows` and `Rhamphos arrows` start one step clockwise (block k at facing k + 1). The installer tells them apart by the shape of blocks 0 and 2 (C, previews). 0 = tumbling (stones, eggs) (D) |
| 0x200 | Frame count |
| 0x204 | First flight frame (D; Redbolt 10) |
| 0x208 | Flight frame count (Redbolt 10; `Soldier arrows` 8) |
| 0x20c | Impact frame count, after the flight frames (Redbolt 11; `Fire-arrow` 8 + 10, `Stone` 8 + 8) |
| 0x210, 0x214, 0x218, 0x21c | **Blit modes**, not frame delays: the draw routine of each part, an index into the jump table at `0x66be64` called from `0x48e435` (C, `0x477e10`): 0x218 the flight frames, 0x21c the impact frames, 0x214 the lingering frames (flag 0x2), 0x210 (× 0x22c) the frames drawn in the player's colours (flag 0x80). Seen: 0 solid (stones, most arrows), 2 the Bubble, 4 glowing (fire, bolts), 6 the Giant's smoke (only its impact: the bomb in flight, frame 0, a dark ball of greys, is mode 0; the smoke uses the palette's reds as its density), 8 only the Noise wave: no colours, each pixel of the shape takes the screen pixel to its right (`0x48e261`), a see-through ripple; 9 the Trap and the Bow machine's and Skeleton's arrows. Weapon frames advance one per tick, in flight (`0x4773bc`, wrapping at 0x224, divided by 8 for directional art) and at the impact (`0x477563`, ending at 0x228) (C) |
| 0x224, 0x228 | Flight and impact frame counts as the update and draw code use them (C) |
| 0x220 | Lifetime in ticks for lingering effects (C, compared with a per-tick counter, `0x476eff`) |
| 0x830 | Sound count |
| 0x834 | Sound offset, −1 = none |

To choose a muzzle, take the vector between the two `.chr` collision rectangle centres
(`0x4579e1`, `0x459147`). Halve both absolute components, discarding remainders, until x < 160 and y < 120
(`0x40e350`). In `JW2_07` record 1, `Dir08.scr`, y ≥ 2x selects vertical, x > 2y selects horizontal and
other entries select a diagonal. Restore the signs for the quadrant. Coincident centres face north.
Add the `.chr` muzzle offset at `0x38c` for that direction to the attacker's position (`0x47ac00`).

See the [Mutant impact comparison](../re/opw45-mutant-impact.md) for a case where the choice of muzzle
changes splash damage. OpenPW still approximates the flight of tracking shots.

BowMachine (record 5) and Kelpa (record 31) share launch handler `0x477b4f` and update handler `0x477347`
(tables at `0x477bc4` and `0x47743c`). At launch, `0x47ac00` reads the muzzle offset and the target rectangle
centre. The first batch of steps runs that tick. At `0x47aeb8`, the first step that fails to reduce distance
ends flight and restores the preceding position. This can take one more tick after the shot reaches the target.

`KingDemon Fire` (record 32) has its own update handler (`0x477252`). Every tick the moving shot leaves
an object at its position (flag 0x400 set) that plays the flight frames once, two ticks each (0x224 frames, counted up
to twice that), then goes away (C). The shot moves and hits as mode 4, so the attack is a line of flames that sweeps
forward and burns what stands in its path; the flames left behind do no damage. Its record also holds 18-pixel
steps for the eight directions at 0x198–0x1d4 (D).

For the Devil observation below, **C** marks archive checks and recorded attack states. **D** marks the
decompiled handler.

The Devil's weapon (record 34) has `0x14c = 1` (C, checked against `JW2_12`). Its handler at `0x477a70` creates the
effect at the target and sets impact flag `0x80` at `0x477aad` (D, decompiled). This matches the initial impact-state
records seen in ordinary attacks on ground creatures in Demon mission 1 (C).

Melee hits (`Velocis hit`, `Chief hit`) have sounds but no frames. `R-zombie` and `R-skeleton` are records only.

## Spells

The same record in `JW2_11`, with different fields in use (D):

| Offset | Content |
|---|---|
| 0x14c | 1 = targets a place or unit and hits (Drop Stone, Meteo, Thunder bolt); 0 = self or buff |
| 0x150 | Target: 3 a unit, 1 a place, 2 an area, 0 the caster, 4 a fallen unit (D) |
| 0x158 | Hotkey (ASCII) |
| 0x15c | Research needed (`Upgrade.upi` index, −1 none: Fake 15, Meteor 18) (C, `FUN_0046c3a5`) |
| 0x160 | Level needed, counted from 0 (Thunder bolt 1, Mass temper 3) (C, same) |
| 0x1e0 | Health cost: the Demon spells' kill points (Stone curse 85, Quake 150) (C, `FUN_00478cd5`) |
| 0x1e4 | Mana cost (Fall out 80, Thunder bolt 40) (C, same) |
| 0x1e8 | HP effect: negative = damage (Drop Stone −200, Thunder bolt −80, Meteo −30 per hit), positive = heal (Cure +2 per tick) |
| 0x1ec | A count: Rise death's zombies (3) (D); Meteo's meteors (60) (C, `0x478e9f`) |
| 0x1f0 | Meteo: each meteor waits a random 1 to this many ticks (48) before it falls (C, `0x478eea`) |
| 0x1f4 | Duration in ticks (Mass temper 300, Noxious gas 144: `0x47937e`); Meteo: the spread, each meteor within half of it (160: ±80 px) of the place (C, `0x478f01`) |
| 0x1f8 | Radius in pixels (Quake 144, Suicide 160, Noxious gas 112) |
| 0x208 | Flight frames (Berry fly 16: the berries; Resurrect 16) |
| 0x20c | Effect frames, at the target |
| 0x210, 0x22c | 0x22c = 1: the effect frames are three variants of 0x210 frames each (Shield 3 × 13, Meteo 3 × 21, Cure 3 × 15) |
| 0x214, 0x218, 0x21c | Blit modes of the caster, flight and effect frames, as in weapons (C, `0x479f2d`, `0x47a0b3`, `0x47a165`): 0 solid, 4 glowing, 9 (Berry fly's flight). Not frame delays: every part of a spell advances one frame per tick, spells being updated once a game tick (C, `0x478131`, `0x478844`, `0x4788a6`, `0x478c9a`; `FUN_0047aaf0` from the game tick at `0x456aaa`) |
| 0x220, 0x224, 0x228 | Caster, flight and effect frame counts as the update and draw code use them (C) |
| 0x220 | Lifetime in ticks |
| 0x8b8, 0x8bc | Number and list of the effect frames that hit, one frame a tick (C, `0x4787e1`, `0x478c43`): Thunder bolt 4, Drop Stone 3, Meteo 6, Stone curse 4; Noxious gas all 21 (its frames loop for 0x1f4 ticks: a blow every tick); Quake frames 0-24 of its 31 |

A spell's frames are, in order: the caster's (the frame count less the flight and effect frames: the Wizard's glow
in its hands, 8 directions × 5 frames, in Berry fly and Elf Build; the ManaSpread's swirl in Meteo), the flight
frames, then the effect frames (D, from the previews: each part is one animation). Most of the art is light painted on
black, drawn with Screen blending in the mod; the berries, the dropped stone and the gas cloud are solid.

The records are reached through a run-time offset table (`0xe9c678`, record *n* at `0xe9c798 + n × 0xadc`).

## Confirmed by

- All 69 files in `JW2_11` and `JW2_12` end exactly after their last sound (`research/tools/effect_parse.py`).
- `research/tools/effect_preview.py`: arrows, stones, eggs and spells render with their own palettes.
