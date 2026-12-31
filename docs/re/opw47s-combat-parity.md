# OPW-47s combat parity: damage, armour, warheads and projectiles

Offline lane (`OPW-47s`) closing static/headless combat parity for
`unit.combat_damage_and_armor` and `unit.ranged_weapons_and_projectiles`. Inputs:
OPW-47i DB (`weapons.json`, `types.json`, `upgrades.json`, `levels.json`, `items.json`,
`diff.json`), OPW-47j `.chr`/weapon records (`melee-contact.json`, `strike-frames.csv`,
`jw2_12-hit-sections.csv`, `stats.json`), raw `Jw2_12` members (EN and RU are
byte-identical) and raw `Jw2_09` type records. No game launch or desktop input was
used; originals stayed read-only. Full hashes, mapping tables and test receipts are
in `.runtime/OPW-47k-lane-combat/receipt.json`, verified by
`.runtime/OPW-47k-lane-combat/verify_receipt.py`.

## Damage and armour

`SubtractArmorDamageWarhead` computes `max(1, floor((weapon damage + level/upgrade
attack) * firepower modifiers) - floor((armour + level/upgrade armour) * armour
modifiers))` (`Pw.exe 0x457cc4`, `docs/game/rules.md`). Candidate weapons carry the
unit's base attack (plus the item attack for the three equipped Soldier/Knight
forms: +15 each) and `PwArmor` carries the base armour (plus the Shield of Peace's
+7 item armour for `primitive-powerman-shield-of-peace`, effective 10). All 119
real type records (118 with candidate actors; `wild-alien4` has no rules and no
weapon) match HP, armour, attack, reload, range and level gains against 47i/47j.
Upgrade attack/armour/range bonuses and `Level.lvt` rows 0-2 match all 64 upgrade
records and 170 level tables (two documented mod data fixes remain in
`docs/game/elf.md` and `docs/game/tyrano.md`).

Morale is `FirepowerMultiplier@MORALE 150`, applied before armour and truncated
(`30 + 15 - 40 = 5`, `35 + 17 - 40 = 12`). Shield is `PwShield`'s pool: the hit
that empties it is absorbed too (`Pw.exe FUN_00457d4b`). The original's separate
armour percentage under unit flags `0xc00` (`docs/game/rules.md:115,235`) has no
recorded value; it remains an explicit unknown.

Level attack/armour shares, range bonus and delay reduction are exact:

- Range bonuses now add whole original pixels to `Weapon.Range` (`PwArmament` /
  `PwOrderedArmament.MaxRange`), instead of encoding a lossy integer percentage.
  A level 9 Soldier reaches 416 px (13 cells) and not 448 px (14 cells).
- Attack delay reduction uses the original-tick delay (`AttackDelay / 2`), rounds
  the reduction down in original ticks, and rounds the percentage modifier up so
  Armament's integer percentage reproduces the shortened world-tick reload. A
  level 9 Powerman (22-tick delay, 100% reduction) hits every 8 original ticks.

## Weapons (all 45 `Jw2_12` records)

Every real record 0-44 is mapped to its concrete candidate weapons; record 36
(`R-skeleton`) is a record-only entry with no unit user and stays unmapped, as
`docs/formats/effect.md` states. Each mapping checks: name/image, own index,
reach test, draw style, target mask at weapon and damage-warhead level, projectile
mode, steps/speed/pixel-step flag, splash radius and linear falloff, flight/impact
frames and directional blocks in `sequences/weapons.yaml`, blit/glow/ripple
mapping, sounds, FireDelay (`2 x .chr 0x247c`), ReloadDelay (`2 x (0x13cc +
group-2 length - burst gap)`), burst gap, and the Devil/Kelpa/BowMachine special
handlers. `PwBullet` implements mode 0 fixed endpoint, mode 2 tracking, mode 4
16-entry path piercing, and the 2-pixel step accumulator; `PwLightningBolt` hits
at once for Red Eye (record 30 has no flight frames or steps).

[OPW-56](OPW-56-hidden-and-melee.md) subsequently measured the delay from attack state entry
to the first damage. For the base Buildman and Powerman, add two world ticks to the static
`2 × 0x247c` mapping above. Their FireDelay values are now 16 and 10. This exception does
not apply to Shield of Peace.

Fixed mismatches:

| File | Fix | Source |
|---|---|---|
| `mods/pw/weapons/elf.yaml` | `BubbleShot` `PixelSteps: true`, `Speed: 640` (20 steps/tick) and damage-warhead `InvalidTargets: Structure, Bubbled` | `Jw2_12[39] +0x194=20`, `+0x154=29` |
| `mods/pw/weapons/wild.yaml` | `DilophosaurusSpit` `PixelSteps: true`, `Speed: 576` (18 steps/tick) | `Jw2_12[20] +0x194=18` |
| `mods/pw/weapons/wild.yaml` | `^PlantSpore` `PixelSteps: true`, `LaunchDelay: 1`, `Speed: 640` (20 steps/tick) | `Jw2_12[40] +0x194=20`, matches `AscomoidShot` |
| `mods/pw/weapons/wild.yaml` | `^AlienShot` `Mode: 0` (fixed endpoint) | `Jw2_12[42] +0x190=0` |
| `mods/pw/weapons/wild.yaml` | `Alien1Shot` `ReloadDelay: 32` (16 + 0 group-2 length) | `Jw2_09[83] +0x13cc=16`, `+0x13dc=0` |
| `mods/pw/weapons/wild.yaml` | `Alien3Hit` range `1c0` (32 px), `ValidTargets: Ground, Air` at weapon and warhead | `Jw2_09[85] +0x1b0=32`, `Jw2_12[42] +0x154=31` |
| `mods/pw/weapons/wild.yaml` | `TriceratopsBite`, `CeratosaurusBite`, `PachycephalosaurusBite`, `VelociraptorBite` report `weapon-buildman-hit-0.wav` | those types use weapon 0 (`BuildMan Hit`), `Jw2_12[0]` |
| `mods/pw/weapons/demon.yaml` | `ImpHit` report `weapon-buildman-hit-0.wav` | `Jw2_09[61] +0x1a0=0` |
| `mods/pw/weapons/primitive.yaml` | `TrapSnap` and its damage warhead `InvalidTargets: Structure, Hover` | `Jw2_12[38] +0x154=1` (ground units only) |
| `mods/pw/rules/demon/units.yaml` | `demon-risezombie2` `FireDelay: 8` (was 9) | `Jw2_09[60] +0x247c=4`, x2 |
| `OpenRA.Mods.Pw/Traits/PwLevels.cs`, `Upgrades.cs`, `Traits/Attack/PwArmament.cs`, `PwDevilArmament.cs` | exact level/upgrade range and exact original-tick delay reduction | `Level.lvt` rows 0-1, `Jw2_09 +0x13cc` |
| `mods/pw/rules/{primitive,elf,tyrano,demon}/units.yaml` | range-bonus ranged units use `PwArmament` | keeps exact range bonuses |
| `mods/pw/rules/{primitive,elf,demon}/upgrades.yaml` | detection upgrades carry their `Units` (StoneTower, Bubble, Volcano) | `Jw2_10/Upgrade.upi[44,12,32] +0x88` |

Documented intentional mappings kept: `ShootSword` range `6c31` (includes 192 px,
stops short of 193 px; boundary encoding), `Apocalypse` `InstantHit` (Devil
handler creates the effect at the target, `docs/formats/effect.md`),
`SquadronShot` no impact effect (`docs/history/plan.md:477`), and `RedEye`
`PwLightningBolt` (instant record with no flight frames; bolt art is the mod's).

## Tests and named check

New headless map `mods/pw/maps/combat-parity-test` (56 checks) covers exact
damage/armour floor, morale, level attack and delay, exact 13/14-cell range,
tracking arrow, path-piercing sword, Red Eye lightning and splash falloff on air
and ground, shield soak, Trap target mask, and the Devil axial/diagonal/outside
comparator with 41-original-tick impact spacing. Existing maps `combat-test`,
`primitive-test`, `elf-test`, `demon-test`, `tyrano-test`, `timing-test`,
`wildlife-test`, `crowd-test` and the full headless suite were re-run after the
fixes.

```bash
python run_tests.py --no-build --no-check --only combat-parity-test
python .runtime/OPW-47k-lane-combat/verify_receipt.py
```

The verifier re-reads 47i/47j, raw `Jw2_12`, candidate YAML and sequences,
re-derives all 45 weapon rows and the 119-type damage/armour table, checks hashes
and rejects tampered receipts or inputs. It prints `OPW47-COMBAT PARITY PASS`.

## Explicit residuals and unknowns

1. OPW-39 live attack timing/attribution stays open: 5/73 stationary timings
   matched (17 early, 51 late), moving targets and attribution unverified; this
   offline lane did not launch the game or re-measure live timing. Candidate
   `LaunchDelay`, `Glow` and `FlightOffset` values are tuning, not record fields.
2. Original armour percentage under shield flags `0xc00` (`docs/game/rules.md`)
   has no traced value; candidate `PwShield` absorbs via its pool and
   `PwArmorMultiplier` is unused (default 100).
3. Blit modes 2 (Bubble) and 9 (Trap, BowMachine and Skeleton arrows) are named in
   `docs/formats/effect.md` without draw-routine semantics; candidate applies
   mode 0/4/6/8 mappings and treats 2/9 as default (Bubble impact scale 0.25 is
   documented in `docs/game/elf.md`).
4. Runtime frame counts `0x224/0x228` differ from `0x208/0x20c` for records 7
   PhantomFire (23/12), 14 DragonFire (40/21; candidate every-other-frame 20),
   38 Trap (4/7), 39 Bubble (36/12, variants=1, part=12) and 43 fire-arrow (10/9).
   Candidate sequences follow `0x208/0x20c` (DragonFire every other frame); the
   original display use of the runtime counts is unresolved.
5. Bubble impact has three 12-frame variants (`0x22c=1`, `0x210=12`,
   `0x228=12`); variant selection is untraced and the candidate plays all 36
   frames. Pre-flight/lingering frames (`0x204 > 0`) for records 9 Wizard
   firebolt (0-19), 10 Redbolt (0-9), 11 Whitebolt (0-10), 16 AngelRing (0-8) and
   31 CelberosFire (0-14) are not played as a separate lingering part; Celberos
   uses all 15 frames as its impact effect.
6. `Alien3Hit` maps record 42 to an instant melee blow (range 32, mask 31) per
   `docs/game/wild.md`; record 42's flight/impact art is not drawn and the exact
   original range-32 alien handler is untraced.
7. Kelpa uses `PwCenterArmament` range `2c0` as the documented approximation of
   its doubled attack rectangle (`docs/game/demon.md`); direct rectangle reach is
   the 47l melee lane's scope. The BowMachine morale exclusion is the documented
   known difference (`docs/game/rules.md`). Poison's original stun mechanism is
   untraced; the mod uses 10 original ticks. Tracking-shot flight remains an
   approximation (`docs/formats/effect.md`).
