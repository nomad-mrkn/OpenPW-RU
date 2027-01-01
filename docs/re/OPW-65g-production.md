# OPW-65g. Skirmish production and expansion

Rows 20 and 21 already have the roster and first-attack switch in
[OPW-61](OPW-61-assault.md). Row 19 still lacks a demonstrated percentage
reader. This change adds three regression checks and leaves gameplay intact.

## Original inputs

REA identified the EN and RU Pw.exe builds by the two SHA-256 values in
[OPW-63](OPW-63-expansion.md). I compared mapped bytes with pefile and
checked x86 branches with Capstone. These half-open VA ranges matched.

| EN = RU | Contents |
| --- | --- |
| 0x4192a0–0x422770 | AI commands, production, placement and allocation |
| 0x5476f4–0x5477f8 | Tier rows and adjacent data |
| 0x547b28–0x549328 | Counter records |
| 0x549394–0x5494bc | Placement classes |

Both extracted Jw2_14/Ai_00.txt files hash to
`a4719fbb08c43cac0be936b62786a1d6c0df3d3edcd27ebd9815000e02c33caa`.
This is static evidence. I ran only OpenPW.

## 20. Opening requests

Read signed dwords up to −1 in each faction row. The columns start at
0x5476f4, 0x547734 and 0x547794 with strides of 4, 6 and 4 dwords.
START requests the column count **per type**. IDs below are decimal.

| Faction | Base ×10 | Middle ×5 | High ×5 |
| --- | --- | --- | --- |
| Primitive | 1 Powerman, 3 Soldier | 2 Giant, 4 Knight, 7 Squadron, 6 BowMachine | 8 Flattop, 9 Chief |
| Elf | 17 RedElf, 19 Ranger | 18 WhiteElf, 20 BlueElf, 21 Unicorn, 23 ManaSpread | 25 Dragon, 26 Phoenix, 27 AngelElf |
| Tyrano | 33 Masos, 34 Velocis, 36 Dilophos | 35 TwinVelocis, 37 Rhamphos, 40 Trices, 39 Pteras, 42 EggThrower | 43 Mutant, 44 Tyranos |
| Demon | 49 Skeleton, 50 MudMan, 54 Kelpa | 57 DarkBat, 55 Warlock, 56 KingDemon | 53 Gargoyle, 58 Devil |

[OPW-60](OPW-60-skirmish.md) traces the request write at 0x419dde
and the extra demand and owned/queued comparison at 0x41ec07.
In OpenRA.Mods.Pw/Traits/BotModules, PwAssaultBotModule.cs implements
`Requests` and PwUnitBuilderBotModule.cs consumes it in `Scan`.
Configured weights still choose among eligible candidates. The tier
numbers do not impose permanent caps.

## 21. Transition and bonus

At 0x421d24 an allocation result of −1 bypasses the increment of
0xebc470[player] at 0x421d31–0x421d45. After the earlier
`GO_IF_UNDER_RELCNT START 2` branch stops taking precedence,
0x41b1bf compares that count with 1. The unsigned below branch at
0x41b1c2 skips the jump for zero. **One or more** reaches ATT3,
which clears all three tiers and SET_ATTACK_COUNTER's requirement.
The script adds 10 toward 300 for UNIT_BY_ENEMY and ATTACK_WINABLE.
The prior-pass snapshot at 0x419808 feeds the comparisons near
0x41a57e and 0x41a7e8. An unchanged count skips the addition.

Counter rows start at 0x547b28 + faction index × 0x600 + enemy ID × 24.
For Elf index 1 against MudMan 50 the three ID/percent pairs are
18/50, 20/50 and 21/50. Ten MudMen therefore request six WhiteElves
after the first increment. The patched engine's
`SquadManagerBotModule.RegisterNewSquad` counts Assault and Rush.
`Requests` adds min(10 × GroundAttacks, 300) percentage points and
rounds down per enemy type. Multiple allocations in one native script
pass, START timing and attack-strength gates remain unverified.
There is no evidence to rewrite the queue weights at a later threshold.

## 19. Expansion

The ten literal references to 0xeb9450 in the code run from 0x41949c
to 0x419c65. Initialization and SET/ADD/SUB account for all ten.
The 10% remaining comment identifies neither baseline nor survey area.
I confirmed that only types 96, 112, 128 and 144 have placement class
zero. [OPW-63](OPW-63-expansion.md) traces the failed origin lookup at
0x41fc91. An indirect read, a runtime class rewrite or an alternate
construction path would need evidence before implementing a trigger.
PwBaseBuilderBotModule.cs `Choose` requires a positive elapsed delay,
production and fewer than two drop-offs before calling `ExpansionSpot`.
Medium retains the disabled default and the fixture opts in at 600 ticks.

## Verification and rollback

- Private patched engine, Debug win-x64 build, 0 errors and 293 warnings.
- `pw --check-yaml` exited 0 across 100 maps with the make.ps1 environment.
- `tools/test_campaign_ai.py::test_campaign_ai_tables_match_pw_exe` passed
  both pinned builds. AiSkirmishParity `--raw-only` passed both scripts.
- `bot-medium-test`, seed 45, EN and RU each passed 14 checks at world
  tick 2950, sync hash −1064677397, unchanged from OPW-63. Added checks
  cover Primitive requests, foreign and detector exclusions, and stable
  WhiteElf demand through departure.
- Revert this commit to remove the checks and this note. No save or
  gameplay migration is required.
