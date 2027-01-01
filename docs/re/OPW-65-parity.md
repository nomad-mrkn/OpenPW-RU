# OPW-65 parity summary

Wave OPW-65 closes the next slice of `docs/re/OPW-59-parity.md` on branch
`candidate-075`. Base `8e0b584` (OPW-64), integrated via merges `cf7821e`
(65e), `95d1004` (65f), `661ec5c` (65g).

## Lanes

### 65e — Shared campaign opponent selection and rank (row 15)
Commit `5a5090a`, merge `cf7821e`. Implements the native opponent-selection
rule from `analysis-64d-campaign-targets.md` as a shared
`PwAssaultBotModule` rank: anchor = first main building (IsDropOff standing in
for main types 96/112/128/144, CenterPosition = +0xb8/+0xbc equivalent), bias
drop-off/main 0, other building 100000, unit 200000, first strictly-lowest
wins, retention gate re-ranks only when the stored owner has no target.
`PwCampaignBotModule` delegates; campaign/squad save `Opponent` keys preserved.
Doc: `docs/re/OPW-65e-targets.md`. Open limits (honest): writer B global
refresh (0x418f40) and the type-0x14 exclusion (0xec5b50) not ported — need
runtime evidence; consumer 0x41e7c2 untraced.

### 65f — Campaign defense evidence (row 17, analysis-only)
Commit `f01d54f`, merge `95d1004`. Documentation-only:
`docs/re/OPW-65f-defense.md`. Eight EN/RU ranges matched; 91
SET_DEFENSE_TOWER + 91 SET_DEFENSE_POS across 384 script files in both
archives; fallback requires zero strength and source squad state 2. Row 17
stays Open: no observed orders in archives, tower/position consumers and
state-2 membership need runtime traces.

### 65g — Skirmish production tiers and counter threshold (rows 19-21)
Commit `0a13fb0`, merge `661ec5c`. Verification lane: opening tiers apply
BaseUnits x10 / MiddleUnits x5 / HighUnits x5 when GroundAttacks == 0,
else bonus `min(attacks,30)*10` percentage points per enemy type (integer
division). Roster membership in `mods/pw/rules/ai.yaml` matches the decoded
faction table. New regression checks in `bot-medium-test/test.lua` (3 checks).
Doc: `docs/re/OPW-65g-production.md`. Row 19 (SET_NEW_BASE_BERY) deliberately
not implemented: no demonstrated percentage reader in the static evidence.

## Combined regression (logs in `.runtime/OPW-65/regression/`)
- Release build: PASS, 0 errors (1 pre-existing CS9107).
- check-yaml: 109/109 maps PASS. Note: `MOD_SEARCH_PATHS` must be absolute —
  relative resolution against the engine junction picks up a stale shadow
  `mods/pw` (56 errors observed, corrected layout documented in the log).
- EN seed 45 suite: 30/30 PASS. Baseline updates accepted: campaign-ai-test
  W11493 hash 1388362845 -> **-2117213165** (intentional: 65e added test
  actors SiegerSecondHeaven/ScoutBase and moved FortBase; tick unchanged,
  test PASS, EN hash == RU hash); event-announcements-test W8311/-264071695 ->
  **W8224/395239867** (bot-driven map, new shared opponent selection).
- RU matches: 7/8 at previous baselines; campaign-ai-test matches the new
  EN==RU baseline W11493/-2117213165. Locale parity holds.

## Tracker status after OPW-65
- Row 15: Partial -> Tested (implementation + checks; writer-B/0x14 limits
  documented as runtime-required).
- Rows 19-21: verified against decoded rules; row 19 implementation remains
  open by design, rows 20/21 match.
- Row 17: evidence recorded, still Open (runtime-required).
