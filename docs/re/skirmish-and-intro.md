# Briefings, campaign endings and local skirmish results

## Local import

Build the mod and its matching OpenRA utility. Back up the installed support profile and work on a complete copy with its `install-manifest.txt`. Set `PW_GAME` to the installed English or Russian game directory and `PW_CONTENT` to the copy's existing `Support/Content/pw` directory. Use the same source edition as the copied profile. For optional videos, set `PW_DISC` to the root of your mounted 16-entry play disc and `FFMPEG` to the path of an FFmpeg build with the Bink decoder. Run from the worktree root.

```powershell
$env:ENGINE_DIR = (Resolve-Path ./engine).Path
$env:MOD_SEARCH_PATHS = "./mods,./engine/mods"
rtk dotnet engine/bin/OpenRA.Utility.dll pw --install-assets "$env:PW_GAME" --out "$env:PW_CONTENT" --only "campaign,chrome"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
```

Refresh both parts together. The new import includes the original starting scores and recap text in each applicable map, plus the battlefield plaque, buttons, fonts and result sheets. Check for a fresh `install-manifest.txt`, `chrome/campaign-outcome.png` and 48 files named `maps/*/campaign-score.txt`. A failed conversion can leave a pending manifest. In that case, restore the copy from the backup. Use `Engine.SupportDir` to launch with the copy's folder above `Content`. The utility's `--out` only selects the conversion destination.

Adding files to an old map by hand can change its identity. Keep the old profile with its matching build for saves and replays.

Run either optional conversion independently. The first imports the three opening clips into `movies`. The second imports the eight campaign victories into `campaign-movies`.

```powershell
rtk python -B tools/convert_intro.py (Join-Path $env:PW_DISC Jw2_08.trc) "$env:PW_CONTENT" --ffmpeg "$env:FFMPEG"
rtk python -B tools/convert_intro.py (Join-Path $env:PW_DISC Jw2_08.trc) "$env:PW_CONTENT" --ffmpeg "$env:FFMPEG" --campaign-results
```

Allow about 2 GB for the opening clips and 5.5 GB for the campaign videos including temporary space. Each command refuses to replace its destination folder. Keep converted media local. Restore the prior profile to undo the imports.

## In-game checks

- On Primitive I, check the objective wrapping, then wait for the sunset at 15 seconds. The English import uses the source Fe1218rd font. Older profiles can lack the illustration and bitmap font.
- Use the main menu eye to play the three clips. Escape advances one clip. The last Escape returns to the menu. With no movies directory, the eye keeps the unavailable tooltip.
- Open the local lobby on One VS One. Melee clears unlocked starting positions and teams. Use Map Setting restores scenario options and assignments. Melee Observer opens spectator access and keeps the human and computer in their seats. Top Vs Bottom assigns unlocked positions by vertical coordinate. The original allows Rank selection offline and reports that it needs a server on Create Game. The local lobby shows this message on Start Game. Acknowledge it and choose another mode to play offline.
- After a private skirmish, Continue returns to the lobby. Older imports display the score table without the outcome artwork.
- After a campaign victory, advance the plaque, read the recap if present, then inspect the scores. Defeat skips the recap. Each page ignores the first 800 ms of input. Press Continue, Enter or Space on the table to advance after a recorded victory or retry after a defeat. Escape on the table opens the in-game menu.
- With optional videos installed, win mission VI or XII and continue from the table. Escape skips the video. Mission VI leads to VII and XII returns to the main menu. A missing or incomplete pair of files skips the video. See the [campaign results checks](OPW-54-campaign-results.md) for details and limits.

## Score accounting

The original English executable at 0x461614 adds the unit or building value on creation. At 0x4619b5 it credits the attacker type's value for a kill or razing. The tally at 0x41279e includes gathered berries. The display at 0x4134f6 removes the ordering offset. The audit's human row is consistent with eight workers at 100, a Sanctuary at 1,000, one worker razing at 100 and 348 berries, giving 2,248.

Fresh campaign imports use the starting counters and points saved in the scenario. Older imports and skirmishes count starting actors. During play, the port credits training, foundation placement, combat and delivered berries. Completing a foundation adds no second credit. Destroying one before completion gives the attacker a razing and leaves the owner's ruin count unchanged. Starting cash, refunds and cheat grants do not count as berries. The campaign table ranks players with the same alliance mask as the human first on victory and last on defeat. Bars use the maximum of each column across all participant slots, including hidden rows. The audit did not establish point effects for all transformations or special events.

The original kill handler at `0x4619b5` checks the attacker's player slot. It also counts victims owned by slot 8. The branches at `0x4619e4` and `0x4619f3` separate units (type below 96) from buildings. OpenRA skips noncombatant victims in its standard counters. For the OpenPW results table we add animals killed and rooted plants destroyed under `Creeps` to the corresponding columns. The score already includes the attacker's value for those events, so we credit it only once.
