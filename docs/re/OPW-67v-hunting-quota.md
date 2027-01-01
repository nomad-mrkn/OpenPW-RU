# OPW-67v — Skirmish hunting: prey-less scans consumed the recruit list

Lane 67v. Fixes the `ai-parity-test` regression introduced by OPW-66m
(36afc45/06351d4): "the same Knight hunts when prey appears after the first
scans" failed deterministically on EN/RU seed 45 (W6602 / −356263897 on
491d0d5; the task brief cites −1670112599 from c723e5d, same check).

## Root cause

`PwHuntingBotModule.Scan` keeps a per-player `assigned` cache so the
100*h/(home+1) < SET_HUNT quota (0x4221f2) is evaluated once per recruit, the
way 0x421f30 evaluates it per unit at assignment time. Before 66m the scan
returned early when no prey existed:

```csharp
if (recruits.Count == 0 || !world.Actors.Any(a => PwHunter.IsPrey(main, a)))
    return;
```

so `assigned.Add(unit)` only ran in scans where the hunt gate could trigger.
36afc45 split the check:

```csharp
if (recruits.Count == 0)
    return;
var prey = ...;
foreach (var unit in recruits) { assigned.Add(unit); ... }
```

On ai-parity-test the LateHunter bot (easy) scans at world ticks 100, 200, …
(ScanInterval = PwTime.Ticks(50), two engine ticks per original tick). The
first scans run before the test script spawns the galimimus at `Later(110)`,
so `prey == false`; the Knight and BowMachine were still pushed into
`assigned`. Every later scan found `recruits.Count == 0` and returned early,
so when prey appeared the Knight was never re-evaluated and never received
the Hunt toggle. Instrumented runs showed exactly one effective scan
(tick 100) out of 66 scan entries.

## Native evidence (VA citations, EN == RU byte-identical)

Ground truth `Pw.exe`, base 0x400000. Verified this lane with
pefile/Capstone (`D:/PW/primitive-wars-goal/.venv`, script
`.runtime/v/cmp-en-ru.py`):

| Range | Content | SHA-256 (EN, first 16) |
|---|---|---|
| [0x421d60, 0x42223a) | strength sums 0x421d60, assignment 0x421f30, ratio test 0x4221f2 | 44b83e48b9fa2485 |
| [0x41d1c0, 0x41d2d0) | hunt flag/target writer (nearest owner-8 unit) | 3591bc8f279ed023 |

Both spans are byte-identical between EN (`D:/PW/game-src/Pw.exe`) and RU
(`D:/Primitive Wars/Pw.exe`), matching the OPW-66k/OPW-66o verifications of
[0x421d60, 0x4223b0) and [0x41d07c, 0x41dde0).

Relevant native semantics (from OPW-66o row 13 and OPW-66k row 23):

- 0x422205 gates the hunt branch on `[player*4+0xec2a90] != 0`; the writer
  0x41d1c0 sets that flag only while a neutral (owner 8) unit exists, and
  clears it otherwise (0x41d2c4).
- When the flag is clear, 0x421f30 routes the unit into the home roster
  (attack squads type 3/4, 0x422239–0x422286) — the unit is *not* marked as
  permanently decided; the ratio is re-evaluated per unit on later passes
  (the routine runs per unit, with assignment order effects noted at
  0x4221f2).

The OpenPW `assigned` cache is the analogue of "already joined a home squad",
but 66m filled it on prey-less scans, which has no native counterpart:
natively a unit only ever leaves the recruit pool by joining *some* squad,
and with no prey it joins the home squad that still participates in the
ratio (states 3+4 are the denominator). Consuming recruits with no prey
present therefore both deviates from the native flow and breaks the
"prey appears later" scenario.

## Fix

`OpenRA.Mods.Pw/Traits/BotModules/PwHuntingBotModule.cs` — restore the prey
gate before the recruit loop: `if (!prey) return;` after the
`recruits.Count == 0` early return. Recruits are now consumed only in scans
where the hunt flag condition (prey exists) holds, matching the 0x422205
gate. The `prey &&` inside the loop is dropped as redundant. No other
behavior changes; the roster-strength quota (BelowQuota) and deployed-unit
release logic from 66m are untouched.

The test assertion reflects the original: with the galimimus present the
quota `100*0/(home+1) = 0 < 70` (SET_HUNT) lets the first recruitable unit
hunt. The BowMachine is processed first but is not a hunter candidate
(`CanRecruitHunter` = CHR +0x1f4 mask 2 analogue, `PwLevelsInfo`; the
BowMachine has no `PwLevels`), so it lands in the home sum and the Knight
(0 < 70 against the BowMachine's home strength) receives the Hunt toggle —
exactly the passing pre-66m behavior.

## Checks (worktree runner `.runtime/v/run-map.sh`, seed 45)

| Map | Locale | Result | World tick / sync hash |
|---|---|---|---|
| ai-parity-test | EN | PASS | W6602 / −1373151770 |
| ai-parity-test | RU | PASS | W6602 / −1373151770 |
| campaign-ai-test | EN | PASS | W11493 / 458648171 |
| campaign-ai-test | RU | PASS | W11493 / 458648171 |
| bot-medium-test | EN | FAIL (pre-existing) | W5000 / 655727286 |
| bot-medium-test | RU | FAIL (pre-existing) | W5000 / 655727286 |
| bot-modules-test | EN | FAIL (pre-existing) | W3575 / 1522663709 |
| bot-modules-test | RU | FAIL (pre-existing) | W3575 / 1522663709 |

Collateral status: bot-medium-test ("MedElf gathers its first ground squad
between its base and the enemy") and bot-modules-test ("BotSpell: the BlueElf
casts Drop stone on the Powermen") fail identically with and without this
fix (same sync hashes on the stashed base 491d0d5), in both locales, and are
already recorded as regression candidates from OPW-67q/67r/67s in
`.runtime/OPW-67/regression/summary.md`. This lane does not shift them.

Hash shift for ai-parity-test: the fix changes bot orders once prey appears
(Knight receives Hunt, moves toward the galimimus), so the deterministic
sync hash moves from −356263897 (FAIL) to −1373151770 (PASS). campaign-ai
kept its OPW-67s hash (458648171), confirming the campaign hunting path
(PwCampaignBotModule) is unaffected.

## Rollback

```
git revert <this commit>
```

The change is two lines in `PwHuntingBotModule.cs` (early return on `!prey`
plus dropping the redundant `prey &&` term); reverting restores the 66m
behavior exactly.
