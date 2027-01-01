# OPW-60 Demon spells in skirmish

## Native attack dispatcher

I compared the EN and RU executables identified in [defense](OPW-60-defense.md).
The byte ranges [0x457900, 0x45799d), [0x479a2a, 0x479ecc) and
[0x46c3a5, 0x46c450) match. The attack routine calls 0x479a2a at
0x45796d before continuing with a regular attack. The dispatcher tests
the owner type for 1, excludes actors with flag 0x80000000 at +0x0c,
then checks the low 16 spell bits. It calls the readiness routine
0x46c3a5 with IDs 1, 2, 6, 9, 10, 11, 15 and 0, in that order.

* For Stone curse (11), 0x479d0f loads the current opponent from
  caster +0x68. It passes that actor and its coordinates to 0x418720.
* For Rise death (15), 0x479e9b compares the caster's maximum HP
  (+0x10) with current HP (+0x18) and skips the cast if maximum
  exceeds current. Both reads use ESI. The opponent's HP plays no part.
  See [the Power field identification](opw32_full_release_cheats.md).
* The dispatcher skips Warlock records 12, 13 and 14. Two nearby blocks
  at 0x479d4a and 0x479df4 contain a push of 14. I found no direct call
  to either start or branch to them in the readiness chain. This leaves
  other entry paths unresolved. Both bot levels keep these spells disabled.

## Port and verification

Easy and Medium now allow Stone curse and Rise death. Both require an
active attack and a visible enemy. The melee engagement interface also
tracks the Devil's ranged attack. The Kelpa applies the ordinary spell
mask to its current target. A Devil at full HP summons around itself,
as in the existing Raise implementation. The port retains bot scan,
engagement and cooldown settings. The evidence does not establish identical
cast timing, the original ground order point or other AI spell paths.

The Easy bot test gives a Kelpa one level, orders it and two Devils to
attack wounded opponents, and checks Stone curse cost, Rise death cost
and spawned zombies. A Devil missing 80 HP must retain its HP during
the same attack window. The scenario uses the shared skirmish module
on an Elf player and supplies the casters directly. It does not exercise
Demon production.

The private Release build passed all 25 bot-modules-test checks on EN
seeds 1, 45 and 48 and RU seed 45. Both locales ended seed 45 on tick
3575 with sync hash 533267651.

## Medium control

In a private copy of the same map, I changed only BotSpellRaider and
BotDefenceRaider to Medium. The three Demon checks and all guard checks
passed on EN seeds 1, 45, 48 and RU seed 45. The existing Easy Elf
delay check failed in all four runs. It samples at Later(120), or 240
engine ticks, after Medium's 150-tick engagement delay. Moving that
single assertion to Later(70), or 140 ticks, gave 25/25 checks on each
run. The final hashes stayed identical to the first Medium run for each
seed. EN and RU seed 45 ended at tick 3575 with hash -842220369.
The shipped test map retains Easy and its original delay assertion.
