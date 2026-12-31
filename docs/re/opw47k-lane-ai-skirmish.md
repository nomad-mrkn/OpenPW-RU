# OPW-47k-lane-ai-skirmish — offline skirmish AI parity audit

Branch: `opw47k-lane-ai-skirmish` (cut from candidate-075 `fb3d8fb`).
Scope: offline static AI script/DB diff and headless bot fixture tests; no desktop
input, no original-game launch. Receipt:
`.runtime/OPW-47k-lane-ai-skirmish/receipt.json`; independent verifier:
`.runtime/OPW-47k-lane-ai-skirmish/verify_receipt.py`.

## Source inventory (OPW-47i `db/ai.json` + raw Jw2_14)

- 385 AI programs: **1 skirmish** (`Ai_00.txt`, 1,623 bytes, 28 instruction/label
  entries, 20 distinct opcodes, SHA-256 `a4719fbb...` in both editions; raw CP949
  parse equals the 47i program) and **384 campaign** scripts (96 each P/E/T/D;
  115 `UNUSED_SCRIPT`, 133 `UNUSE_SCRIPT`, 10 `UNUNSED_SCRIPT` stubs). Campaign
  scripts are excluded to the `ai-campaign` lane.
- `Ai_00.txt` blocks: preamble `GO_IF_UNDER_RELCNT START 2` and
  `GO_IF_OVER_ATTCNT ATT3 1`; `:ATT3` resets base/middle/high counts and
  attack counter to 0 and adds `UNIT_BY_ENEMY`/`ATTACK_WINABLE` by 10 up to 300
  per attack; `:START` sets `NO_BUILDER_BERY 250`, `NEW_BASE_BERY 10`,
  `PRIORITY_UNITMAKE 10 70`, `NO_SUPPLY_BY_UNIT 125` then `130`,
  `NO_BASE_UNIT 10`, `NO_MIDDLE_UNIT 5`, `NO_HIGH_UNIT 5`,
  `UNIT_BY_ENEMY 0`, `DEFENSE_POS 15`, `DEFENSE_TOWER 0`,
  `ATTACK_COUNTER 8`, `ATTACK_MOVE 70`, `HUNT 70`.
- Every opcode in `ai-inventory.json` carries arguments, text.md semantics/line,
  and candidate consumer mapping. 36 opcodes appear across the corpus; all 20
  Ai_00 opcodes are mapped.

## Mismatches fixed (source-backed, in `mods/pw/rules/ai.yaml` and BotModules)

- `SET_DEFENSE_TOWER 0` (`Ai_00.txt` line 48): Easy and Medium `GuardSpots:
  false` and building limits 0 for `primitive-stonetower`, `tyrano-ascomoid`,
  `demon-volcano`, `elf-bubble` (previously guard spots / DefenseShare built
  towers).
- `SET_NO_BUILDER_BERY 250` (`Ai_00.txt` lines 30/38; text.md line 41, cap 15):
  `PwUnitBuilderBotModule.BuilderBerryPercent=250` computes
  `min(15, bushes within 12 cells) * 250 / 100` (same formula as
  `PwCampaignBotModule.AddWorkers`, Pw.exe `FUN_0041e670`); Medium
  `MaximumWorkers` lowered 16 -> 15.
- `SET_NO_SUPPLY_BY_UNIT 130` (`Ai_00.txt` lines 35/37; last value wins):
  `PwBaseBuilderBotModule.SupplyPercent=130` targets
  `min(160, used * 130 / 100)` population capacity (same formula as
  `PwCampaignBotModule.Needed`, Pw.exe `FUN_0041e670`).
- `SET_ATTACK_COUNTER 8` (`Ai_00.txt` line 51): stock SquadManager
  `SquadSize: 8` and `SquadSizeRandomBonus: 0` for Easy and Medium (previously
  stock default bonus 30 on Easy and 10+3 on Medium).

## Explicitly blocked / unknown (no invented values)

- `SET_NEW_BASE_BERY 10` berry-reserve formula: Medium uses candidate
  `ExpansionDelay: 13500` time-based expansion; formula not decoded.
- `SET_NO_BASE/MIDDLE/HIGH_UNIT` tier quotas and `ATT3` switch: candidate uses
  candidate-only `UnitWeights`/`UnitLimits`; tier tables/skirmish branch runner
  not implemented.
- `SET_UNIT_BY_ENEMY` / `ADD_UNIT_BY_ENEMY` / `ADD_ATTACK_WINABLE` /
  `SET_ATTACK_WINABLE`: counter/strength-share systems exist only in
  `PwCampaignBotModule` (campaign maps), not skirmish.
- `SET_DEFENSE_POS 15` and alarm-point defence geometry: `PwDefenseBotModule`
  uses victim-radius response constants (candidate-only).
- `SET_HUNT 70`: `PwHuntingBotModule` uses a 14-cell radius toggle, not the 70%
  hunter share; changing it would break existing bot test expectations without
  the original squad/hunter model.
- `SET_ATTACK_MOVE 70`: no skirmish gather-point in stock SquadManager.
- `PRIORITY_UNITMAKE 10 70`: only Ai_00 occurrence; text.md documents no
  variable/reader; recorded UNKNOWN.
- Detector production condition (source text: detectors always trained against
  enemy MudMen, one per 4 + 1): candidate `PwDetectorBotModule` exists only for
  Medium and posts 2-3 detectors unconditionally.
- Demon AI spells (`stone-curse`, `suicide`, `noxious-gas`, `quake`,
  `rise-death`): absent from `PwSpellBotModule.Spells`; no original AI spell
  selection/order/delay source in Ai_00.
- `PwTransportBotModule` constants and `PwGathererBotModule` thresholds: no
  original static AI source (candidate-only).

## Table cross-check

- 84 actor types referenced by `ai.yaml` (units, buildings, lists) all exist in
  `mods/pw/rules`; all map to 47i Jw2_09 slots; **84/84 cost match and 84/84
  population match** (`Valued.Cost`, `UsesPopulation`/`ProvidesPopulation` vs
  `types.json`).
- Priority research `tyrano-upgrade-ground-dino-mutation-armor` (47i slot 26,
  5 levels) and `...-dinos-mutation-weapon` (slot 25, 5 levels) exist in rules.
- Merge recipes match `docs/game/rules.md`: 2 Velocis -> TwinVelocis (needs
  LandNest), 2 Rhamphos -> TwinRhamphos, Dilophos+Pteras+Trices -> Mutant (needs
  Mutant Morphosis); TwinRhamphos caps 1/3 are candidate-only.
- `PwSpellBotModule` lists 10 Elf spells; all exist as PwSpell rules and 47i
  spell records; 5 Demon spells missing.

## Headless tests (seed 12345, candidate engine `c544bb...opw7.1-opw6.697`)

Existing maps: `bot-modules-test` (Easy Primitive ability/defence/hunting/
transport, Easy Elf spells, Easy Tyrano merge — 19 checks) and
`bot-medium-test` (Medium Primitive trap/detectors/expansion, Medium Elf
detector/attack — 4 checks). New map `mods/pw/maps/ai-parity-test` (8 checks):
Easy Demon gathering (insect assigned, berries earned), Easy Demon training a
Skeleton, Medium Demon DeathEye detector, Medium Tyrano Rhamphos->TwinRhamphos
merge, and no guard tower (Demon Volcano/Ascomoid) built by Easy/Medium bots —
covering all four factions across Easy/Medium. Static test:
`tools/tests/AiSkirmishParity/test_ai_skirmish_parity.py`
(`AI SKIRMISH STATIC PARITY PASS`).

Named check: **`OPW47-AI-SKIRMISH PARITY PASS`** (offline scope; explicit blocks
listed above; no stock/candidate live paired trace claimed).
