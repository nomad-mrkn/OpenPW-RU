# Movement / P01 group-arrival probe (W1-02)

Deterministic headless movement and group-arrival harness. Each scenario runs in a fresh game process with
`Game.Platform=Null`, `Launch.Uncapped=true` and `Launch.Seed=45`. A `DOTNET_STARTUP_HOOKS` assembly samples actor positions
once per advanced world tick (`Game.RunAfterTick` chain, never re-queued inside the world's frame-end drain loop) and issues
real orders through `world.IssueOrder` (GUI right-click orders via `world.OrderGenerator.Order` -> `world.IssueOrder`, as in
`WorldInteractionControllerWidget.ApplyOrders`), so orders are recorded in engine `.orarep` replays.

## Layout

- `MovementParityProbe.csproj`, `StartupHook.cs`: probe assembly (references `$(EngineBin)` DLLs with `Private=false`).
  Env inputs per run: `PW_MOV_SPEC` (scenario JSON path), `PW_MOV_OUT` (run output folder). Optional `PW_MOV_WATCHDOG`
  (seconds, default 240) writes `watchdog.txt` and exits 42 on a stuck run.
- `run.py`: builds the probe into `<out>/hook`, converts/uses existing EN/RU `Content/pw` profiles, builds scenario specs
  (P01 Run 41 A/B/C/D paired with the retained stock fixture, `pathing-test` observation, `2-one-vs-one` ramp right-click vs
  single-cell orders, `4-the-x-cross` mixed-speed right-click), runs them in parallel and computes per-unit arrival ticks,
  group spread on arrival, spacing, path lengths, detour deviations and stock-vs-candidate trajectory RMSE.
- `test_metrics.py`: stdlib unit tests for the metric analyzer.

## Running (all outputs and temp on D: inside `.runtime`)

Prerequisites: Release engine and mod built inside the worktree (`engine/bin`), converted content profiles at
`.runtime/profile-en/OpenRA/Content/pw` and `.runtime/profile-ru/OpenRA/Content/pw` (install with
`OpenRA.Utility pw --install-assets <game folder> --out <profile>/Content/pw`), and `DOTNET_ROOT=D:\PW\.tools\dotnet`.

```bash
export DOTNET_ROOT=D:/PW/.tools/dotnet MSBUILDDISABLENODEREUSE=1
export TEMP="$PWD/.runtime/tmp" TMP="$TEMP" TMPDIR="$TEMP"

# Stdlib metric unit tests (no pytest needed)
PYTHONPATH=tools/tests/MovementParityProbe python -m unittest test_metrics

# Full probe sweep: EN and RU, seed 45, two repeats per scenario (36 runs)
python tools/tests/MovementParityProbe/run.py \
  --out .runtime/out/movement/run1 \
  --support-en .runtime/profile-en/OpenRA \
  --support-ru .runtime/profile-ru/OpenRA \
  --fixture D:/PW/primitive-wars-goal/tests/data/movement_run41_crowd_oracle.json \
  --locales en,ru --repeat 2 --jobs 4
```

`--only a,b` selects scenarios; `--locales en` or `ru` limits locales; `--skip-build --probe-dll <path>` reuses an existing
probe DLL. The stock fixture is opened read-only and SHA-256 checked before any run. Replays are written per run under
`<out>/runs/<run_id>/replays/`, order logs to `orders.csv` and traces to `trace.csv` beside them.
