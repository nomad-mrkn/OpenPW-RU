# OPW-60 combat and input

We reproduced three discrepancies in OpenPW on the Null platform. We used
the original rules documented below and did not run the original game.

## 5. Automatic Cure

The [passive routine at 0x457730](../game/rules.md#spells-jw2_11)
requires a wounded living ally. OpenPW checked the living flag during
the search but skipped it when reusing the player's last target.
In the [Elf test](../../mods/pw/maps/elf-test/test.lua) we switched
automatic Cure off, cast once on a BowMachine, waited for that cast to
end and switched automatic Cure back on. The machine kept receiving HP.
We now apply the same eligibility test to both paths. The manual cast
still works. After it ends, the machine keeps its HP and the wounded
worker receives healing. Actor ID still approximates slot order on ties.

## 6 and 7. Stationary contact

The [Kelpa weapon record](../game/demon.md) selects rectangle contact.
The [combat test](../../mods/pw/maps/combat-test/test.lua) places a
Powerman 64 pixels east of one holding Kelpa and 64 west of another.
Both fit the weapon's two-cell circle. Only the eastern one touches
the [CHR rectangle](OPW-59-guard.md#kelpa) with limits of 68 east and
60 west. Both took damage before the fix.

The stationary check required a stride trait and an approach-only
weapon. Kelpa has neither. We now check contact for mobile pairs with
known attack rectangles in the stationary scan and again before firing.
The western Powerman takes no damage and both Kelpas stay in place.
The engine's weapon circle can still exclude contacts beyond its radius.
We did not change building footprints, mobile acquisition or pursuit
limits. We lack matched original traces for those cases.

## 10. Drop stone

The [spell slot](OPW-59-items-input.md) and the Blue Elf's
[spell definition](../../mods/pw/rules/elf/units.yaml) assign D to
Drop stone. OpenPW's extra Guard binding consumed D even after the
Blue Elf learned the spell. We give the learned spell priority over
the default alternate binding when Guard has a primary key. A player
can still use G. Before unlocking the spell, D still issues Guard.
Low mana leaves the spell disabled without turning D back into Guard.
This resolves an OpenPW binding conflict. We did not trace the original
keyboard event handler.

## Checks

We ran both maps on EN seeds 1, 45 and 48 and RU seed 45 in a private
Release build. All four runs per map passed. EN and RU matched on seed 45.

| Map | Checks per run | World tick | Seed 45 sync hash |
| --- | ---: | ---: | ---: |
| combat-test | 501 | 1876 | 2089744246 |
| elf-test | 76 | 1496 | 181237468 |

The [UnitPositionCommands probe](../../tools/tests/UnitPositionCommands/Program.cs)
with `--spell-hotkeys` failed on D before the fix. All nine cases passed
on EN and RU, including the locked spell, learned spell, Guard on G and
insufficient mana. We used separate profiles under
`.runtime/OPW-60/combat`.
