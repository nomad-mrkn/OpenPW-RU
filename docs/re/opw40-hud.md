# OpenPW HUD and selection cues

OPW-40b uses the authenticated tick 1370 panel and badge observations and the
tick 1371 combined reference receipt. The comparison is OpenPW v0.5-RU
(`1a0def40bb66e80de4187a261de5910069982cc7`, tree
`8c0e6aaa04f2130b9a3e67ea74d8de207bc0efd4`) with OpenRA
`a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.

The retained sample distinguished the ground ring and nearby resource rows
from the portrait and its numeric readouts. A caster showed both resources.
A fighter showed HP alone. Hovering and switching away from the damaged
caster removed the sampled world cues. Two fighters showed a ring and a
portrait numeral apiece. A selected House showed building edges. The
Sanctuary kept its actor portrait and gained an activity portrait and
progress track when training began.

The implementation uses the live selection as the source for both
presentation surfaces. An actor with `PwLevels` shows its display level,
including when its XP advances while selected. A building without that
trait shows no numeral. Mana capacity identifies a caster for display.
Positive capacity with zero current mana gives an empty track. Zero
capacity omits the track and caption. The reference proves partial caster
mana and absent fighter mana. The empty and full tracks and the mixed
group behavior follow the published traits. The original samples leave
those cases open.

The HUD uses a slate frame, a selection and activity card, a central
command grid and a radar dock on the right. The button atlas and panel
geometry are new OpenPW artwork. The portraits and gameplay icons use
the published mod's sequences. The command grid preserves the published
cell indices and handlers, including the actions a caster, fighter,
builder or producer can actually use. The individual portrait centers
the viewport. A group portrait selects its actor from the group. A
ground ring is drawn with world geometry and unit resources are placed
below it. Buildings use the engine's edge cue.

The original reference also leaves multiplayer controls, enemy visibility,
critical HP, other window sizes, and multi-entry queues open. The Null
probe loads one Russian campaign and exercises widget state, input
routing, live actor changes and render calls. Pixel output, audio and
desktop behavior require a separate review.

## Focused check

Use the existing tick 907 replay fixture and the OPW-34 compile recipe.
The runner verifies the pinned engine and stages a single campaign with
its installed content in the HUD lane. It records the command, exit code
and output of each subprocess.

```powershell
$coord = 'D:/PW/primitive-wars-goal'
$opw34 = 'D:/PW/primitive-wars-worktrees/codex-opw34-unit-command-panel-881/.runtime/opw34-unit-command-panel-881'
& "$coord/.venv/Scripts/python.exe" -B tools/tests/Opw40Hud/run_focused.py `
    --replay-root "$coord/.runtime/coordinator/tick907-20261203/repair-427b3e34" `
    --dotnet "$coord/.runtime/coordinator/tick868-20261202/sdk/dotnet.exe" `
    --compile-recipe "$opw34/CompileMod.csproj" --attempt coordinator-replay
```

The lane receipt is `.runtime/opw40-hud-1374/receipt.json`.
