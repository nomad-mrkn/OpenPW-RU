# OPW-60 #27. Weapon casts

I checked the x86 Pw.exe (SHA-256
`11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`)
against the extracted JW2_12 records. Only five weapons have a positive
32-bit cast length at +0x220. Read that many little-endian frame indices
at +0x230, one per 80 ms original tick. All five use blit mode 4 at +0x214.

| Weapon ID | Weapon | Cast indices | Original ticks |
| --- | --- | --- | ---: |
| 9 | WizardFirebolt | 0, 2, 4, 6, 8, 10, 12, 14, 16, 18 | 10 |
| 10 | RedBolt | 0 through 9 | 10 |
| 11 | WhiteBolt | 0 through 10 | 11 |
| 16 | AngelRing | 0 through 8 | 9 |
| 31 | CelberosFire | 0 through 14 | 15 |

## Attack and effect timing

At 0x457975 the attack routine calls 0x457a65, which calls 0x477880
before the attack animation resets at 0x45798c. Projectile launch follows
via 0x457a02 and 0x477927. The cast allocator checks +0x220 at 0x4778a1,
sets effect type 2 and counter zero, then tests +0xabc at 0x4778e1.
All five records have zero there. The effect copies the attacker's XY
at +0xb8/+0xbc once. WithPwWeaponCast captures that position in
PreparingAttack before the delayed strike.

The actor update at 0x456a9b precedes the effect update at 0x456aaa
and drawing at 0x456ac9. For these weapons the dispatch at 0x476f14
selects 0x476ef2, advancing the counter and removing the effect when
it reaches +0x220. The draw path at 0x477f04 reads +0x230 by counter.
PwSpriteEffect advances once on creation so the first visible table
index is 1. WizardFirebolt therefore starts on sprite 2.

CelberosFire has 15 prefix sprites at +0x204 and zero flight and impact
counts at +0x208/+0x20c. Both playback lengths at +0x224/+0x228 are
zero too. Its projectile still moves via 0x477347. Only the cast uses
the sprites. The installer skips the generic impact fallback for cast
art, and Kelpa retains the projectile and damage warhead.

## Verification

In a private copy of combat-test I placed the five attackers beside
hostile PowerMen and traced PwSpriteEffect creation and removal over
100 engine ticks (seed 45). Each first cast began at index 1 and ended
at its initial position. Creation/removal ticks in table order were
11/29, 11/29, 11/31, 13/29 and 10/38. Each lifetime equals twice
the remaining original ticks. This headless check excludes pixel output.

We enabled maximum blending for mode 4. The permanent
[unit AI test](../../mods/pw/maps/unit-ai-test/test.lua) checks all
five initial cast frames and their duration after removing the attackers.
The negative control failed five checks. The combined build passed all
156 checks on EN and RU seed 45. The EN build also passed combat-test
(501 checks), elf-test (76) and demon-test (62).
