# OPW-65f. Campaign defense (row 17)

**Open.** The script computes a position, but I found no order that
consumes it. The existing alarm response uses a different array. No
gameplay or test changes on base 8e0b58441a4e.

## Inputs and checks

REA identified the English Pw.exe. SHA-256 for both local executables
matched [OPW-60](OPW-60-defense.md) (EN 11d67294, RU 15c94cd5).
I used pefile to compare mapped bytes and Capstone in x86 32-bit mode
to inspect branches. All eight half-open VA ranges matched.

| EN and RU range | Purpose |
| --- | --- |
| 0x4192a0–0x41940d | Campaign scheduler |
| 0x419690–0x419700 | Defense defaults |
| 0x41ad60–0x41ae40 | Tower arithmetic |
| 0x41d2f0–0x41d480 | Clearance scoring |
| 0x41d490–0x41e100 | Alarm scan, recruitment, damage filter and position search |
| 0x420820–0x420880 | Position search caller |
| 0x4219d9–0x421a20 | Guard movement |
| 0x458278–0x458304 | Damage notification |

The reference README describes trc and trc-ru as extracted game
archives. Each Jw2_16 contains 384 text files. Counting first tokens
gave 91 SET_DEFENSE_TOWER (3–50) and 91 SET_DEFENSE_POS (10–35)
in each locale. These include unused slots. Neither collection records
executed orders. The pe-ru directory contains extracted resources.

## Tower and position

Scanning executable PE sections for little-endian 32-bit addresses
gave identical operand locations in both builds. All ten references to
0xec2e50 are the default of 20 (instruction 0x4196c5) or script
updates (operands 0x41ad74 through 0x41ae2c). No direct placement or
targeting consumer surfaced. This scan cannot exclude indirect access.

The call at 0x420855 enters 0x41df80. It requires a nonzero player
entry at 0xebc410 + 4 × player, 0x12982cc equal to one and 0x1297a98
equal to zero. At 0x41dfcd the first index is
`max(0, floor(steps * DEFENSE_POS / 100) - 10)`. The loop tests ten
entries at 0x1296a90, without clamping its end to the step count.
0x41e034 calls the [spiral scorer](OPW-60-waypoint.md) with cap 80.
0x41e045 keeps the earlier winner on ties. A zero maximum skips both
stores, leaving the previous coordinates intact. Otherwise 0x41e078
and 0x41e08a store cell coordinates times 32 with a 48-byte player stride
(X at 0xec2bd0, Y at 0xec2bd4). The only additional literal hit for
either base was 0x4196b9 in initialization.

## Alarm dispatch

* 0x4582d4 calls 0x41dde0 for damage. Worker flag 0x40 at +0x58 or
  type at least 0x60 qualifies the victim. 0x41de40 uses the victim
  owner and attacker XY (+0xb8/+0xbc). It looks for a point strictly
  within 256 pixels before trying a free slot at 0x41df03.
* 0x419353 and 0x4193e8 call 0x41d490 after the attack decision.
  0x41d4ee passes each occupied slot of four at 0xec2d50 + 32 × owner
  to 0x41d510. Threats at exactly 256 pixels count (0x41d63c).
  Strength sums +0x18, +0x1c and +0x20. Zero clears the point
  (0x41d685). Matching strength skips recruitment (0x41d798).
* Normal recruitment uses states 3–5 and aims for twice the threat
  (0x41d920). The fallback at 0x41dc47 requires accumulated strength
  **zero** and a valid squad index. Even one point of strength blocks
  this path. It scans own types below 0x60 and requires source squad
  state 2 (0x41dcb8). 0x41dd5f updates accumulated strength and
  0x41dda7 tests twice the threat. State 18 moves guards only beyond
  128 pixels (0x4219f5).

## Port and remaining evidence

In OpenRA.Mods.Pw/Traits/BotModules/PwCampaignBotModule.cs,
Wanted counts enemy towers for siege production. Build has no
DEFENSE_TOWER or DEFENSE_POS rule. IBotTick.BotTick calls
RespondToAlarms. In PwCampaignDefense.cs, RespondToAttack and
RespondToAlarms already implement the point origin, slot handling,
distance boundaries and strength thresholds. They approximate threats
with enemy mobile actors and recruit idle home defenders, excluding
hunters and attack squads. No equivalent state-2 pool is established.

To close row 17, capture reads of the player tower value and stored XY
through a construction or target order. Vary one setting at a time on
the same route and record builder, type, target and cell. For fallback,
record source squad membership, job and issued orders with no regular
guards, then repeat with one weak guard. This distinguishes eligible
reserves from workers or hunters that must retain their assignments.

Existing mods/pw/maps/campaign-ai-test/test.lua checks enemy tower
counts, friendly damage, fighter damage, diagonal threat inclusion and
hunter retention. This analysis-only run did not build, check YAML or
run seed 45. There is no new tick or sync hash. Roll back by reverting
this documentation commit.
