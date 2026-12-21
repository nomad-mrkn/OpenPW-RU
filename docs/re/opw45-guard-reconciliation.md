# OPW-45x Guard and Hold

The original has Guard. The OpenPW panel at `84280d9b8e22406641f1fd91463fca53dae423fd`
offers an escort under that name. The distinction matters when a player wants to
interrupt a move or leave a fighter where it finished a fight.

## Retained original observations

Use the owner's local English edition. The OPW-45c index at
`D:/PW/primitive-wars-goal/.runtime/opw45-20261220/reference-index-20261220/reference-index.json`
identifies `reference.command-panel-grid` (115-131) and
`reference.guard-hold-commands` (476-493). Log paths below start at
`D:/PW/primitive-wars-worktrees/logs/`. The coordinator recorded the tick 896
and 905 authentications in the OPW-34 row of `docs/TASKS.md`. The original
receipt directories are gone. These citations identify retained records.

* **Panel.** In 14 single-unit frames from eight Stage I sessions at 800 x 600,
  the observer found Guard in slot 4 and Hold Position in slot 5, counting
  from one. The top-left corners were (587,513) and (628,513), respectively.
  See coordinator `docs/re/opw36-selection-panel-reference.md:3-10,16-38`
  for the four missions and ten sampled types. In Demon Stage I, each command
  interrupted a move for Deca, Skeleton and RiseZombie1 (index 487 and
  `opw34-guard-return-demon-panel-902.last.md:3-4`).
* **Pursuit.** In Primitive Stage I, select Jarrmyn, click Guard or Hold and
  draw hostiles into range with a scout. The observer measured peak displacement
  of 178 under Guard and 16 under Hold. Jarrmyn died in both trials. See
  `opw34-guard-demon-evidence-891.jsonl:205,222,229`. These peaks describe
  those runs and do not define a scan radius or a movement tolerance.
* **Survival.** In a separate Primitive Stage I trial the observer clicked Guard
  at tick 280 at (1840,1551). Jarrmyn acquired a hostile at 298 and engaged at
  307. The hostile died at 320. Jarrmyn had 285/300 HP and remained at
  (1804,1587) from 324 through 614, an interval of 290 original ticks.
  A later sample at 939 put him at (1809,1597). After a ground Move he reached
  (1842,1551) at 1005. The move establishes reachability. The record does not
  establish an automatic return or an indefinite stay. See
  `opw34-guard-return-demon-panel-902.jsonl:174` (item_85, embedded receipt,
  stock SHA-256 `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`,
  windowed image `4c7fb83f7ca1ff7c90e8cf0b00e4034a47c59148d3d75febbf81d56e089162cc`)
  and `opw34-guard-return-demon-panel-902.last.md:1-6`, commit
  `f091a83475e743757f9602eba056d68ff3c9ee0a`.
* **Hunt.** Ordering Guard or Hold retained an active Hunt flag in the original
  (`docs/re/opw41-hunt-behavior.md:5-9` in OpenPW). The candidate clears Hunt
  on player attack orders and gates idle hunting while holding
  (`OpenRA.Mods.Pw/Traits/PwHunter.cs:89-100,133-136`). This audit did not
  measure competing prey and hostile priorities.

## Candidate audit

The following paths refer to the pinned OpenPW revision, before the separate
HUD edits. The prototype does not edit the panel or its targeting tests.

* `OpenRA.Mods.Pw/Widgets/Logic/CommandPanelLogic.cs:44,194-204,227-260`
  places Hold before Guard and opens `GuardOrderGenerator` on Guard.
  `tools/tests/UnitPositionCommands/Program.cs:102-104,182-185` and
  `tools/tests/Opw41HuntWave2/Program.cs:105-107,209-212` require targeting
  without releasing Hold. The existing Lua slot check at
  `mods/pw/maps/combat-test/test.lua:91` checks the baseline order.
* `mods/pw/rules/defaults.yaml:49-57,465-479` registers Guard, Guardable and
  PwHold and sets melee units to AttackAnything with a six-cell scan.
  `OpenRA.Mods.Pw/Traits/PwHold.cs:38-64` uses Defend until another order.
  The engine permits pursuit above Defend (`Traits/AutoTarget.cs:146,277-283`).
* Under `engine/OpenRA.Mods.Common/` at
  `c544bb8307000ad8d9c5e4ae5647cba2297ab933-opw7.1-opw6.697`,
  `Orders/GuardOrderGenerator.cs:34-46,77-85` requires a friendly Guardable.
  `Traits/Guard.cs:45-58` schedules attack-move around follow, with a two-cell
  range from `Traits/Guardable.cs:20`. After a fight the engine can resume
  following (`Activities/Move/AttackMoveActivity.cs:59-81` and
  `Activities/Move/Follow.cs:69-80`). A guard can stay if still in range.

## Focused check and limits

Use `OPW45_GUARD_RECONCILIATION` in the worker output
`.runtime/opw45-guard-reconcile-20261220/receipt.json` for commands and hashes.
The headless combat fixture uses seed 45 and a Chief against a stationary
BuildMan. This isolates the order from campaign stats, pathing and scout input.

1. With the original candidate trait, issue actor-targeted Guard on a friendly
   BuildMan at (67,72) from (68,72), then spawn an enemy at (68,77). The Chief
   killed it at (68,76) at world tick 72 and stood at (67,74) at tick 652.
   See `escort/logs/lua.log:1-6`. Pursuit worked. The stay check failed.
2. The new regression issues a separate targetless `PwGuard` during a move
   from Defend, then places a hostile five cells away. Before the change this
   order had no handler. Cancellation and pursuit failed
   (`red/logs/lua.log:24,44,92,101`).
3. The proposed `PwHold` handler cancels movement and uses AttackAnything
   without a follow destination. It remembers the prior stance across position
   orders. The next Move restores it. Require pursuit beyond two cells, a kill,
   zero change in center position on every sampled world tick for 580 ticks
   (290 original ticks per `OpenRA.Mods.Pw/PwTime.cs:19-22`), then a Move to
   the exact origin cell. All 104 combat checks passed
   (`green/logs/lua.log:24,44,67-68,94-96,105`).

The panel still issues the escort order. Its owner must reconcile the targeting
contract and route the stock action to `PwHold.GuardOrderID`. Keep the UI and
paired behavior open. Independent review and the coordinator replay remain
pending. For live comparison, repeat the English Stage I selections and scout
lure on both builds, record the click and movement interruption, acquisition,
death, first idle position and each subsequent position over the same interval,
then issue the return Move. Require exact slot order, pursuit under Guard,
no pursuit under Hold and no uncommanded return during the sampled idle window.
Exact timings, displacement across scenarios, other units' pursuit, later
movement and stock support for friendly escort remain unknown.
