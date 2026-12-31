# OPW-48d: stock pink ability-cursor targeting on R

## Headline

- The two remaining 47b `DIFFERENT` probes (`D01-ability`, `D01-abilityunit`) are a **behavioral delta**, not a cursor
  definition or world-clock mapping bug: stock enters world mode 53 (Rise death) on R and shows the pink 56-63 loop,
  while the candidate never entered an input mode on R and fell back to the selected mobile unit's gold `move` loop
  (64-71).
- Stock `Jw2_11` record 15 (`Rise death.m`) stores target type 1 (a place) at 0x150 and hotkey `R` at 0x158.
  The candidate rules had `PwSpell@RISE-DEATH` with `Target: Self` and no spell hotkey binding; `R` was only bound
  to the Sanctuary rally action.
- Fix: `PwSpellInfo.Hotkey` (record 0x158 ASCII), `ShowSpell` binds the slot key, and `PwSpell@RISE-DEATH` is now
  `Target: Ground` with `Hotkey: R`. The cursor YAML already defines the pink 56-63 loop (`ability`, `heal`,
  `pw-ability-0..7`), so it is unchanged and the other 31 IDENTICAL 47b probes are untouched.
- Headless coverage in `tools/tests/Opw40Hud/Program.cs` checks the rule data, the `heal`/`ability` YAML aliases, and
  that pressing R with a Devil selected enters `AbilityOrderGenerator` and cycles `pw-ability-0..7` over both the Devil
  and neighbouring ground.

## Evidence

### 47b live probes

From `C:/Users/user/orca/workspaces/OpenPW-RU/codex-opw47b-cursors-2100/.runtime/OPW-47b/receipt.json`
(commit `ec41d1235ef42801fd78fc406dd1636019d750a8`):

| Probe | Stock clip | Stock frames | Candidate clip | Candidate frames | Verdict |
|---|---|---|---|---|---|
| D01-ability (ground) | `stock_ru_d01/ability` | 56, 57, 58, 59, 60, 61, 62, 63 | `release_d01/ability` | 64-71 | DIFFERENT |
| D01-abilityunit (over unit) | `stock_ru_d01/abilityunit` | 56, 57, 58, 59, 60, 61, 62, 63 | `release_d01/abilityunit` | 64-71 | DIFFERENT |

The probe sequence in `release_d01` is `... k,27 k,82 rkey,325,259,24 ability,325,259,24 abilityunit,400,211,22 k,77 ...`:
Escape cancels patrol, key 82 (R) is pressed with the Devil selected, then the cursor is sampled over ground
(325,259) and over the selected unit (400,211). Both stock clips match the pink strip 56-63 forward loop; both
candidate clips match the gold strip 64-71.

### Stock executable path

RU executable SHA-256 `15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8`:

- `Jw2_11` record layout (`docs/formats/effect.md`): 0x150 target (3 unit, 1 place, 2 area, 0 caster, 4 fallen unit),
  0x158 hotkey ASCII. In `.runtime/originals/trc-ru/Jw2_11/Rise death.m` and the EN copy: 0x150 = 1, 0x158 = 0x52
  (`R`), 0x1ec = 3 (zombies), 0x1e0 = 100 (kill points).
- Key dispatch at `0x4734eb`: key code below 0x59 maps through the scan-code-to-character table `0x66b0e0`
  (0x13 -> `R`), then `0x47112e` searches the active command slots by hotkey character and `0x475b6c` dispatches the
  command.
- Spell command `0xd0 + n` at `0x475c00`: for target type non-zero it sets world mode `0x26 + n`; for Rise death
  (n = 15) mode 53 (`0x66ad20`).
- World cursor table `0x4742d4` mode 53 -> `0x474c68`; flag byte `0x669cea + 53` = 1 -> base `0x38` (56), length 8,
  100 ms threshold (`0x474c06`..`0x474c63`). The zero flag path uses base `0x30` (48-55, the blue spell route).
- Click handling at `0x4752b0`: mode >= 0x26 subtracts 0x26 and calls `0x46beff(spell index 15)`.

### Candidate path before the fix

- `CommandPanelLogic` bound `modData.Hotkeys["R"]` only to `ShowRally` (Sanctuary), never to `ShowSpell`.
- `ShowSpell` for `Target: Self` issued `PwSpell.Cast(..., Target.FromActor(caster))` immediately on click and never set
  `slot.Key`; pressing R on a selected Devil did nothing.
- With no input mode, `PwWorldInteractionControllerWidget.GetCursor` maps the engine's `select` to `move` for a
  selected mobile unit and the world clock emits `pw-move-0..7`; in `mods/pw/cursors/default.yaml` that loop is
  `Start: 64, Length: 8`. That is the observed gold 64-71, not a spell cursor selection.

### Why the cursor data needed no change

`mods/pw/cursors/default.yaml` already has `ability: Start 56 Length 8` and `heal: Start 56 Length 8`;
`mods/pw/cursors/world.yaml` already has `pw-ability-0..7` at frames 56..63 with hotspot (-15,-15).
`PwWorldInteractionControllerWidget` maps `"ability" or "heal"` to `AbilityFrames` and uses the 100 ms threshold
(only `attackmove`, `capture`, `enter`, `deploy` use 110 ms).

## Fix

- `OpenRA.Mods.Pw/Traits/Spells.cs`: `PwSpellInfo.Hotkey` (string, default null) reads record 0x158.
- `OpenRA.Mods.Pw/Widgets/Logic/CommandPanelLogic.cs`: `ShowSpell` sets `slot.Key` to the spell hotkey (and includes
  it in the tooltip through `KeyLabel`), so the existing slot key handling invokes the spell's click action.
- `mods/pw/rules/demon/units.yaml`: `PwSpell@RISE-DEATH` changes `Target: Self` to `Target: Ground` and adds `Hotkey: R`.
  With `Target: Ground`, the slot action creates the existing `AbilityOrderGenerator` ground targeter; its cursor is
  `"ability"` on explored ground and over units, which the world widget renders as the pink 56-63 loop at 100 ms.
- `tools/tests/Opw40Hud/Program.cs`: checks `heal`/`ability` cursor definitions, the Rise death rule fields, and an
  actual Devil selection + R key press driving `AbilityOrderGenerator` and the `pw-ability-0..7` cycle.
- `OpenRA.Mods.Pw/Tests/PwTestGlobal.cs`: `PwTest.CastSelf` passes a terrain target at the caster's cell for a
  ground-targeted spell. A freshly created test actor is not in the world until the end of the tick, so its actor
  target reads as `Invalid` in `ResolveOrder`; this keeps the existing `demon-test` RiseDeath check passing without
  changing the spell's stock target type.

## Known gaps left out of this lane

- Other stock spell hotkeys (record 0x158) are not yet wired; only Rise death uses `Hotkey: R`. Resurrect (record 10)
  also stores `R` but its stock mode 48 has flag 0 and uses the blue 48-55 route, which the candidate does not model
  yet; leaving it unbound avoids showing a wrong pink cursor.
- The candidate keeps its existing `Resurrect` approximation (`Target: Ground`, 20 px body search) from OPW-47v.
- No live desktop recapture was run in this lane; the fix is verified by the headless world/cursor probe and the stock
  executable/YAML checks in `.runtime/OPW-48d/receipt.json`.

## Verification

Reproduce from the worktree root:

```bash
export PATH="/d/PW/.tools/dotnet:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet build OpenPW.sln -c Debug -p:NuGetAudit=false --nologo
dotnet build OpenPW.sln -c Release -p:NuGetAudit=false --nologo
dotnet engine/bin/OpenRA.Utility.dll pw --check-yaml
python .runtime/OPW-48d/verify_receipt.py
```
