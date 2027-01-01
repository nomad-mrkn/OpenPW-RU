# W1-02 movement and group-arrival parity (v0.7.6-RU)

Lane `W1-02`, branch `lane/w1-02-movement-p01`, baseline `edc7cdff5d1d567a4762d5405cf7777a6a8a36f2` (`v0.7.6-RU`).
Engine `c544bb8307000ad8d9c5e4ae5647cba2297ab933-opw7.1-opw6.697` (built inside this worktree's `./engine`, no shared `bin` junction).
Headless runs use `Game.Platform=Null`, `Launch.Uncapped=true`, `Launch.Seed=45`, `MOD_SEARCH_PATHS` including `mods` and
engine `mods`, and `TEMP`/`TMP`, `Engine.LogDir`, `Engine.ReplayDir`, `Engine.SupportDir` under this worktree's `.runtime`.

This document preserves the prior lane's static analysis and baseline measurements.
For the Codex rerun, see `.runtime/out/REPORT.md`, `.runtime/out/receipt-codex.json` and
`.runtime/out/movement/verified4/summary.json`. The executable analysis below was not independently repeated.

## Reference pins and edition equivalence

- EN executable: `Pw.exe` file SHA-256 `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5` (`D:\PW\game-src\Pw.exe`).
- RU executable: `Pw.exe` file SHA-256 `15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d` (`D:\games\Primitive-Wars-RU\Pw.exe`).
- Archives: `Jw2_06.trc` EN `57697f38...` vs RU `8c102e86...`; `Jw2_09.trc` EN `d413b301...` vs RU `0d808f18...`;
  `Jw2_14.trc` (`1eb6dfa7...`) and `Jw2_16.trc` (`997ba2a0...`) are byte-identical whole files EN == RU.
- All 170 `.chr` records have byte-identical movement fields EN == RU: `0x17c` (movement class), `0x360..0x38c`,
  walk steps `0x3cc..0x13d0`, group lengths `0x13d4..0x1404`, frame sequences `0x140c..0x2210`, block starts/facing offset `0x2248..0x2410`
  (170/170 matched by SHA-256 in `trc/Jw2_09` and `trc-ru/Jw2_09`; `Buildman.chr` differs only at name bytes `0x10c..0x114`).
- In `Jw2_06` across all 48 scenarios, `OBC`, `MAP1`, `MAP2`, `MAP3`, `P_MAP`, `P_PLAYE`, `P_UB` are 48/48 byte-identical EN == RU,
  and the binary `AI` members are zero. `P_SCRIP` locations (`0x3c638`), teams (`0x38948`), and numeric condition/action arguments
  of in-use triggers are identical EN == RU (one difference: E02 trigger 5 action 1 text/string bytes, not numeric targets).
- Converted map geometry: all 27 skirmish `map.yaml`/`map.bin`/`terrain.bin` files are byte-identical EN == RU. Campaign `map.yaml`
  differs only in localized `Title` and `PwBriefing` text (`map.bin` terrain identical).
- Consequence: EN and RU movement geometry, unit placement, `.chr` speeds, AI scripts and `P_SCRIP` movement numbers are the same.
  Headless runs below confirm identical candidate trajectories and sync hashes EN == RU when scenarios and seeds match.
  Live stock P01 runs used localized briefing flow, so fresh paired stock captures are specified per edition in `LIVE-PROTOCOL.md`.

## 1. Movement code-path inventory

### Engine (`engine/`)

- Unit locomotion trait: `OpenRA.Mods.Common/Traits/Mobile.cs` (`MobileInfo.Speed` integer hundredths of WDist per world tick,
  `MovementSpeedForCell` at line 762 multiplies `Locomotor.MovementSpeedForCell` and `ISpeedModifier`s, `TurnSpeed`, subcells,
  `IWrapMove.WrapMove` hook, `IIssueOrder`/`IResolveOrder`).
  - `IResolveOrder.ResolveOrder` (`Mobile.cs:937`) handles `Move` with `Move(self, cell, WDist.FromCells(8), ..., evaluateNearestMovableCell: true)`.
  - `MoveTo(CPos, int nearEnough = 0, ...)` (`Mobile.cs:628`) wraps `WDist.FromCells(nearEnough)` — the `8` argument is **8 cells**, not pixels.
- Native movement activity: `OpenRA.Mods.Common/Activities/Move/Move.cs` (`Move`, `MoveFirstHalf`/`MoveSecondHalf` interpolation).
  - Fork's `PathSearchOrder = [BlockedByActor.Immovable, BlockedByActor.None]` (`Move.cs:34`): first path ignores other units so
    groups file through narrow passes instead of splitting to long detours.
  - `nearEnough` (`Move.cs:271`) is consulted only when the next path cell is blocked: it lets a unit give up early when within
    `cellRange` (`nearEnough.Length / 1024`) cells and the blocker cannot nudge/repath (`path.Clear()`).
  - Blocked wait uses `LocomotorInfo.WaitAverage` and convoy hold state (`ConvoyVersion = "pw-convoy-version"`).
- Pathfinding and locomotors: `OpenRA.Mods.Common/Traits/World/PathFinder.cs`, `HierarchicalPathFinder.cs`, `Locomotor.cs`,
  `OpenRA.Mods.Common/Traits/World/HierarchicalPathFinderOverlay.cs`, YAML `Locomotor` mixins in `mods/pw/rules/world.yaml`
  and `mods/pw/rules/defaults.yaml` (`^FootMovement`, `^HeavyMovement`, `^WheeledMovement`, `^HoverMovement`, `^AirMovement`).
- Order generation / GUI input path: `engine/OpenRA.Mods.Common/Widgets/WorldInteractionControllerWidget.cs` `ApplyOrders`
  calls `world.OrderGenerator.Order(world, cell, worldPixel, mi)` (`worldPixel` in original pixels, 32 per cell, `WDist = px*32`)
  and `world.IssueOrder(o)` -> `OrderManager.IssueOrder` -> `localOrders` -> network frame (`NetFrameInterval = 3` in `mods/pw/mod.yaml`)
  -> `UnitOrders.ProcessOrder` -> `IResolveOrder` traits on actor. `OrderLatency` for `default` speed is 4 network frames
  (`mods/pw/mod.yaml` `GameSpeeds`).
- AI skirmish group movement: engine `SquadManagerBotModule` (Easy/Medium assault states), `AttackMoveActivity`
  (`engine/OpenRA.Mods.Common/Activities/Move/AttackMoveActivity.cs`), `Follow`, `MoveWithinRange`, `MoveAdjacentTo`.

### Mod (`OpenRA.Mods.Pw/`, `mods/pw/scripts/`, `mods/pw/rules/`)

- Custom locomotion traits (`OpenRA.Mods.Pw/Traits/`):
  - `PwGroundStride.cs` (`IPwStride`, `IResolveOrder`): CHR pixel-step stride for direct single-unit `Move` orders with
    `ExtraData == 0`, `ExtraActors == null`, not queued, standard speed, explored goal, `PwWorkerWaypoint.Find` straight/short route.
    `Step` uses `East`/`Southeast` or explicit 8-heading arrays (`North`..`Northwest`); steps every `PwTime.TicksPerOriginal` (= 2)
    world ticks. Stops when overshooting (`Distance` = `max + min/4` in px, `< 32` px check at line 324); otherwise falls back to
    `mobile.MoveTo(..., 8, evaluateNearestMovableCell: true)`. `ResolveOrder` rejects any order with `ExtraData != 0` or `ExtraActors != null`
    (line 121) — this excludes both `PwGroupMove` (`OwnSpot = 1`) orders and shared-cell `ExtraActors` pairs from stride.
  - `PwWorkerSpacing.cs` + `PwWorkerWalk.cs` (partial): `TryWalk` for encoded `PwWorkerTarget` orders (`ExtraLocation.Layer == 1`,
    `ExtraData` group id), CHR step table indexed by `counter % WalkFrames` every 2 world ticks, separation states `1 -> 72 -> 73 -> 1`,
    overlap `Separate` on shared cell, `AlignStart` wrapper for native `Move`/`MoveAdjacentTo`/`Follow` when `pixelPosition` set.
    `IdleFrames` drives idle `counter` advance (`AdvanceIdle`) and `PwGroundStride` idle phase modulo in `Route` (lines 200-201).
  - `PwAirStride.cs`, `PwTakeOff.cs`: air stride and landing/takeoff movement.
  - `PwDiagonalSpeed.cs` (`ISpeedModifier`): interleaves percentage modifiers to approximate cardinal/diagonal `.chr` mean speeds
    on native `Mobile`/`Aircraft` movement (`StandardSpeed` in stride traits ignores `PwDiagonalSpeed` and requires all others = 100).
  - `PwMoveFinish.cs`: after a `PwGroupMove` `OwnSpot` move stops short, retries `mobile.MoveTo(spot)` from idle every
    `RetryInterval` (`PwTime.Ticks(5)` = 10 world ticks) up to `MaxTries = 20` times within `MaxDistance = 12` cells.
  - `PwContactPush.cs`, `PwWorkerBody.cs`, `PwInfantryBody.cs` (animation clock; `IPwStride.Frame` selects walk frame when striding).
  - Approach/pursuit locomotion: `Activities/MeleeAttack.cs`, `Activities/PwRangedPursuit.cs` (`PwGroundStride.Approach`, `PursuitFrame`),
    `Activities/Patrol.cs`, `Traits/PwHunter.cs`, `Traits/PwPatrol.cs`, `Traits/PwContactPush.cs`.
- Group/formation orders (`OpenRA.Mods.Pw/Orders/`):
  - `PwUnitOrderGenerator.cs` (mod `DefaultOrderGenerator` in `mods/pw/mod.yaml`): item targeting first; single selected stride
    unit keeps exact click pixel (`Target.FromPos`, `ExtraData = 0`); `WorkerCrew` (3..6 orders -> 2..5 workers of same info)
    routes to `GroupMoveOrders` + `PwWorkerTarget.Apply`; all other group moves go to `PwGroupMove.Spread`.
  - `PwGroupMove.cs`: `Spread` assigns one distinct cell per unit (`OwnSpot = 1` in `ExtraData`) via ring search `Spots` around
    target (max radius 12, `Passable`/`Free` checks, sorted by squared distance from target), rank-sorted north-to-south, west-to-east
    to reduce crossing. `PwMoveFinish` then tries to walk units that stopped short to their spot.
  - `PwWorkerTarget.cs`: `Apply` encodes per-unit pixel goal offsets from `Expand` into `ExtraData`/`ExtraLocation` for 2..5 same-type
    workers with `SharesCell`; pairs two workers per cell with `ExtraActors`.
  - Other order generators (`PwAttackMoveOrderGenerator`, `PwPatrolOrderGenerator`, `BuildAtCellOrderGenerator`, etc.).
- AI assembly / group arrival (`OpenRA.Mods.Pw/Traits/BotModules/`):
  - `PwAssaultBotModule.cs` (skirmish medium assault helper): `Waiting` = `arrivals < members && updates <= 8`, radius
    `32 * (squad.Units.Count / 2 + 8)` pixels (`PwAssaultBotModule.cs:115-129`).
  - `PwCampaignBotModule.cs` (campaign AI attacks): `ATTACK_MOVE` setting (default 70), gathering point via `PwGatheringPoint.Assembly`,
    radius `32 * (squad.Count / 2 + 8)` (`:848`), waits via `PwAssaultBotModule.Waiting` (`:858`), distant idle members re-ordered (`:879`).
  - `PwGatheringPoint.cs`: ground route window (`ATTACK_MOVE` %) and spiral clearance scoring (`OPW-60-waypoint.md`).
- Campaign scenario scripts: `mods/pw/scripts/campaign.lua` runs `P_SCRIP` triggers converted by
  `OpenRA.Mods.Pw/AssetInstaller/Campaign.cs` (`MissionLua`, `Campaign.cs:788-878`) into `mission.lua`.
  - Trigger loop `RunTriggers` (`campaign.lua:458`) runs on even `WorldTick` (`DateTime.GameTime % PwTime.TicksPerOriginal == 0`),
    with `Now = PwTime.Now = WorldTick / 2` (original ticks). Conditions 14/16 and actions 10/16/24 live in `campaign.lua:241-435`.
- Arrival tick accounting summary: original game logic runs at 71 ms ticks (`[0x54ab90]` incremented at `0x456a5f` before AI and
  unit updates). OpenPW runs 2 world ticks per original tick (`PwTime.TicksPerOriginal = 2`, `WorldTick` in `DateTime.GameTime`).
  Engine network order frames advance every `NetFrameInterval` (3) world ticks with `OrderLatency` (4 net frames on default speed;
  3 on `test` speed), so orders submitted from GUI or `world.IssueOrder` resolve on network-frame boundaries, not immediately on
  the submission tick. `PwTest.MoveOrder` / Lua `actor.Move` bypass `OrderManager` network frames (resolve/queue immediately).

### Parity docs checked (`docs/re/OPW-67-parity.md`)

`OPW-67-parity.md` has no unit locomotion or OPW-40g P01 row. Movement-adjacent rows it references:
- Row 14 (campaign hunting/assembly/research, `67s`): assembly routing by target kind, radius `32*(count/2+8)`, 8-cycle timeout;
  open items include assembly approximations. `OPW-60-waypoint.md` notes campaign assembly "does not reproduce the original
  full-member arrival counter" and `OPW-59-parity.md` row 14 notes "Air groups can leave the gathering point. Exact paths and
  later P01 waves still differ."
- Row 24 / rows 22-24 (skirmish defense/hunting/assembly, unchanged from OPW-66 in `OPW-67-parity.md`): original `0x421561`/`0x420eab`
  assembly arrival within `32*(floor(count/2)+8)` px (`0x421587` radius, `0x4178a0` result 1 readiness check), departure on full
  count or counter > 8 (`OPW-60-waypoint.md`). Candidate `PwAssaultBotModule` approximates readiness with idle checks and uses
  `updates <= 8` counter semantics (`Waiting`).
- `P01` in `P_SCRIP` (Primitive scenario 01) has **zero** `P_SCRIP` movement triggers (0 actions 10/16/24/29, 0 conditions 14/16).
  The P01 "first group gather" seen in campaign observations is **campaign AI squad assembly** (enemy bot squads), not a `P_SCRIP`
  order. Separately, the OPW-40g "P01 squad movement" check is a player right-click of three placed BuildMen (`Unit35`, `Unit38`,
  `Unit55`). Both are measured/reported below.

## 2. Original static ground truth (disassembly, verified EN and RU byte-identical at same VAs)

All VAs below are identical byte-for-byte in EN `Pw.exe` (`11d67294...`) and RU `Pw.exe` (`15c94cd5...`) (checked for 14 code entry
points plus tables `0x564fb0`, `0x564ce0`, `0x461cb8`). Disassembled with Capstone 5.0.7 from read-only file copies.

### Original tick order and order pipeline

- Main timed loop `0x456a17..0x456ac3`: compares elapsed ms / `[0x567698*4 + 0x563ac4]` against `[0x563ac0]`; on new tick interval:
  `0x46ac10`, `inc [0x54ab90]` (`0x456a5f`), `0x417680` (AI/managers), `0x460d91` (all units), `0x460d00`, `0x462a30`, `0x47aaf0`
  (projectiles), `0x4675b0` (sight), etc.; `0x468b00` called at `0x456ac9` on every loop pass; `0x404490` (`P_SCRIP` triggers)
  called inside `0x468b00` at `0x468bab`.
- Unit update `0x45d230` (shared by all 96 unit types via `0x460df4` table; buildings `>=96` use `0x456c00`):
  `0x461b37` (pending order intake) -> timer/flag updates -> `0x45cf94` movement step (class 3 calls `0x45d0c1`; class 1 buildings skip)
  -> `call [[unit+0x60 & 0xffffff]*4 + 0x564ce0]` (current state handler). Early exit only on `+0xa0 & 0x20060` (plus `0x10000000` death flag
  handling); `0x80` hidden bit alone does not skip the top-level loop.
- Pending order fields: `+0x84` order kind, `+0x88` target slot, `+0x8c` target x px, `+0x90` target y px. `0x461b37` checks
  `+0x84 != 0` and gate `0x461bd0` (blocks on `+0x10c != 0`, `+0x60 & 0x50000000`, `+0x9c & 0x10`, `+0xa0 & 0x8020062` which
  includes hidden `0x80`, and state/kind special cases). If gate passes: copies to active order fields (`+0xe4`, `+0xd8..+0xe0`,
  movement target `+0x68/+0x6c/+0x70`), calls `0x461c83` (`jmp [kind*4 + 0x461cb8]`), then zeroes `+0x84`. If gate blocks
  (e.g. hidden `0x80`), pending `+0x84` is **retained** and executes on a later tick when unhidden (matches `D05` observation in
  `OPW-48n`: hidden Blue Elves "appeared and moved on their earlier order").
- Order kinds (`map.md` `4 move, 5 attack-move, 6 build`, `0x461cb8` handlers):
  - Kind 4 -> `0x461e34` sets state `+0x60 = 0x14` (20). State 20 handler `0x45dc75` calls `0x45bf80` (path setup), sets state `0x15`
    (21) when `+0x68 == 0` and falls into state 21 handler `0x45dcbd`.
  - Kind 5 -> `0x461e46` sets state `0x1c` (28, attack-move; handler `0x45de39` checks target and moves/engages). GUI/unit order flag
    `0x20` in `.chr +0x1ec` also selects attack-move from right-click (`0x417b70` chooses kind 4 vs kind 5 by `+0x58 & 0x20`).
- Path setup `0x45bf80` / `0x45c06b` (A* `0x48f9d0`):
  - Clamps final goal `+0x74/+0x78` to `[0, mapCells*32 - 32]`; stores waypoint `+0xc8/+0xcc` as next path cell centre (`cell*32 + 16`);
    keeps exact final pixel target in `+0x6c/+0x70` (`+0x74/+0x78`).
  - Randomizes counter `+0x64` via `0x4694d0` when `stateFlags[current_state] & 2` is clear (`0x45c013`).
- Step and arrival in state 21 (`0x45dcbd` -> `0x45c10f`, vector lookup `0x45d1a0`):
  - Increments counter `+0x64` and wraps at `.chr` group 1 length (`[chr + 0x13d8]`, read via folded base `0x678620 - 0x677248 = 0x13d8`).
  - Reads step `(dx, dy)` directly from `.chr` `0x3cc + (facing-1)*0x200 + counter*8` (not via `0x140c` sequence) for facing `+0xa8`.
  - Distance `0x459510` = `max(|dx|, |dy|) + (min(|dx|, |dy|) >> 2)` (exact match to `PwWorkerSpacing.Distance`).
  - Overshoot test: if candidate next position moves away from current waypoint (`dist_before < dist_after`), resets waypoint to final
    goal and tests `distance(cur_pos, final_goal) < 0x20` (`< 32` px, unsigned `cmp eax, 0x20; jae` at `0x45c1b7`). If `< 32` px:
    returns `0` -> `0x45dcbd` stores pos to `+0xd0/+0xd4` and jumps `0x461ad0` (pop next queued order from `+0x124/+0x128..` ring of 10
    entries, or `0x461d57` idle state 1). Otherwise re-paths via `0x45bf80`.
  - Within same 32x32 cell: updates `+0xb8/+0xbc` directly; crossing cell boundary: checks class passability (`0x45cae0`) and handles
    blockers via table `0x564af0` (separation/neighbor response paths `0x45cff8` etc. documented in `movement.md`).

### `P_SCRIP` movement and arrival handlers vs prior docs

- Trigger runner `0x404490`: cleans 32 teams first — for `i = 0..19` if `slot != 0` and unit `+0xa0 & 4` (dead), sets slot entry to `0`
  and decrements team `+0x28` (`tcount`). Skips trigger if `inuse (+0x1bce) == 0` or `done (+0) == 1`. Runs condition `0x404650`,
  action `0x405170`, then checks `byte [t+1]` (repeat byte): if `== 1`, leaves trigger not done; otherwise sets `byte[t] = 1` and
  `[t+0x1bca] = [0x54ab90]`. All 696 in-use triggers across 48 scenarios have initial `(done, repeat) = (0, 0)` in `P_SCRIP`.
- After running `0x404490`'s dead-slot cleanup once on static `OBC`+`P_SCRIP`, `tcount == count(nonzero slots)` for every team except 4
  (`P09` team 5 `19 vs 14`, `P10` team 3 `7 vs 5`, `P12` team 4 `28 vs 20`, `P12` team 8 `21 vs 20`). None of those 4 teams is referenced
  by action 16 or action 24 (all four action-16 teams — D06 team 0, P07 team 1, P10 team 0 — and three action-24 teams satisfy `tcount == nz`).
- Action 10 (`0x4058f5`):
  - Args: `param = aa[0]` (`action+8`, Lua `a[1]`), `team = aa[1]` (`action+0x25c`, `a[2]`), `loc = aa[2]` (`action+0x4b0`, `a[3]`).
  - Computes `cx = (x1+x2)` signed `/2` (`cdq; sub; sar 1`), `cy` likewise. Loops `i = 0..19` over team `+0x2c` skipping `slot == 0`
    (does not filter hidden `0x80`), calls `0x406e80(unit, param, cx, cy)` (4 stack args). `0x406e80` skips dead units, switches `param` 0..5:
    `param 0`: `code 0xae` (kind 4) only if `!(stateFlags[activity] & 2)`; `param 1`: `code 0xaf` (kind 5) only if `!(stateFlags & 4)`.
    Writes `+0x84 = code - 0xaa`, `+0x88 = 0`, `+0x8c = cx`, `+0x90 = cy` (pending order consumed next unit tick, no intermediate Stop).
    `stateFlags` (`0x564fb0`): state 1 idle `0x1`, state 20 `0x2`, state 21 walk `0x2`, state 28 attack-move `0x4` (so plain-move param 0
    does not override walking/busy states with bit 2; attack-move param 1 does not override state 28, but does override plain walk state 21).
  - In `P_SCRIP` campaign data: 25 in-use action 10 triggers (`param 0`: 17, `param 1`: 8; only params 0 and 1 occur).
- Action 16 (`0x405b49`):
  - `team = aa[0]` (`a[1]`), `loc = aa[1]` (`a[2]`). `tcount = [team+0x28]`; if `tcount <= 0` (`0x405bcf cmp 0; jg` else `jmp 0x406985`)
    leaves `byte[t+1]` untouched. Because initial `+1` is 0, an initially empty team marks done; a team whose `tcount` drops to 0 while
    already repeating (`byte[t+1] == 1`) stays repeating (`rep` unchanged).
  - Loops `i = 0..19` over slots, only `slot != 0` check (no hidden or dead flag check inside loop; dead slots already zeroed by `0x404490`):
    writes `+0x84 = 4` (kind 4 move, not attack-move), `+0x88 = 0`, `+0x8c = cx`, `+0x90 = cy` **on every call**, and sums `+0xb8` and `+0xbc`.
  - Computes centroid `sumX / tcount`, `sumY / tcount` via `idiv` (`0x405ccd`, `0x405ce1` — integer truncation toward zero), sets camera
    scroll toward centroid via `0x4709f3(edx=meanX, ebx=meanY)` (writes `[0x54ab94]`/`[0x54ab98]`), sets `byte[t+1] = 0` if centroid inside
    inclusive rect else `1`.
  - In-use counts across 48 scenarios: action 10 = 25, action 16 = 4 (`D06` t3 team 0 loc 1; `P07` t2 team 1 loc 1; `P10` t5 team 0 loc 1;
    `P10` t6 team 0 loc 0), action 24 = 3 (`T12` t2 team 0 loc 1; `T12` t3 team 3 loc 1; `D12` t3 team 0 loc 0), action 29 = 0;
    condition 14 = 30, condition 16 = 2 (`E03` t10, `P09` t13). Action 16 targets are plain move kind 4.
- Action 24 (`0x4062f1`): teleport by offset — computes integer `idiv` centroid of non-zero slots divided by `tcount`, integer location
  centre `(x1+x2)/2`, `dx = locCx - meanX`, adds `dx, dy` to each non-zero slot's `+0xb8/+0xbc` and sets `+0xc0/+0xc4 = new & ~31` (cell-aligned).
  If `tcount <= 0` skips. Candidate `campaign.lua` `[24]` already teleports via `Warp` (left unchanged; its `TeamCentre` float/team filter
  differences are noted as open, not changed in this lane because no action-24 team has `tcount != nz` and existing test passes).
- Conditions 14 (`0x404c04`) and 16 (`0x404d88`): test `slot != 0`, skip `+0xa0 & 4` (dead), read `+0xb8/+0xbc`, inclusive rect bounds,
  condition 16 counts up to `ca[0]` (`>=` threshold). Neither checks hidden `0x80` nor `IsInWorld`. Because boarding and action 23 set
  `0x80` without setting dead bit 4, static code would test those slots' `+0xb8` — but passenger position updates and live parity conflict
  with `campaign-transport-test` / `OPW-48n` ("Location checks still need an actor on the map"). Left unchanged; see `LIVE-PROTOCOL.md` L5.

### `.chr` stride tables and YAML audit

Original walk steps are indexed directly by counter modulo group-1 length (`0x13d8`) (`0x45d1a0`, `0x45c10f`). Audit of all 96
unit slots (excluding 21 `Null.chr` empty slots) against resolved mod `PwGroundStride` YAML (`locomotion.yaml` + `units.yaml` inheritance):

- Matched 19 actors with `PwGroundStride` data: all `East`/`Southeast` step lengths and values match `.chr` counter tables where present
  (Tyranos 8-direction tables match all facings; the only `SE` component note on Tyranos is expected because `steps` non-null uses full `(x,y)` pairs).
- Found two `IdleFrames` mismatches:
  - Base `primitive-soldier` (`.chr` slot 3): `0x13d4 = 24`, group 0 sequence `0,0,1,1,...` (24 steps), `stand` sequence `Length: 24`, YAML `IdleFrames: 24` — consistent.
  - `primitive-soldier-fire-arrow` (slot 11) and `primitive-soldier-venom-arrow` (slot 12): `.chr` `0x13d4 = 12`, group 0 sequence `0..11`
    (12 distinct frames), `stand` `Length: 12` — but both inherit `IdleFrames: 24` from base Soldier. In `PwGroundStride` `IdleFrames` wraps
    `idle` mod 24 and `idle >= East.Length(12)` forces `frame = 0` for half the idle cycle, while `PwInfantryBody` runs the 12-step `stand` sequence.
- `PursuitFrame` is used by `PwRangedPursuit.cs` (not dead). `tyrano-rhamphos` has 1-entry pursuit stride (`PursuitOnly: true`, intentional).
- 36 mobile unit types (e.g. `primitive-giant`, `primitive-chief`, `elf-blueelf`, `demon-devil`, `demon-kelpa`, many wildlife) have no
  `PwGroundStride` at all and always use native `Mobile` + `PwDiagonalSpeed` average-speed approximation. Changing 36 unit types to stride
  locomotion is architectural, not surgical; left open for owner decision with `.chr` step tables available.

### AI tables and `P_SCRIP` strings

- `Jw2_14` (`Ai_00.txt`) and `Jw2_16` (384 campaign AI scripts) are byte-identical EN == RU (`OPW-47b`/`campaign-ai.md` also verified;
  `OPW-67q` verified `0x6773e4` scan radii EN/RU byte-equal). `campaign-ai.md` verified race tier tables `0x5476f4`/`0x547734`/`0x547794`,
  detectors `0x5477e4` (`[5,22,38,51]`), counters `0x547b28`, siege `0x549328` against `mods/pw/rules/campaign-ai.yaml`. `text.md` AI turn
  cadence is 128 original ticks per computer player vs candidate campaign bot 30 original ticks (documented open approximation, not changed here).
- Action 1 duration in original (`0x4052d4..0x4052eb`): `strlen(action+0x58)` via `0x49d610` (byte length) `>> 1` `+ 0x50` (80).
  Candidate `Campaign.cs` computes `raw.Length / 2 + 80` on decoded .NET string. Checked all in-use action 1/13 strings in all 48 scenarios
  for both EN (CP949 decode) and RU (CP1251 decode): `strlen/2 + 80 == raw.Length/2 + 80` for **100%** of instances (two EN strings contain
  CP949 double-byte characters giving 1-char length difference — `T07` t4 325 vs 324, `T08` t1 353 vs 352 — both odd byte lengths so integer
  `/2` result is identical). No converter change needed; a speculative "fix" here would change nothing and was avoided.

## 3. Deterministic headless harness and measurements

### Harness (`tools/tests/MovementParityProbe/`)

- `MovementParityProbe.csproj` + `StartupHook.cs` (`DOTNET_STARTUP_HOOKS`, modelled on `CampaignRoutes`/`PwNavigation`):
  samples on `Game.RunAfterTick` once per advanced `WorldTick` (never re-queuing inside `world` frame-end drain loop), issues real orders
  via `world.IssueOrder` (`OrderManager` -> recorded into `.orarep` by engine recorder) and real GUI right-click orders via
  `world.OrderGenerator.Order` + `world.IssueOrder` (exact `WorldInteractionControllerWidget.ApplyOrders` pipeline), or direct
  `Order` moves via `world.IssueOrder`. Writes `trace.csv` (per-world-tick positions in WDist and stock-equivalent pixels, cells, idle,
  activity type name, stride frame), `orders.csv` (order log with issued world tick and target), `meta.json`, and periodic flushes.
- `run.py`: builds hook into `--out/hook` (no shared bin), launches one fresh process per scenario with `Game.Platform=Null`,
  `Launch.Uncapped=true`, `Launch.Seed=45`, `Engine.SupportDir` for converted EN (`D:\PW\game-src` assets) or RU
  (`D:\games\Primitive-Wars-RU` assets) content, `Engine.LogDir` and `Engine.ReplayDir` inside `--out`, `MOD_SEARCH_PATHS` and
  `TEMP`/`TMP` inside `.runtime`. Computes metrics identically on stock fixture traces and candidate traces, plus EN/RU and repeat determinism checks.
- Stock offline reference used for paired comparison: `D:\PW\primitive-wars-goal\tests\data\movement_run41_crowd_oracle.json`
  (read-only; LF SHA-256 `9444dd09de577a0d4f946826a968e47ccf4e8318772ffa42c037982b9f1ba3a5` verified at runtime; process in-memory
  image SHA-256 `4c7fb83f...` asserted; `state_offsets` map fields `a[3]` state, `a[9:11]` position px, `a[1]` type, `a[2]` owner).
  Original campaign references also read: `Jw2_06` `P_SCRIP` / `AI` / `P_MAP` / `P_PLAYE` / `OBC`, `Jw2_14`/`Jw2_16` AI scripts,
  `Jw2_09` `.chr` movement tables (EN and RU), disassembled `Pw.exe` EN and RU.

### Maps and scenarios

Three stock map bases, run on EN and RU seed 45 (2 repeats each; 36 runs per sweep):

1. `primitive-01` (P01 campaign map; EN and RU geometry `MAP1/2/3`/`OBC` identical; P01 `P_SCRIP` has no movement triggers):
   - `p01-gui3`: natural converted starts; real GUI right-click (`PwUnitOrderGenerator` -> `WorkerCrew` -> `PwWorkerTarget`) of `Unit55`, `Unit38`, `Unit35`
     to stock-equivalent click `(2419, 2624)` (OpenPW `worldPixel (2451, 2656)`, cell `(76,83)`).
     Note: `PwWorkerTarget.Expand` offline check on exact stock starts gives exactly stock's three assigned formation targets
     `(2402,2607), (2424,2607), (2402,2625)` in `ActorID` order `[Unit55, Unit38, Unit35]` — `Expand` formula itself is pixel-exact here.
   - `p01-gui3-aligned`: same right-click with the three workers snapped to exact stock `+0xb8` start pixels before order
     (eliminates OpenPW's documented cell-centre placement rounding). Produced identical sync hash and metrics to `p01-gui3`.
   - `p01-shared6` (Run 41 B paired): 6 placed units (offsets `25520, 17632, 16240, 59392, 26448, 17168` -> slots `55, 38, 35, 128, 57, 37`,
     mixed BuildMan/Chief/PowerMan types) given individual `Move` orders to exact pixel `(2450, 2600)` at stock relative order ticks,
     starts aligned to stock pre-order positions.
   - `p01-neck3` (Run 41 C paired): 3 BuildMen (`16240, 17632, 25520`) ordered to pixel `(1904, 2832)` near narrow neck at stock relative ticks.
   - `p01-redirect` (Run 41 D paired): head-on pass and redirect (`16240` redirected at stock tick 301).
2. `2-one-vs-one` base map (Jungle skirmish map, EN == RU terrain):
   - `pathing-observe`: unmodified `pathing-test` (installer map on `2-one-vs-one`) observed passively; its own `test.lua` runs the 12-Powerman
     ramp group via Lua `u.Move` and finishes itself (`Test.Pass`, world tick 802, sync hash `954456391`).
   - `ramp-gui12`: 12 spawned Powermen at `pathing-test` spawns `(29 + i%4, 23 + i/4)` on `2-one-vs-one`, real GUI group right-click to
     cell `(22,15)` (`PwGroupMove.Spread` `OwnSpot` orders). Map explored for test owner (`Shroud.ExploreAll`).
   - `ramp-order12`: identical 12 spawns given individual `Move` orders to the same single cell `(22,15)`.
3. `4-the-x-cross` (Dungeon tileset skirmish map, EN == RU terrain):
   - `cross-mixed8`: 4 Powermen + 4 Soldiers spawned in clear block in main walkable connected component, GUI group right-click to a
     clear block 12-24 cells away in same connected component.

Metric definition: `last_disp` = last original-tick position change with at least 30 stationary original ticks following it inside
the window; `spread_last_disp` = `max(last_disp) - min(last_disp)` in original ticks (`1 tick = 71 ms` on stock time scale); pair spacing
is Euclidean center distance (`32 px = 1 cell` stock, `1024 WDist = 1 cell` candidate).

### Measured results (v0.7.6-RU baseline `edc7cdf` vs retained stock)

All 36 baseline runs exited 0; all `.orarep` replays and `orders.csv`/`trace.csv` saved under `.runtime/out/movement/baseline/runs/`.
Every scenario was 100% deterministic across 2 repeats (`sync_hash_equal = true` and byte-identical `trace.csv` SHA-256 in all
18 scenario×locale pairs) and **EN == RU on all 9 scenarios** (`final_sync_hash` and `trace.csv` SHA-256 identical EN vs RU on every scenario).

| Scenario (map) | Metric | Stock reference | Candidate v0.7.6 baseline | Delta / note |
|---|---|---|---|---|
| `p01-gui3` / `p01-gui3-aligned` (`primitive-01`, OPW-40g 3 BuildMen) | Last-displacement spread (orig ticks) | 3 (`0.213 s`, `run41a_retry`) | **3** (`0.213 s`) | 0 ticks — v0.5-RU's `1.332 s` spread is gone on v0.7.6 |
| same | Continuous idle completion spread (orig ticks) | 19 | 23 | +4 ticks (OPW-40g `stock-5` had `1.633 s` = 23 ticks) |
| same | Mean pair spacing initial / peak / settled (cells) | 3.660 / 5.068 / 0.815 | 3.589 / 5.068 / 0.897 | settled +0.082 cells (~2.6 px); natural starts peak matches |
| same | Trajectory RMSE (cells, order / first-move aligned) | — | 0.227 / 0.155 | within 1 cell on 100% of compared ticks |
| `p01-neck3` (P01 neck point `(1904,2832)`) | Last-displacement spread (orig ticks) | 10 (`run41c_retry`) | 17 | +7 ticks; candidate clusters tighter at rest |
| same | Settled mean pair spacing (cells) | 1.112 | 0.427 | -0.685 cells (stock separated wider around target) |
| same | Trajectory RMSE (cells, order / first-move aligned) | — | 0.744 / 0.776 | route choice diverges (max straight dev differs per unit) |
| `p01-shared6` (P01 shared pixel `(2450,2600)`, mixed types) | Last-displacement spread (orig ticks) | 26 (`run41b`) | **69** | **+43 ticks (+3.05 s)** — large group-arrival timing spread |
| same | Settled mean pair spacing (cells) | 1.468 | 1.199 | -0.269 cells |
| same | Trajectory RMSE (cells, order / first-move aligned) | — | 2.067 / 2.068 | one worker detours (`maxdev` 4.85 cells vs stock 2.02 on analogous leg) |
| `p01-redirect` (P01 Run 41 D) | Last-displacement spread (orig ticks) | 0 | 2 | +2 ticks; final pair spacing 6.0 vs stock 6.033 cells; RMSE ~0.37 cells |
| `pathing-observe` (`pathing-test` Lua `u.Move` 12 Powermen) | Last-displacement spread (orig ticks) | no stock trace offline | 149 | `pathing-test` PASS (12/12 in radius 3 by original tick 400); peak mean spacing 5.00 cells, settled 2.04 |
| `ramp-gui12` (`2-one-vs-one` GUI right-click 12 Powermen) | Last-displacement spread (orig ticks) | vs candidate single-cell control | 274 (`19.45 s`) | 3 units wander 21-24 cells off straight line with 52-56 cell paths |
| `ramp-order12` (`2-one-vs-one` 12 individual `Move` orders to `(22,15)`) | Last-displacement spread (orig ticks) | — | 68 (`4.83 s`) | 4x smaller spread than GUI right-click on same ramp/spawns |
| `cross-mixed8` (`4-the-x-cross` mixed 4 PowerMan + 4 Soldier GUI move) | Last-displacement spread / settled spacing | — | 66 ticks / 1.859 cells (max 3.162) | 8/8 arrived, deterministic and EN == RU |

Path-choice finding: `PwGroundStride` handles single-unit direct moves with `ExtraData == 0` and `ExtraActors == null`, and
`pathing-test` Lua `u.Move` uses native `Move` (`nearEnough = 0`) directly. A real GUI group right-click either takes
`PwGroupMove.Spread` (`OwnSpot` -> `ExtraData = 1` -> skips `PwGroundStride`, sends native `Mobile.MoveTo` with `nearEnough = 8 cells`,
plus `PwMoveFinish` retries) or `WorkerCrew` (`ExtraActors` on 2 of 3 workers -> skips `PwGroundStride` for paired orders).
`Mobile` native `Move` allows stopping up to `nearEnough` cells short when a next cell is blocked (`Move.cs:271`) and retries via
`PwMoveFinish` every 5 original ticks. That combination, not stride step tables, drives the large ramp group spread and detours
on v0.7.6. Original `.chr` locomotion has per-frame pixel steps and a `< 32 px` final-goal arrival test on waypoints of cell centres
(`0x45c10f`), with separation handled continuously (`0x45cff8` family), not an 8-cell `nearEnough` cutoff plus delayed re-issue timer.

Remaining P01/shared/neck gaps are therefore **not** fixable by a `.chr` table edit: they sit in OpenRA group order routing
(`PwGroupMove` cell-per-unit assignment vs original pixel formation targets `PwWorkerTarget` already computes, `ExtraData != 0`
stride exclusion, `Mobile` `nearEnough = 8` fallback) and AI assembly approximations (`OPW-60-waypoint`, `OPW-67` rows 14/24).
Changing `PwGroupMove` or native `Mobile` group `nearEnough` globally would affect `crowd-test` group-move and head-on jam assertions
without paired stock evidence for 12-unit non-worker groups — deferred to live paired capture (`LIVE-PROTOCOL.md` L1/L2) per lane rule
"fix only divergences proven from the reference data".

## 4. Fixes implemented (reference-proven only)

1. **`mods/pw/rules/locomotion.yaml`** — `IdleFrames: 12` for `primitive-soldier-fire-arrow` and `primitive-soldier-venom-arrow`
   (overriding inherited base-Soldier `24`). Proof: `.chr` slot 11 and 12 `0x13d4 = 12` with sequence `0..11` (EN==RU byte-identical)
   and generated `stand` sequence `Length: 12`; all other 19 stride actors already match `.chr` `0x13d4`.
2. **`mods/pw/scripts/campaign.lua`**:
   - Action 10 `Command` now uses `param` (`a[1]`): `param == 0` -> plain `Move` (original kind 4 at `0x406e80`), `param ~= 0` ->
     `AttackMove` when supported else `Move` (original param 1 kind 5). Uses integer location centre `(x1+x3)/2` signed truncating
     division (`0x40593a`), no `closeEnough = 2` slack (original writes exact centre pixels to `+0x8c/+0x90` with standard kind-4/5
     arrival), and no redundant `actor.Stop()` before `QueueActivity`.
   - Action 16 (`Actions[16]`):
     - Uses non-dead team members (`Team(a[1], "alive")`, includes hidden non-dead members like original `slot != 0` loop after
       `0x404490` dead cleanup; on on-map living teams identical to prior `Team(a[1])`).
     - Computes integer pixel sums and integer truncating `idiv` centroid (`TruncDiv`), matching `0x405ccd`/`0x405ce1`.
     - On empty team (`#members == 0`, corresponding to `tcount <= 0` for these teams where `tcount == nz`), returns
       `Moving[index] == true` so a team that was repeating stays running (`rep` byte untouched in original `0x405bcf` -> `0x406985`),
       while an initially empty team (`Moving` nil) completes (`rep` initial 0 -> done at `0x404627`). Uses `OrderCentre` and
       `Move` with default `closeEnough = 0`.
   - Deliberately NOT changed (documented in `LIVE-PROTOCOL.md` with exact protocols): action 10 `stateFlags` skip gate
     (`0x564fb0` bits 2/4 -> candidate state mapping unproven without live table; L3), per-tick action 16 order re-issue and
     camera-to-centroid scroll (`0x4709f3` side effect; candidate Lua re-issuing `actor.Move` every tick would reset OpenRA activity
     and stutter units without live cadence data; L4), conditions 14/16 hidden/passenger inclusion (conflicts with existing
     `campaign-transport-test` assertion without live passenger `+0xb8` evidence; L5), action 24 `TeamCentre` float filter (no affected
     team has `tcount != nz`; existing assertion passes), and global `PwGroupMove`/`nearEnough` rewrites.

## 5. Tests and verification

### New lane regression test `mods/pw/maps/movement-script-test/`

Self-contained synthetic campaign map (`Tileset: TEST`, `map.bin`/`map.png` copied from `campaign-triggers-test`, 16 checks in `test.lua`).
No existing test files or assertions were edited or weakened; `PwTestGlobal` only gained two read-only accessors
(`CurrentActivityType`, `StrideFrame`).

- **RED on baseline code** (`.runtime/test-results/red2/`, exit 1): exactly **7 of 16** checks failed and 9 preconditions/controls passed:
  - Both equipped Soldiers failed start-frame and first-step `.chr` checks for 12 of 24 phases (`got frame 0`, `got step 8 px` where `.chr`
    phase required `East` frames 1..11 and steps 5/6 px).
  - Action 10 `param 0` failed (`move=false, attack=true` -> used `AttackMoveActivity`); `param 1` control passed.
  - Action 16 integer centroid check failed (`float 1925.333 vs int 1925`, cash stayed `1000`; old code completed 11 original ticks
    later at tick 239 after moving the team unnecessarily).
  - Action 16 wipe check failed (`trigger 120 done` right after kill -> repeat state cleared instead of retained); initially empty
    team control passed.
- **GREEN after fixes** (`movement-script-test` PASS, 16/16 checks):
  - EN seed 45: PASS, world tick `776`, sync hash `-835052102` (`.runtime/test-results/green1/`).
  - RU seed 45: PASS, world tick `776`, sync hash `-835052102` — **EN == RU identical** (`.runtime/test-results/green-ru/`).
- `check-yaml` (`OpenRA.Utility pw --check-yaml`, EN content): exit 0 across **110** maps (109 prior shipping/content maps + 1 new lane map).
- Related existing suites on EN seed 45 after fixes (`green1`): `campaign-triggers-test`, `campaign-transport-test`, `pathing-test`,
  `crowd-test` all PASS (zero weakened assertions). `campaign-triggers-test` still finishes at world tick `6866`; its sync hash moved from
  baseline (expected: action 10 param 0 test fixture and action 16 now follow original order kind/centroid rules while passing every
  original assertion).
