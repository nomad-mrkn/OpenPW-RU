# OPW-60 skirmish defense

## Native evidence

I compared the bytes at virtual addresses [0x458278, 0x458304) and
[0x41d490, 0x41df7b) in both Pw.exe builds. Both ranges match.

| Build | SHA-256 |
| --- | --- |
| EN | `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5` |
| RU | `15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8` |

At 0x4582d4 the damage handler passes the attacker (ESI) and victim
(EDI) to 0x41dde0. The checks at 0x41ddf8..0x41de20 accept victims
with the worker flag (+0x58 bit 0x40) or a building type (>= 0x60).
The handler passes the victim's owner and the attacking actor to 0x41de40.

The routine keeps four points per owner at 0xec2d50 + owner * 32.
It uses the attacker's coordinates at +0xb8 and +0xbc, updates a nearby
point (distance < 256 pixels), or uses a free slot. At 0x41d490 the AI
processes the points. When it finds no qualifying hostile within 256
pixels it clears the point and releases the defense squad (0x41d678).

## Port scope and checks

PwDefenseBotModule now filters damage through IsWorker and IsBuilding
and ranks nearby defenders from the attacker's position. The port keeps
the existing 14-cell search, six-unit limit, per-attacker cooldown and
preventive predator scan. The native 256-pixel point merge distance
does not establish a defender recruitment radius. Four persistent points,
squad strength comparisons and allied reinforcement remain outside this fix.

Before the change a guard on HoldFire left after damage to a fighter
(one failed check). In the final bot-modules-test the guard stays until
the same attacker hurts a worker. A second guard stands 13 cells from
the attacker and over 20 from the worker. Both approach the attacker.
An earlier probe placed the second guard beyond the map's eastern edge.
The corrected scenario keeps both guards within the playable bounds.
All 25 checks passed on EN seeds 1, 45, 48 and RU seed 45, including
the existing Velociraptor scenario. Seed 45 ended at tick 3575 with
sync hash 533267651 in both locales.
