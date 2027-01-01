# OPW-64c. House contact, acquisition and pursuit

## Inputs

REA identified the English x86 PE. I checked both Pw.exe SHA-256 values
against [OPW-60](OPW-60-defense.md#native-evidence) and compared mapped
bytes with pefile and Capstone. These half-open VA ranges match in EN and RU.

- Contact and attack result: [0x457920, 0x457995), [0x457ac3, 0x457bf7), [0x457c35, 0x457cae).
- Search: [0x458c53, 0x458ddf), [0x459510, 0x459527), [0x459591, 0x4595a5).
- Movement and dispatch: [0x45c10f, 0x45c1dd), [0x45d310, 0x45d318),
  [0x45d600, 0x45d670), [0x45d7c8, 0x45d94e), [0x564ce0, 0x564cf8), [0x564ef0, 0x564f08).

Both extracted Jw2_09 editions agree on the following fields. Both
Jw2_12 editions give weapons 31 and 26 zero reach at +0x14c and
masks 23 and 31 respectively at +0x154.

| CHR | Search +0x19c | Weapon +0x1a0 | Left, top, width, height +0x370 |
| --- | ---: | ---: | --- |
| Kelpa | 224 | 31 | −22, −17, 51, 40 |
| Tyranos | 352 | 26 | −44, −57, 90, 93 |
| House | 256 | 0 | −5, −5, 74, 44 |

## Contact

House has movement class 1 at +0x17c. Both masks allow bit 1
at 0x457c6d. The extra terrain check at 0x457c76 applies only to class 2.
After eligibility checks, 0x457b43 selects the attacker's reach branch.
The zero branch doubles the attacker's offsets and dimensions, adds the
victim's own CHR rectangle once at 0x457ba4, and rejects strict gaps
on either axis. There is no building-specific point test here.

Using the [House corner](OPW-56-hidden-and-melee.md#direct-melee-orders)
as origin, Kelpa's center must be in [−63, 113] × [−51, 73] pixels.
The doubled Kelpa extends from −44 to 58 horizontally and −34 to 46
vertically. House spans [−5, 69] × [−5, 39]. At (−48, −48) and
(112, 16) Kelpa can hit. At (16, 80) there is a seven-pixel gap.

Explicit Hold now checks known building bounds during stationary
selection and again at attack time for rectangle-only melee. House is
the only building in reach.yaml. Direct building orders keep footprint
routing. Mobile tie scoring remains restricted to mobile actors.

## Mobile search and pursuit

The idle scan at 0x45d600 and pursuit rescan at 0x45d7d5 call
0x458c53. It reads current positions (+0xb8/+0xbc) at 0x458cc2,
with no velocity term. For absolute pixel deltas let a be the larger
and q the smaller divided by four, rounded down. At 0x458ce5 the
unsigned branch excludes a + q above CHR +0x19c. Equality passes.
Only then does 0x458ceb form a + 2q for [ranking](OPW-63-melee.md).
For example, (192, 128) passes Kelpa's 224 limit with score 256.
(193, 128) fails at 225. Neither implies contact.

The dispatcher at 0x45d310 selects state 3 at 0x564cec. At 0x45d7c8
contact with the stored target enters state 4. Otherwise the rescan
can replace it unless its numeric priority is strictly smaller than
the candidate's (0x45d806). A contacting candidate enters state 4.
A different valid candidate with a gap replaces the destination.
With no replacement, 0x45d893 advances movement. When 0x45c10f
returns zero, 0x45d87d retests the stored target. Contact starts
attack, a gap (carry set, EAX zero) refreshes the destination from
the live target, and invalidity branches to 0x461ad0. The comparison
against 32 at 0x45c1b7 uses saved destination coordinates on a
movement step that would increase distance. It does not measure a
leash to the live victim. State 4 result 4 dispatches to 0x45d901,
where a valid gap can restart pursuit unless flag 8 is set.

No acquisition or pursuit change. The scan precedes contact in Pw.exe,
so enlarging a circle alone would still get competing targets wrong.
A port needs the native order-to-state mapping for Guard and explicit
attack, flag 8 provenance, and traces of target replacement, loss of
visibility and failed paths across the radius. No fixed disengagement
distance follows from these branches. This is static evidence only.

## Checks and rollback

I copied the engine privately and applied the missing existing patches.
Debug built with 317 warnings and zero errors. Utility pw --check-yaml
exited 0 across 109 maps. The private Null runs used converted EN
content and EN/RU UI locales under .runtime/OPW-64c, seed 45.

| Map | Checks | World tick in both locales | Sync hash in both locales |
| --- | ---: | ---: | ---: |
| combat-test | 514 | 1876 | 1744328826 |
| unit-ai-test | 158 | 4360 | −446195350 |

The baseline failed both new combat checks. With contact enabled,
Tyranos at (45,74) could attack row 30's House. Moving the ranking
pair interfered with a Powerman test. Instead I moved the row 30 pair
together to anchor (80,82), preserving its offsets, timing, damage and
travel assertions. The unit AI case independently checks both sides
of contact and that Kelpa stays put.

Revert this commit and rebuild to restore prior Hold behavior and maps.
No engine patch or asset changes are required.
