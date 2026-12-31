# OPW-47y: economy offline parity

Lane mode: **OFFLINE** (static record/DB diff plus headless tests written for an
equipped environment; no game launch or desktop input). Branch
`opw47y-economy` from `412665d`.

Receipt: `.runtime/OPW-47y/receipt.json`; independent verifier:
`.runtime/OPW-47y/verify_receipt.py`.

## Ground truth and measured source values

- **Skirmish starting berries.** All 17 unique original `.jw2` maps under
  `D:/PW/game-src/Maps` were parsed (`P_PLAYE 0x144`, `P_SCENA +4`,
  `MAP3`). Sixteen maps give every player **400**; `(4) Jurassic War.jw2`
  gives all four players **1000**. The 17 maps hold **1,487** berry bushes:
  1,473 of 4,000 and 14 of 3,000 (`MAP3` bits 12-27).
- **Campaign starting berries.** The 48 scenarios in OPW-47i
  `campaign.json` hold 1,774 bushes (219 to 60,000). P01 keeps the local
  player's **1000** and the seven AI players' **500** (`playerSlots[].berries`),
  already exported by `Campaign.cs` as `Mission.Cash` and applied by
  `scripts/campaign.lua`.
- **Workers (`Jw2_09`, raw CHR + OPW-47i `types.json`).** All four workers
  cost 100, use 1 population, train in 160 original ticks, and have HP 100/90/
  100/90. Work sound steps (`0x245c`) are Buildman 14, Wizard 5, Dinos 21,
  Insect 21. The gathering upgrade (`upgrades.json` internal ids 0, 11, 20,
  31) adds **4** berries per trip, costs 800/800/600/800 and takes 960 ticks.
  The Wizard walk table (`Jw2_09[16]` at `0x3cc`/`0x5cc`) gives Cardinal
  **7200** and Diagonal **5657**, not the previous 7192/5646.

| Race | Worker | Slot | Cost | Build ticks | Pop | HP | Attack | Armour | Work sound | Walk Card/Diag | Upgrade cost/ticks/+4 |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|---|
| Primitive | `primitive-buildman` | 0 | 100 | 160 | 1 | 100 | 10 | 0 | 14 | 8000 / 6788 | 800 / 960 |
| Elf | `elf-wizard` | 16 | 100 | 160 | 1 | 90 | 9 | 0 | 5 | 7200 / 5657 | 800 / 960 |
| Tyrano | `tyrano-dinos` | 32 | 100 | 160 | 1 | 100 | 11 | 0 | 21 | 8000 / 6788 | 600 / 960 |
| Demon | `demon-insect` | 48 | 100 | 160 | 1 | 90 | 10 | 0 | 21 | 8000 / 6788 | 800 / 960 |

  Candidate YAML stores build durations in world ticks (2 x original:
  workers 320, upgrades 1920); the other numbers match the original directly.
- **Berry flight (`JW2_11` slot 16 `Berry_fly.ma`, OPW-47n).** Both editions
  are 30,081 bytes; header: 56 total frames = 40 caster + 16 flight + 0
  effect, blit modes 4/9/0, flight sequence frames 40..55, palette SHA-256
  `84dd6158604c1eefad17ff71362f309b244c481f44e9481a267d3451930ec11c`.
  `docs/game/rules.md` gives the original speed as 4 px per tick; with 32
  WDist per pixel and two world ticks per original tick that is 128 WDist per
  original tick or 64 WDist per world tick.
- **Bush art.** Thresholds from `docs/formats/map.md` / `FUN_0045bb14`:
  frame 0 at >=1500, frame 1 at 1000-1499, frame 2 at 500-999, frame 3 below
  500; `idle` has four frames. One worker per bush (`MaxGatherers: 1`); the
  held-bush search is an 11 x 11 cell block (5 cells either side,
  `0x45ba99`).

## Source-to-candidate fixes

1. **Skirmish starting berries exported.** `AssetInstaller/Maps.cs` now reads
   `P_PLAYE 0x144` into `Source.StartingBerries`, copies it into fixed copies,
   and writes a per-map `Rules.player.PlayerResources.DefaultCash` into
   `map.yaml`. The mod default stays 400 (`rules/player.yaml`). The
   `tools/tests/BerryStock` probe now also launches `4-jurassic-war` and
   expects 1000 berries.
2. **Elf Wizard stride speed.** `mods/pw/rules/elf/units.yaml`
   `elf-wizard.PwDiagonalSpeed` changed 7192/5646 -> 7200/5657 from the raw
   CHR walk table; the other three workers already matched.
3. **Held-bush search shape.** `GatherBerries.OtherBush` changed from a
   radius-5-cell circle around the worker to the documented 11 x 11 cell
   block (`ActorMap.ActorsInBox` around the worker's cell, 5 cells either
   side). The new fixture puts the free bush at a diagonal outside the old
   circle but inside the 11 x 11 block.
4. **Elf berry flight speed.** `BerryGatherer.FlightSpeed` changed from
   `PwTime.PerTick(158)` (79 WDist/world tick, the superseded 710/576 missile
   boost) to `PwTime.PerTick(128)` (64 WDist/world tick, 4 px/original tick).
   Flight frames remain 16 at `Tick: 80` (one frame per original tick).

## Tests and coverage

Existing fixtures remain: `economy-test` (gather, depletion, one-at-a-time
contention, carry/deliver, rally-at-bush, two-cell bush clearance),
`berry-count-test` (stocks, cap, tooltip, one trip's decrement),
`berry-stock-test` (PwBerryStock option), `gather-test` (four-race rates),
`timing-test` (gather route), `elf-test` (Wizard flight, no carry, arrival),
`tools/campaign-settings-smoke` (P01 scenario cash 1000 human / 500 opponent),
and `tools/tests/BerryStock` (lobby options, campaign/skirmish stocks and
starting berries, now including Jurassic War 1000).

New `mods/pw/maps/worker-economy-test` covers the previously missing pieces:

- bush art transitions at 1500/1499, 1000/999, 500/499, 0, and return to full;
- all four races' workers: base 12 per trip and 16 after researching the
  gathering upgrade, exact bush decrement, delivery credit, no second gatherer;
- contention with a free bush 5 cells diagonally (inside 11 x 11, outside the
  old radius-5 circle);
- Elf Wizard berry flight: `flight` sequence, 16 frames, 8 consecutive
  original-tick samples advancing one frame each, arrival and no carrying.

The fixture orders each race worker's first Gather one tick after actor creation
(a same-tick Gather is dropped), and destroys the threshold bush after ArtTest
so it cannot be chosen as the contention free bush. The `BerryStock` probe now
waits for the shell menu, closes the automatically reopened stale skirmish
lobby, and selects the requested map explicitly through the lobby map chooser
when the saved skirmish map differs (SkirmishLogic restores saved skirmish
settings on client join).

`PwTestGlobal` gained `TripAmount`, `BerryArt`, `BerryFlightArt` helpers;
`BerryFlight` and `GatherBerries` expose read-only frame/sequence properties.

## Mod changes and unknowns (kept labeled)

- **Owner-approved mod changes:** `PwBerryStock` "Berries per Bush" option
  (map default per bush; mission choices 0..20,000, lobby 1,000..20,000) and
  `AcceptsBerries.BushClearance: 2` (two free cells around main buildings).
  Neither is an original rule; both remain in the candidate as owner-approved.
- **Unknown original behavior:** whether an empty bush disappears or stays
  and exactly how its tooltip refreshes (candidate keeps the empty bush and
  shows the live visible count; documented in `docs/game/rules.md`).
  The exact anchor cell used by the original `0x45ba99` search was not
  re-disassembled in this offline lane; the documented 11 x 11 extent is
  implemented around the worker's cell.
- **Out-of-lane residuals:** many non-worker `PwDiagonalSpeed` values in
  `47i/diff.json` differ by small rounding amounts from the normalized
  mean-step value; they belong to movement/unit lanes. The identical walk
  table values for non-worker `elf-manaspread` were not changed here.
  Live visual/timing behavior (flight speed, approach, tooltip) was not
  captured because this lane is offline.

## Build and runtime status

Headless runtime verification ran with dotnet 10.0.405 at
`D:/PW/.tools/dotnet/dotnet.exe` (no interactive game launch or desktop input).
The evidence logs are bound by SHA-256 in the receipt under `runtime_evidence`
and kept in `.runtime/OPW-47y/logs/`:

- `dotnet build OpenRA.Mods.Pw -c Release --nologo -v m`: **PASS**, 0 warnings,
  0 errors.
- `python run_tests.py --no-build --no-check --only
  worker-economy-test,economy-test,primitive-test,elf-test,berry-count-test,berry-stock-test,gather-test,timing-test,tyrano-test,demon-test`:
  **10/10 maps PASS** in 55 s, including `worker-economy-test` **86 checks**;
  YAML check PASS.
- `tools/tests/BerryStock` Release build, `prepare` against `D:/PW/game-src`,
  and headless probe: **PASS** (`MISSION BERRY STOCK TEST PASS`), covering the
  campaign checks, Dino Legend defaults (400 cash, 146 bushes), Jurassic War
  map default (1000 berries), the 8000-bush/2500-cash/slowest/fog override,
  and the authored berry-count map fallback.

The independent verifier prints `OPW47Y_RECEIPT_VERIFY PASS`; static source
parity and the measured headless suites satisfy the named check
`OPW47-ECONOMY PARITY PASS`. `tools/campaign-settings-smoke` was not rerun in
this pass; P01's 1000 human / 500 AI berries remain source-verified from the
47i campaign database and its existing fixture remains in the tree.
