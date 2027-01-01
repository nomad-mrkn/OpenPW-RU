# OPW-59. Weapon frames, Bubble and Alien3

We checked the [OPW-47s findings](opw47s-combat-parity.md) against the
installer, runtime configuration and test sources at `8beaa5c`. This review
uses the retained record descriptions. It adds no new original-game footage
or frame timings.

## Frames before flight

The [installer](../../OpenRA.Mods.Pw/AssetInstaller/Effects.cs) writes all
weapon frames to the sheet. Its weapon exporter starts flight at offset
`0x204` and reads counts at `0x208` and `0x20c`. The resulting
[sequences](../../mods/pw/sequences/weapons.yaml) use these zero-based
raw frame numbers, including all facings.

| Weapon | Frames outside the exported sequences | Flight | Impact |
| --- | --- | --- | --- |
| WizardFirebolt | 0–19 | 20–27 | 28–37 |
| RedBolt | 0–9 | 10–19 | 20–30 |
| WhiteBolt | 0–10 | 11–20 | 21–30 |
| AngelRing | 0–8 | 9–32 | 33–48 |
| CelberosFire | None | No sprite | 0–14 |

The four [Elf weapons](../../mods/pw/weapons/elf.yaml) use a launch delay
of three world ticks. [PwBullet](../../OpenRA.Mods.Pw/Projectiles/PwBullet.cs)
tracks that delay without selecting a separate cast animation.
[CelberosFire](../../mods/pw/weapons/demon.yaml) travels before impact.
The moving target test in [combat-test](../../mods/pw/maps/combat-test/test.lua)
checks damage timing and splash location. It does not sample drawn frames.
The prefix length alone cannot tell us whether to play these frames at the
shooter, along the path or at the destination. A comparison needs the effect
position and frame index from preparation through impact.

Spell records use a separate path. For `JW2_11`, `SpellSequences` reads the
cast, flight and effect tables at `0x230`, `0x430` and `0x630`. The
[spell tests](../../mods/pw/maps/spells-test/test.lua) check lengths and
frame duration, including Shield and Fall Out casts and three effect variants.
The four missing weapon prefixes do not establish a general gap in spell casts.

## Bubble

The Bubble projectile uses frames 0–2. Trapped units show
[`WithIdleOverlay@BUBBLED`](../../mods/pw/rules/defaults.yaml), which repeats
the 36-frame impact sequence starting at 3, at scale 0.25 and 80 ms per
frame. OPW-47s reports three groups of 12 and a runtime count of 12.
The [effect format](../formats/effect.md) documents the three-variant
rule for spells. Bubble is weapon 39. We need a trace of which 12 frames
the game selects for each victim and whether selection changes during a trap.

The [warhead](../../OpenRA.Mods.Pw/Warheads/SubtractArmorDamageWarhead.cs)
controls trap duration independently of the overlay. [elf-test](../../mods/pw/maps/elf-test/test.lua)
checks 50 original ticks against an unarmoured victim. The spell tests cover
armour, hidden targets and overlay image identity. None checks the order
of Bubble frames.

## Alien3

[Alien3Hit](../../mods/pw/weapons/wild.yaml) inherits `InstantHit` from
[`^Melee`](../../mods/pw/weapons/defaults.yaml). The attack has a 32-pixel
range and permits ground and air targets. The [actor](../../mods/pw/rules/wild.yaml)
waits eight world ticks before firing. Alien1 and Alien2 use `weapon-alien`
with eight directional flight frames and five impact frames. Alien3 uses
neither sequence.

[unit-ai-test](../../mods/pw/maps/unit-ai-test/test.lua) checks that Alien3
damages an adjacent airborne target. This establishes target eligibility.
The shared weapon record and the 32-pixel range do not establish whether
the original creates a projectile for Alien3. To settle that question,
record weapon creation, first damage and visible frames for a single
Alien3 attack in Primitive 08.
