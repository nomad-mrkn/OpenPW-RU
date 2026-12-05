# OPW-34 and OPW-36 combined fixture

Run from the fork root at candidate `f724201688068fb549d6868390293a5343e64740` with this fixture applied. Use the tick 915 replay inputs and the same compile recipe as tick 959.

```powershell
$coordinator = 'D:/PW/primitive-wars-goal'
$opw34 = 'D:/PW/primitive-wars-worktrees/codex-opw34-unit-command-panel-881/.runtime/opw34-unit-command-panel-881'
& "$coordinator/.venv/Scripts/python.exe" -B tools/tests/CombinedSelectionCommands/run_focused.py `
    --replay-root "$coordinator/.runtime/coordinator/tick907-20261203/repair-427b3e34" `
    --dotnet "$coordinator/.runtime/coordinator/tick868-20261202/sdk/dotnet.exe" `
    --compile-recipe "$opw34/CompileMod.csproj" --attempt coordinator-replay-969
```

The runner compiles the candidate mod against the pinned engine assemblies and uses OpenRA Null with private engine, mod, support and log paths. The expected changes from the tick 964 source inventory are applied to a private copy of the tick 915 probe. The copy keeps the original command and selection lifetime assertions and exercises the new slot bindings, widget bounds and resolved Russian text. The runner also executes the unchanged tick 959 four-race panel probe for the grid, selection health and mana, and build and production choices.

Success requires exit 0, `OPW34_OPW36_COMBINED_FIXTURE PASS`, all six subordinate PASS markers, and zero exception logs. A fresh attempt name creates a new directory under `.runtime/opw34-opw36-combined-fixture-969` with the exact subprocess arguments and logs. Operator-reviewed live acceptance is still open.

The separate source check is `python -B -m pytest -q -p no:cacheprovider tools/tests/CombinedSelectionCommands/test_catalogs.py`. It extends the tick 959 catalog check with the expected Russian captions and both parts of the Hold tooltip.
