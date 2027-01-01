# OPW-64b. Demon bot spell decisions

**No gameplay change.** On the ordinary attack path, the bot decides on
contact during an actor update. It queues an order before starting a weapon
animation. The earliest normal order pickup is the next actor update. The
128-tick player turn does not gate either step. The Warlock has neither
Stone curse nor Rise death.

## Inputs and method

I identified the EN and RU x86 Pw.exe builds with REA and checked the
[OPW-60 SHA-256 values](OPW-60-defense.md). I compared pefile memory images
at VA minus 0x400000 and decoded x86 with Capstone. Every interval below
is half-open and byte-identical in both images. Actor offsets use base
0x7fef08 plus the actor index in bytes.

| VA range | Control flow |
| --- | --- |
| 0x456a5f..0x456ab0, 0x417680..0x41769d, 0x419371..0x4193c5 | Increment T at 0x54ab90. Call 0x417680, which calls 0x4192a0. The staggered branch requires T divisible by 16, selects (T >> 4) & 7, checks owner type 1 and a zero exclusion field. Actor updates follow separately at 0x456a9b. |
| 0x460d91..0x460df3, 0x460ecc..0x460ee0 | The list walker calls the type handler at 0x460db1. Entries 54, 55 and 58 (Kelpa, Warlock and Devil) point to 0x45d230. |
| 0x45d230..0x45d319, 0x564cf0..0x564cf4, 0x45d89d..0x45d8b1 | Process pending orders first. Subject to actor status, decrement nonzero +0xf4 and clear +0x9c bit 0x10 on expiry. The T & 7 branch gates a separate check. Dispatch on low 24 bits of +0x60. State 4 calls 0x457920. |
| 0x457920..0x4579a3, 0x457ac3..0x457c40, 0x457cb4..0x457cc4 | With bit 0x10 clear, valid opponent and +0xf4 zero, contact returning carry clear selects 0x45796d. Carry set from the spell dispatcher bypasses the weapon preparation call at 0x457975 and animation reset at 0x45798c. |
| 0x479a2a..0x479ecc, 0x46c3a5..0x46c44c | Attack spell selection and resource checks, detailed below. |
| 0x418720..0x4187ce | With final argument zero, write 0x20000000 + spell ID at +0x84 and target index and XY at +0x88 through +0x90. |
| 0x461b37..0x461cb7, 0x564e70..0x564e74, 0x4602df..0x46036e | On the next visit 0x461bd0 can defer pickup, including for nonzero +0x10c or attack bit 0x10. On acceptance 0x461ca0 sets spell ID at +0x4c and state 0x64. Its handler checks 0x4794ac and 0x478cd5 before entering state 0x65 and resetting +0x64 on the successful path. Pickup does not imply immediate damage. |

## Dispatch and negative evidence

Both extracted JW2_09 editions give the same little-endian masks at
.chr +0x1f0. JW2_11 bytes +0x15c..+0x1e8 match per record. The fields
below are research, level, HP and mana at +0x15c, +0x160, +0x1e0 and
+0x1e4.

| Caster | Mask | ID and spell | Research | Level | HP | Mana |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| Kelpa | 0x0800 | 11 Stone curse | -1 | 1 | 85 | 0 |
| Warlock | 0x7000 | 12 Suicide | -1 | 0 | 1 | 0 |
| Warlock | 0x7000 | 13 Noxious gas | -1 | 0 | 120 | 0 |
| Warlock | 0x7000 | 14 Quake | -1 | 1 | 150 | 0 |
| Devil | 0x8000 | 15 Rise death | -1 | 0 | 100 | 0 |

Owner type must be 1, +0x0c bit 0x80000000 clear and the low spell
word nonzero. The chain tests 1, 2, 6, 9, 10, 11, 15, 0. Readiness
requires the bit at +0xe8, research if specified, sufficient level
(+0x54) and mana (+0x24), and HP (+0x18) strictly above cost. The
first two numeric comparisons increment the available value before
unsigned comparison. HP has no increment.

Stone curse requires caster type below 96 and takes +0x68 and that
opponent's XY. Rise death rejects max HP greater than current HP on
the caster. It passes EDI, EDX and EBX without reloading coordinates.
That does not establish the summon center.

A scan for direct rel32 calls and jumps found only 0x45796d targeting
0x479a2a. Neither 0x479d4a nor 0x479df4 has such an incoming reference
or a literal VA pointer in either mapped image. Both
follow returns and push 14 at 0x479dd8 and 0x479e7c. The readiness
chain skips both. This excludes Warlock spells on this path only.
An indirect caller or a separate order producer remains possible.

## Port boundary

This polling is the existing row 26 partial coverage: Stone curse and
Rise death are enabled on Easy and Medium since OPW-60/OPW-61.
PwSpellBotModule samples an aimed engagement every ScanInterval
(default 20 original ticks). It can miss contact or observe an attack
already in progress. Polling faster cannot substitute for suppressing
the weapon before preparation. A faithful change needs a pre-weapon
decision point shared by both attack paths and a trace correlating
contact, pending order, acceptance and weapon suppression with OpenRA
order latency. For Warlock, obtain a reachable producer of orders
12–14 with target selection or a native watchpoint trace on +0x84
for type 55. Keep the existing spell list and mark row 26 partial.

## Verification and rollback

Base 35f603c. The private engine copy initially lacked squad and
contact interfaces. Applying the repository patches in make.ps1 order
to that copy resolved the build errors. Debug win-x64 passed with 293
warnings and zero errors. The utility checked 100 maps with no error or
exception; the private content mounted 100 maps, leaving out the nine
engine-stock Battle and Test maps that the full gate covers (109 maps,
see OPW-64-parity.md). Private content needed the campaign manifest and a mounted
music directory for headless startup. Both profiles used an empty music
directory. The RU converter warned about chrome/campaign-select.yaml.
No generated files were committed.

Seed 45, Game.Platform=Null, separate converted EN and RU content.
Existing negative controls include a Kelpa at exactly 85 HP and a
wounded Devil attacking during the same window as a full-health Devil.
These checks cover the current port, not native frame parity.

| Map | Checks | EN and RU world tick | Sync hash |
| --- | ---: | ---: | ---: |
| spells-test | 376 | 1937 | 1093181476 |
| demon-test | 62 | 920 | 1606920469 |
| bot-modules-test | 30 | 3575 | -1757511395 |

Rollback consists of reverting this documentation commit. No engine,
bot, map or test change ships with it.
