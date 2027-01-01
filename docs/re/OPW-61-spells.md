# OPW-61 item 26. Demon attack spells

## Attack dispatch

We identified the same EN and RU x86 executables as in the
[OPW-60 investigation](OPW-60-botspells.md) with REA. We compared the
following half-open address ranges with pefile and read the instructions
with Capstone. The bytes match across both editions.

| Range | Observation |
| --- | --- |
| `0x457920..0x45799d` | On the attack path with flag 0x10 clear and field +0xf4 zero, the clear-carry result from the contact check branches to the dispatcher call at 0x45796d. A successful dispatch skips the ordinary attack. |
| `0x457cb4..0x457cc4` | The initial target check tests flag 4 at target +0xa0. |
| `0x457ac3..0x457c40` | The contact routine includes the ranged distance comparison at 0x457c2b. |
| `0x479a2a..0x479ecc` | After the owner, flag and spell checks, the dispatcher tests spell 11 at 0x479aab and 15 at 0x479abb. The branches use the current opponent for Stone curse and require full caster HP for Rise death. |
| `0x46c3a5..0x46c44c` | Readiness checks the spell bit, research and resources. It reads no encounter timestamp or previous cast timestamp. |

We removed the skirmish bot's generic encounter and recast delays for
these two spells. The bot still requires an active attack, a visible
opponent and spell readiness. Its periodic scan can miss a short attack.
We have not established the original frame of spell execution or a
Warlock dispatch path. We left the Warlock spell list unchanged.

## Private test

The old duel waited 300 original ticks before attacking, long enough
to hide the generic engagement delay. In `bot-modules-test` the casters
now attack at tick 2. The test checks both costs, zombie creation and
the wounded Devil at or before tick 70 (140 world ticks). Easy normally
waits 250 world ticks and Medium waits 150. The Elf delay check still
uses 120 original ticks on Easy and 70 in the private Medium variant.

We used the private OPW-60 bot map with the revised duel, separate from
concurrent defense and hunting changes. With the previous spell module
on Easy EN seed 45, only the Stone curse and Rise death checks failed.
After rebuilding the revised module, all 25 checks passed on both
difficulties for EN seeds 1, 45 and 48 and RU seed 45. Both editions
finished seed 45 at world tick 3575 with sync hash 202032881 on Easy
and -67519015 on Medium. These tests supply the casters directly.
They do not exercise production or a second cast.
