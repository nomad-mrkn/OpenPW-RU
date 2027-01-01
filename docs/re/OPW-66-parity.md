# OPW-66 parity summary

Wave OPW-66 on branch `candidate-075`, base `c4e90cd` (OPW-65). Integrated:
merge `6382b5a` (66i) and merge `06351d4` (66m).

## 66i — Static Food pulse + quest pickups (rows 8-9)
Commit `8df84b1`. Verification-plus-regression lane: the feared Meat decay
phase bug does not exist in OpenPW — `World.cs` increments WorldTick before
dispatching ITick, so the first pulse fires at W64, exactly matching the
original (counter 0x54ab90 advanced before check, first low-5-bits-clear value
32 original ticks). Story items (IDs 14/16/19/18/22) are non-pickable through
`^StoryItem` + `PwMeatEater.IsMeat`, matching empty allowed-type lists.
Fixtures: lifecycle-test (meat survives W63, gone W65), campaign-items-test
(5 story IDs + positive control + action-2 proximity trigger). EN/RU both
PASS (87 checks W2714/-1974784635; 27 checks W453/460427883 — identical).
Doc: `docs/re/OPW-66i-foodquests.md`. Open: transform potions 5/6/7/9 out of
scope; script effects for static records untraced.

## 66m — Skirmish defense/hunting/assembly (rows 22-24)
Commit `36afc45`. Implements the 66o-corrected squad-state mapping (jump table
0x421ab2; home = states 3+4 denominator, hunting = state 5 numerator).
- Row 22: alarm victim filter (worker/building), inclusive 256 px threat scan,
  empty scan clears point+roster, coverage >= threat suppresses, recruit until
  strength >= 2x threat (hunters released first, states 3-5 approximation),
  allied hosting via 32-slot accounting (provisional, flagged for 2v2 trace).
- Row 23: `100*hunting/(home+1) < 70` integer floor, strict <, per-recruit
  re-test; prey gate per-player flag; CHR mask 2 via CanRecruitHunter.
- Row 24: waypoint `max(0, steps*70/100 - 10)`, 10-entry window, first
  strictly-positive spiral max, null -> target fallback; unit targets skip
  routing (assembly = target); departure on full arrival or 9th update;
  radius `32*(count/2+8)` kept.
EN/RU seed 45 identical (bot-modules 37 checks W3575/1267382175, bot-medium 15
checks W2957/1782948913). Note: bot-modules hash changed vs OPW-64 baseline
(intentional behavior change); bot-medium tick moved 2950 -> 2957.
Doc: `docs/re/OPW-66m-skirmish.md`. Open (runtime-required): paired original
skirmish trace, 2v2 ally-squad ownership, state-2 fallback mapping.

## Analysis lanes (notes in `.runtime/OPW-66/`, inputs for OPW-67+)
- `analysis-66h-food-quests.md` (OPW-65): rows 8/9 rules — consumed by 66i.
- `analysis-66k-skirmish.md`: rows 22-24 first pass; state mapping corrected
  by 66o, consumed by 66m.
- `analysis-66j-anim.md`: rows 27-30 rules resolved statically (weapon frames
  cast at 0x477880; bubble groups CHR+0x180; Alien3 = Alien.wpn slot 42;
  recap draw math confirmed). Runtime captures still required for pixel/impact
  evidence.
- `analysis-66l-kalma.md`: row 4 — no player-obtainable Kalma path in the
  original (10 call-site census of FUN_004613f9, none yields type 14); OpenPW
  matches. Runtime: P10/P11 scenario-init trace to close definitively.
- `analysis-66n-cure-kelpa-pursuit.md`: rows 5-7 rules resolved (cure
  priority/distance 96px; kelpa doubled rect + building radii 0x6773f8/fc;
  acquisition priority + per-type limit 0x6773e4; no pursuit cutoff).
- `analysis-66o-campaign-hunt-assembly-research.md`: rows 13/14/18 resolved
  (hunt ratio + exclusivity; assembly target-kind routing + radius
  32*(count/2+8); research jump table 0x422758 + SET_UPGRADE_BERY).
- `analysis-66p-spells-detectors.md`: rows 10/25/26 (keys parity holds except
  unported Vanishing; detector demand (MudMan>>2)+1 matches; demon spell
  dispatch 0x479a2a fully decoded, cast set ported-checked in OPW-67r).

## Tracker status after OPW-66
- Rows 8, 9, 22, 23, 24: Tested (with documented runtime limits).
- Rows 4, 5, 6, 7, 10, 13, 14, 18, 25, 26, 27, 28, 29, 30: rules resolved or
  parity confirmed statically; OPW-67 lanes implement/check the remaining
  code deltas; rows 4/27-30 need original runtime captures.
