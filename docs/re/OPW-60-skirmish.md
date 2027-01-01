# OPW-60 skirmish AI, items 19–26

I checked the original RU `Jw2_14/Ai_00.txt` (SHA-256
`a4719fbb08c43cac0be936b62786a1d6c0df3d3edcd27ebd9815000e02c33caa`)
and `Pw.exe` (`11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`).
REA confirmed the active x86 PE and hash. Its byte reader returned
`provider_unavailable`, so I used the local PE bytes and Capstone for
the static observations below. Addresses are virtual addresses. I ran
headless tests on the mod only.

## 19. Expansion

The command table starts at 0x5477f8 with eight bytes per entry.
The dispatcher at 0x41986f subtracts one before indexing 0x41b67d.
Command 8, `SET_NEW_BASE_BERY`, stores its argument at
0xeb9450 + 4 × player (0x419be0). The initializer at 0x419499
already writes 10. A search for the literal address in the PE code
section found ten references, all in initialization or SET/ADD/SUB
handlers through 0x419c65. An indirect reader remains possible.
The script gives no basis for converting 10 into a delay or replacing
Medium's existing expansion rule.

## 20–21. Production and attack count

I read the signed 32-bit rows at 0x5476f4, 0x547734 and 0x547794 with
strides of 4, 6 and 4 entries, stopping at -1. Unit names follow
`tools/test_campaign_ai.py`. Each number applies to each listed type.

| Race | Base (10) | Middle (5) | High (5) |
| --- | --- | --- | --- |
| Primitive | Powerman, Soldier | Giant, Knight, Squadron, BowMachine | Flattop, Chief |
| Elf | RedElf, Ranger | WhiteElf, BlueElf, Unicorn, ManaSpread | Dragon, Phoenix, AngelElf |
| Tyrano | Masos, Velocis, Dilophos | TwinVelocis, Rhamphos, Trices, Pteras, EggThrower | Mutant, Tyranos |
| Demon | Skeleton, MudMan, Kelpa | DarkBat, Warlock, KingDemon | Gargoyle, Devil |

The base loop at 0x419dde–0x419e0d writes each slot's request into
0xeb9970. At 0x41ec07–0x41ec56 the production routine adds the extra
request at 0xebaeb0 and compares against ownership plus production
in progress (0x41f870). Permanent caps would lose that extra demand.

The successful squad allocation path increments 0xebc470 at
0x421d24–0x421d45. A failed allocation (-1) skips the increment.
At 0x41b1b8–0x41b1dc, `GO_IF_OVER_ATTCNT ATT3 1` takes the jump at
**one or more** after the earlier START branch no longer applies.
ATT3 clears the three tier requests and attack counter requirement.
Both ADD handlers (0x41a57e region and 0x41a7e2) compare against
0xebc490, the prior script pass's count (0x419808–0x41980f).
An unchanged count skips the +10 steps toward 300. I kept the existing
weighted production because OpenRA lacks the equivalent success event
and the original attack strength gates. Counting scans or all squad
types would also count defensive activity.

## 23. Hunting

The dispatch tables at 0x421efe and 0x421f1a map states 3 and 4 to
0x421e42 and state 5 to 0x421e62. Each adds the unit fields at
+0x18, +0x1c and +0x20. At 0x4221f2–0x422237 a recruit can enter state
5 while `floor(100 * hunterStrength / (homeStrength + 1)) < SET_HUNT`.
The test precedes assignment. The game also requires a target flag
(0x41d200–0x41d2c7, neutral slot 8, type below 96) and type flag 2.

Both bot levels now use 70, the campaign strength estimate, and a
one-time decision per recruit at home. They retain existing assignments
between scans. With two Knights, the first hunts and the second stays.
The mod still approximates home membership with its 14-cell radius,
uses PwHunter eligibility and neutral prey, and can reconsider returning
units. The original roster and timing remain open.

The bot records its decision only when prey exists. In ai-parity-test
a Knight waits at home for two scans before a Galimimus appears at
original tick 110. The earlier code marked the Knight as assigned
during the first empty scan. The new check was the sole failure in
the EN seed 45 control. After the fix, all 15 checks passed on EN
seeds 1 and 45 and RU seed 48. Bot-modules-test passed 25 checks on
EN seed 45, including the two-Knight quota. Private logs are under
`.runtime/OPW-60/skirmish/lateRed` and `lateGreen`.

## 25. Detector demand

At 0x41ca80 the original ranks enemy main buildings (96/112/128/144),
other buildings and units by adding 0, 100000 or 200000 to the distance
from 0x418bf0 (0x459510). The first lowest score wins. At 0x41cdf8
the game checks the selected opponent before reranking. Production
reads that player from 0xebc3f0 at 0x41e7c2. The positive gate and
right shift at 0x41e930–0x41e958 confirm zero or `floor(MudMen / 4) + 1`.

The detector module now retains an opponent with a live enemy target
and scores replacements using the original distance and building bias.
The mod uses actor centres, health traits and engine enumeration order.
Original placement anchors, special target flags, tie order and posting
geometry still need paired observations. A separate mod fix limits
Rhamphos production to the remaining merge allowance on capped maps.

## 22, 24 and 26

See the [assembly route and waiting counter](OPW-60-waypoint.md)
for item 24. The skirmish manager still lacks that gathering phase.
We changed [defender selection](OPW-60-defense.md) and enabled
[Stone curse and Rise death](OPW-60-botspells.md). The Warlock occupies
a middle tier slot, but the table supplies no cast policy.

## Verification

Set `OPW47K_ORIGINALS_RU` to the directory containing `Jw2_14`.

```powershell
rtk python -B tools/tests/AiSkirmishParity/test_ai_skirmish_parity.py --raw-only
```

The raw check passed with 28 instructions and 20 opcodes. It skips
the unavailable 47i/47n export comparisons. The default invocation
still requires those exports.

Private Release logs under `.runtime/OPW-60/skirmish` show one
failure per seed-45 control run. In `red` the bot trained surplus
Rhamphos, in `redOpponent` it missed the second DeathEye, and in
`redHunt` it sent both Knights. The early `greenHunt` runs passed
`ai-parity-test` (13 checks) and `bot-modules-test` (19 checks)
on EN seeds 1 and 45 and RU seed 48. `bot-medium-test` passed
four checks on EN seed 45.
