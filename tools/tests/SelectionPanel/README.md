# OPW-36 focused selection panel check

The probe loads the production OpenPW mod, four Stage I campaigns and the OpenRA Null platform. It checks the visible and empty cells in the live widget tree, clicks the actual controls, and applies damage and mana spending to the selected actor. It checks build and production choices, spell and Disguise locks, mana visibility at positive and zero capacity, and stale Guard and Hold clicks with a pending target.

Run from the fork root using the tick 907 replay fixture and compile recipe linked by the tick 915 receipt. Use a fresh attempt name for a new run. The runner records the resolved compiler and probe commands, their exit codes, and logs in the attempt directory.

```powershell
$coordinator = 'D:/PW/primitive-wars-goal'
$opw34 = 'D:/PW/primitive-wars-worktrees/codex-opw34-unit-command-panel-881/.runtime/opw34-unit-command-panel-881'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/tests/SelectionPanel/run-focused.ps1 `
    -ReplayRoot "$coordinator/.runtime/coordinator/tick907-20261203/repair-427b3e34" `
    -Dotnet "$coordinator/.runtime/coordinator/tick868-20261202/sdk/dotnet.exe" `
    -CompileRecipe "$opw34/CompileMod.csproj" -Attempt replay
```

Success requires exit 0 and `OPW36_SELECTION_PANEL_FOCUSED PASS`. The shipped mod and its English catalog supply the base labels. The probe checks the Russian catalog and uses the existing OpenPW chrome and icons.

## Evidence and remaining discrepancies

- The authenticated reference is coordinator commit `ee120f40` and `.runtime/coordinator/tick935-20261203/authentication.json` in the coordinator checkout. The reference table fixes the positions of Attack, Hunt, Patrol, Guard and Hold, the named caster commands and the two BuildMan categories. The first-hit and refreshed health readings were captured 15.7 ms apart within the same simulation tick. The focused probe checks the refreshed text and fill on the next UI tick.
- Velocis has `^Disguisable` in [Tyrano unit rules](../../../mods/pw/rules/tyrano/units.yaml). In the retained `tyrano/masos-a.png` and `tyrano/tyrano36-slot6.png`, the top 18 scanlines of cell 6 at `(669, 513, 706, 531)` have identical RGB bytes with SHA-256 `db6f70e696f191de0c7625855a43500a72ca4e71525618e9917c04143dcd4d29`. Dilophos has a Disguise tooltip. Velocis's tooltip remains unverified, and this increment places its existing Disguise there. Cells 4 and 5 now belong to the integrated Orders group: Hold in `SLOT_3` and Guard in `SLOT_4`. Unsupported orders remain visible but disabled. Guard enters targeting for a friendly unit.
- Shield and Thunder bolt require displayed reference level 2, and Mass temper requires level 4. OpenPW's `PwLevels` starts at 0 and its Elf rules use internal thresholds 1, 1 and 3. The probe verifies those gates. The visible captions still use OpenPW's internal numbering. The observed one-level offset is consistent with the fresh actor level in the reference captures.
- The December 21 audit shows B, W and T for all four workers. B opens House, Stone Tower, Trap and Sanctuary for BuildMan and three choices for each other worker. The probe checks the building counts in each group and clicks Return. The audit captured the B lists. The W and T lists use OpenPW's production and technology roles.
- The [command probe](../UnitPositionCommands/Program.cs) now uses the integrated Orders slots: Attack, Hunt, Patrol, Hold, Guard and Share meat. Hold checks its active state; Guard checks entry into friendly-unit targeting.
- OPW-37 can integrate through its separate construction indicators. Dedicated cancellation and the operator-reviewed live acceptance remain pending.
