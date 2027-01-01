# OPW-67u — bot-medium-test assembly fallout (lane 67u)

## Symptom

`bot-medium-test` (EN seed 45, deterministic) failed after merging 67s (fe7065b):

- fail: `MedElf gathers its first ground squad between its base and the enemy`, world tick 5000, hash 655727286
- without 67s (8c2308c): PASS W2934 / −1057938488
- pre-67 baseline: W2957 / 1782948913
- RU locale: identical failure, identical hash

## Root cause

`PwGatheringPoint.Assembly` (added in fe7065b, `OpenRA.Mods.Pw/Traits/BotModules/PwGatheringPoint.cs:40`)
gates the ground-route assembly on `PwBotUtils.IsDropOff(target.Info)`, i.e. only when the attack target is a
drop-off (main) building. For any other target it returns the target cell directly (the 0x41ce78 straight-line
branch).

In `bot-medium-test` the MedElf enemy (`MedElfTarget`) owns no drop-off: its only building is a House, so the
squad's assembly point collapsed to the enemy House itself (cell X ≥ 70), outside the test's
"between base and enemy" window (30 < X < 70). Squads never gathered → 2500-tick wait expired → fail at W5000.

## Evidence from Pw.exe (EN, base 0x400000; RU byte-identical per OPW-66o)

Target-kind resolution in `0x41cde0(player)`:

1. `0x41cc10` — first loop (0x41cc65–0x41ccc1) scans the stored target owner's actors for main-building
   types 0x60/0x70/0x80/0x90. If none found, a **second loop** (0x41ccc3–0x41cd1e) scans for **any building**
   of that owner (`[type*0x24bc+0x6773c4] == 1`, the building mask; cf. `0x41cd30`, where `mask != 1` selects
   unit targets). Either way it returns 1 and stores the building at `[player*4+0xebc410]`.
2. Only when the owner has no building at all does `0x41cde0` fall through to `0x41cd30` (unit target) and take
   the straight-line branch at `0x41ce78` (assembly = attack coords = unit position, `[actor+0xb8/0xbc]`).
3. With a building target, the ground-route branch at `0x41cec9` runs regardless of whether the building is a
   main building: attack coords = building position + type offset `[type*0x24bc+0x679658/0x67965c]`, start cell
   = own main building center (`+0xb8 shr 5` + half size `[type*0x24bc+0x677578/0x67757c] shr 1`), route search
   `0x48f9d0`, then the 70 % waypoint window (0x41d09b: index = `pathLen * 0xec2a10 / 100 − 10`, ten entries)
   and the ten-candidate spiral `0x41d2f0` keeping the first strictly-positive clearance.

Conclusion: the native gate is "building vs unit", not "main building vs anything else". The 67s rewrite narrowed
it to drop-off only, which contradicts `0x41cc10`'s second loop. Pre-67s OpenPW used `IsBuilding(target)` —
matching the binary.

## Fix

`OpenRA.Mods.Pw/Traits/BotModules/PwGatheringPoint.cs` — in `Assembly`, the target gate
`!PwBotUtils.IsDropOff(target.Info)` → `!PwBotUtils.IsBuilding(target.Info)`; comment now cites
`0x41cc10` (main building, else any building with mask 0x6773c4 == 1) and `0x41cd30` (unit → 0x41ce78).

Own-side `main` (first `IsDropOff`) and the 70 % / spiral / radius / eight-update logic are unchanged; they were
already aligned. The `PwAssaultBotModule.WaitForAssembly` rewrite from 67s stands.

The test assert reflects the original behavior (route assembly for a building target), so it stays unchanged.

## Checks (worktree `opw67u-assembly`, private engine `.runtime/u/engine`, seed 45)

| Map | Locale | Result | Tick / hash |
|---|---|---|---|
| bot-medium-test | EN | PASS | W2950 / −857506203 |
| bot-medium-test | RU | PASS | W2950 / −857506203 (EN == RU) |
| campaign-ai-test | EN | PASS | W11493 / 458648171 |
| campaign-ai-test | RU | PASS | W11493 / 458648171 (EN == RU) |
| bot-modules-test | EN | FAIL (pre-existing) | W3575 / 1522663709 |

Build: `dotnet build OpenRA.Mods.Pw/OpenRA.Mods.Pw.csproj -p:TargetPlatform=win-x64`, 0 errors.

### campaign-ai-test hash shift

Main-HEAD summary (`.runtime/OPW-67/regression/summary.md`) recorded EN W11493 / −1316484483 vs
RU W11493 / 458648171 (FAIL hash). After the fix EN converges to the RU value 458648171 and the map passes
in both locales. The EN divergence came from the same mis-gate: EN campaign target selection hits the
drop-off-only fallback more often, so squads assembled at the target building and the deterministic trajectory
diverged. With the building-target gate restored per `0x41cc10`, EN and RU trajectories are identical.

### bot-modules-test collateral

`bot-modules-test` fails 1/37 on `BotSpell: the BlueElf casts Drop stone on the Powermen` at
W3575 / 1522663709 — bit-identical to the failure recorded at main HEAD 491d0d5 in the OPW-67 regression
summary, so it predates this fix and belongs to the 67q/67r/67s spell-cast regression lane, not to assembly.
Left untouched here.

## Rollback

Revert the single hunk in `PwGatheringPoint.Assembly` (restore `IsDropOff`) or
`git revert` the lane commit on `opw67u-assembly`. Expected effect: bot-medium-test returns to
W5000 / 655727286 fail, campaign-ai-test EN hash back to −1316484483.
