# Campaign AI parity audit (OPW-48b)

Scope: all 48 campaign computer-player scripts (`JW2_16.TRC`; `JW2_14` `Ai_00.txt`
is the skirmish AI and is out of this lane), the campaign conversion in
`OpenRA.Mods.Pw/AssetInstaller/Campaign.cs`, `PwCampaignBotModule`, and
`mods/pw/rules/campaign-ai.yaml`. Offline static and headless checks only; no
live stock/candidate AI trace was captured in this lane.

## Evidence

- OPW-47i database: `db/ai.json` (385 programs, 2,570 instructions),
  `db/campaign.json` (48 missions, 10,720 live placements, teams, scripts),
  `db/types.json`, `db/upgrades.json`, `db/weapons.json`, `db/sources.json`.
- OPW-47n receipt/artifacts: cross-reference only. Campaign scripts have no
  spell opcodes and `campaign-ai.yaml` has no `PwSpellBotModule`; the 47n
  `db/spells.json` (24 records) is hash-bound in the lane receipt.
- Original executable: `Pw.exe` SHA-256 `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`.
  Tables read directly at `0x5476f4` (tiers), `0x5477e4` (detectors),
  `0x5477f8` (102 commands), `0x547b28` (counters), `0x549328` (siege).
- Original scripts: `D:/Primitive Wars/Jw2_16.trc` (RU edition; EN scripts are
  byte-identical per the OPW-47i edition diff), plus the extracted originals
  bound by OPW-47i `sources.json`.

## Script coverage

- 384 campaign scripts: 133 `UNUSE_SCRIPT`, 115 `UNUSED_SCRIPT`, 10
  `UNUNSED_SCRIPT`, 126 active multi-instruction programs.
- `UNUSE_SCRIPT` and `UNUSED_SCRIPT` are opcodes 98 and 97 in Pw.exe's command
  table and disable the player's AI. `UNUNSED_SCRIPT` is not in the command
  table: the compiler ignores the unknown line, so those 10 scripts compile to
  an empty program and keep the default active AI.
- 46 scripts have labels (`:START` and `:ATT`/`:ATT3`). Every
  `GO_IF_UNDER_RELCNT` has count 2 and every `GO_IF_OVER_ATTCNT` has
  threshold 1..3; the conversion writes the start block into `Settings`/
  `Train` and the later block into `Later`/`LaterTrain`/`LaterAfter`.
- Every opcode in the campaign corpus maps as follows:
  - played: `SET_UNIT_MAKE`, `SET_NO_BASE_UNIT`, `SET_NO_MIDDLE_UNIT`,
    `SET_NO_HIGH_UNIT` (race tables match `Pw.exe` 0x5476f4/0x547734/0x547794),
    `SET_ATTACK_COUNTER`, `SET_ATTACK_INTERVAL`, `SET_ATTACK_WINABLE`,
    `SET_ATTACK_BACK`, `SET_ATTACK_UNIT`, `SET_ATTACK_UNIT_PS`,
    `SET_ATTACK_MOVE`, `SET_HUNT`, `SET_NO_SUPPLY_BY_UNIT`,
    `SET_NO_BUILDER_BERY`, `SET_UNIT_BY_ENEMY` (not in campaign scripts;
    `ADD_UNIT_BY_ENEMY` is), `ADD_UNIT_BY_ENEMY`, `ADD_ATTACK_WINABLE`,
    `ON_EXCEPT_TRIGGER_TEAM`, `UNUSE_SCRIPT`, `UNUSED_SCRIPT`;
  - parsed and kept but not played by the campaign bot: `SET_DEFENSE_POS`,
    `SET_DEFENSE_TOWER`, `SET_UPGRADE`, `SET_UPGRADE_BERY`, `SET_UPGRADE_EXP`,
    `SET_NEW_BASE_BERY` (explicit follow-up below);
  - no effect in the original: `SET_ATTACK_BY_ENEMY`, `ADD_ATTACK_BY_ENEMY`
    (they write 0xebc550, which no consumer reads);
  - ignored by the original compiler: `UNUNSED_SCRIPT` (fixed in `Campaign.cs`
    to stay active with defaults).
- `SET_NO_BASE_UNIT` / `_MIDDLE_` / `_HIGH_` expand to the race's unit
  names before storage; the raw tables match `Campaign.cs` `Tiers` exactly.

## Counter, detector and siege tables

- `mods/pw/rules/campaign-ai.yaml` `Counters` matches the raw 4-race × 64-type
  table at `0x547b28` exactly (45/49/48/48 populated enemy types).
- `Detectors` matches `[5, 22, 38, 51]` at `0x5477e4`; `Siege` matches
  `(6,35), (25,35), (42,35), (53,60)` at `0x549328` (stride 0x18).
- The attack decision (`FUN_0041c470`, instruction-verified) uses the second
  counter's percent for a non-`-1` third counter entry. `CounterAttackPercents`
  records the 22 entries where this differs from production; production keeps
  `Counters` unchanged.

## Fixed mismatches

1. `Campaign.cs` derived AI player races from the majority of placed units,
   while campaign load reads the race dword at `P_PLAYE +0xa4 + 4*owner`
   (also read by the AI). 27 mission/owner pairs differed; conversion output
   had 71 diff issues before and 0 after against the 47i oracle.
2. `Campaign.cs` treated the misspelling `UNUNSED_SCRIPT` as passive; the
   original ignores it, so those players keep default active AI.
3. `ATTACK_INTERVAL` used `elapsed >= interval * 22 original ticks`; the
   original attacks when `floor((tick - last) / 22) > interval`. Fixed to the
   strict quotient over `PwTime.Ticks(22)`.
4. Population > 144 attacked unconditionally; the original only applies it
   inside the non-zero `ATTACK_COUNTER` and `ATTACK_WINABLE` checks.
5. `UNIT_BY_ENEMY` attack totals used the third counter's production percent;
   the original attack decision uses the second percent for the third entry.
6. Attack strength now sums the actor's current HP, attack, armour and stat
   bonuses (`IPwStatBonus`), matching actor fields `+0x18/+0x1c/+0x20`, rather
   than base info armour/weapon only.

## Remaining unknowns / approximations

- Scheduler cadence: the original evaluates each AI on the first tick and then
  once per 128 original ticks (staggered by player); the module scans every 30
  original ticks and trains one unit per check. Not changed here; needs the
  production-loop timing design and live comparison.
- `SET_DEFENSE_POS` (consumer `FUN_0041df80` static), `SET_DEFENSE_TOWER` (no
  direct consumer found), `SET_UPGRADE`/`_BERY`/`_EXP` (upgrade gate
  `00422540`) and `SET_NEW_BASE_BERY` are parsed but have no campaign-bot
  behavior yet.
- Hunting uses a percent of home units; the original uses actor-word ratios
  and team states (`00421f30`). Attack gather uses a straight-line percent
  point and a fixed 4-cell radius; the original follows the path and uses
  `(members / 2 + 8)` cells for idle members. `NO_BUILDER_BERY` approximates
  the original berry-count helper; house supply uses a capacity comparison.
- Attack-unit eligibility uses `PwBotUtils.IsArmy` (`AttackBaseInfo`); the
  original `0041c7e0` flag/mask filter differs for the unarmed spellcasters
  ManaSpread/Warlock (counted by the original, not by `IsArmy`). Enemy target
  selection is the nearest enemy to the base, while the original target table
  `0xebc3f0` selection was not reconstructed here.
- No live stock/candidate campaign AI trace is part of this offline lane.

## Checks run

- `python engine/tools/run_tests.py --mod-dir . --only campaign-ai-test`:
  28 checks, including all four races, scripted/UNUSED/typo-default AI,
  train quotas, attack group size, strict interval quotient, detector/siege,
  counter quirk and the population gate.
- `pytest -q tools/test_campaign_ai.py` with the pinned `Pw.exe`, converter
  root and 47i DB: raw tables equal `rules/campaign-ai.yaml`; conversion of all
  48 missions matches the recomputed 47i/Pw.exe expectations.
- `OpenRA.Utility pw --check-yaml` on converted `tyrano-08` and `demon-02`.
