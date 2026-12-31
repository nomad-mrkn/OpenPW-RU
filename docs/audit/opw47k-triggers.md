# OPW-47k campaign triggers, win/lose, progress and outro audit

Scope: offline conversion/script audit against OPW-47i `db/campaign.json` and the
static mission-VM findings, plus headless Null-platform tests. No desktop capture
was run in this lane. The 44 registered external routes remain **0/44**; no
external pair was inferred from a candidate-only run.

## Conversion mismatches fixed

1. **Player races.** `AssetInstaller/Campaign.cs` derived a player's race from
   the majority of placed units. `P_PLAYE +0xa4 + 4*player` is the authoritative
   race array (0 Primitive, 1 Elf, 2 Tyrano, 3 Demon); 27 owner/mission races
   differed under the old derivation over the 48 scenarios. The converter now
   reads that array and rejects values outside 0..3.
2. **Trigger-referenced players.** A player addressed by an enabled trigger was
   dropped when it owned no placed unit. E02 action 19 hands units to player 2,
   but the old mission table listed only players 0, 1, 4 and 8, so every E02
   action 19 found no destination player. The converter now includes player
   arguments of actions 6 (`a5`), 15 (`a1`) and 19 (`a4`, `a5`). All 48 fresh RU
   scenarios compare with 0 differences against 47i for the player set, races,
   cash, alliance/enemy masks, triggers, locations, teams, types, placements,
   actor positions/facings/PwStats and actor images.

## Runtime mismatches fixed

- Action 1 now keeps one active message at a time, matching the record-repeat
  and age rules in the mission VM: a new message marks the previous record
  done, and the current trigger repeats until its age reaches the duration.
- Action 16 now orders the team with a move order and keeps the trigger
  repeating until the group centroid is inside the destination rectangle.
- Action 20 now reveals sight around the first team member for every mission
  (the earlier D08-only special case is generalized); it no longer moves the
  camera. The next camera action (0 or 25) clears the scripted reveal. The
  OpenRA cell projection and reveal lifetime are explicit mappings pending a
  stock cell-array observation.
- Condition 20 uses an unset last tick as zero, matching action 18's state-only
  write. The win completion callback reports a headless pass even when the
  outro order completed the objective first.

## Headless coverage

- `mods/pw/maps/campaign-triggers-test`: four-race controlled mission fixture
  covering conditions 0, 1, 14, 16, 17, 18, 19, 20, 21 and actions
  0, 1, 2, 3, 4 (separate defeat fixture), 6, 7, 9, 10, 13, 15, 16, 17, 18, 19,
  20, 21, 22, 23, 24, 25, 26; checks condition-19 victory gating, outro order
  handshake, fallback 3,240-world-tick timer, camera/reveal split, action-16
  repeat and one-message timing.
- `mods/pw/maps/campaign-lose-test`, `campaign-lose5-test`: action 4 and action 5
  defeat paths, failed objective and loss line.
- `tools/test_campaign_text.py`: synthetic TRC conversion test for the
  authoritative race array, trigger-referenced player inclusion and invalid race
  rejection.
- Seven internal card missions (`primitive-04`, `primitive-07`, `primitive-08`,
  `primitive-09`, `tyrano-12`, `elf-03`, `elf-10`) are run headless from fresh RU
  conversion at seed 45, idle, 6,000 world ticks; the receipt binds both runs and
  verifies identical event streams and final state. These are candidate-side
  deterministic controls, not external stock evidence.

## Remaining unknowns

- External stock trigger evidence remains **0/44** (`docs/audit/triggers.md`).
- At the time of OPW-47k, `campaign.lua` ignored actions 22 and 23.
  [OPW-48n](../re/OPW-48n-campaign-events.md) later traced the flags,
  identified the affected teams and implemented their return and removal.
- Action 5 is unused in all 48 campaign scripts; its outcome is not established.
- Action 10's parameter chooses an internal order code through object flags;
  `campaign.lua` uses its attack-move/move mapping and the full order-code map
  remains a controlled mapping.
- Action 20's exact stock sight footprint and visibility-flag lifetime remain
  unmeasured; OpenPW maps it to the actor's OpenRA sight until the next camera cut.
- Unused conditions 2-13 and 15, and unused actions 8, 11, 12, 14, 27, 28, are
  enumerated as unsupported `Report` paths; no campaign script uses them.
