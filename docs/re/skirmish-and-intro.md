# Briefings, opening films and local skirmish results

## Local import

Build the mod and its matching OpenRA utility. Back up the installed support profile, then use a copy of the profile with the same version of the mod. Set `PW_GAME` to the installed English game directory and `PW_CONTENT` to the copy's existing `Support/Content/pw` directory. Set `PW_DISC` to the mounted English play disc root and `FFMPEG` to the path of an FFmpeg build with the Bink decoder. Run from the worktree root.

```powershell
rtk dotnet engine/bin/OpenRA.Utility.dll pw --install-assets "$env:PW_GAME" --out "$env:PW_CONTENT" --only campaign,chrome
rtk python -B tools/convert_intro.py (Join-Path $env:PW_DISC Jw2_08.trc) "$env:PW_CONTENT" --ffmpeg "$env:FFMPEG"
```

The first command refreshes the maps, font and eight faction result sheets. The second command installs optional opening clips. It needs about 2 GB of free space and refuses to overwrite an existing movies directory. Keep converted media local. Restore the prior profile to undo the imports.

- On Primitive I, check the objective wrapping, then wait for the sunset at 15 seconds. The English import uses the source Fe1218rd font. Older profiles can lack the illustration and bitmap font.
- Use the main menu eye to play the three clips. Escape advances one clip. The last Escape returns to the menu. With no movies directory, the eye keeps the unavailable tooltip.
- Open the local lobby on One VS One. Melee clears unlocked starting positions and teams. Use Map Setting restores scenario options and assignments. Melee Observer opens spectator access and keeps the human and computer in their seats. Top Vs Bottom assigns unlocked positions by vertical coordinate. The original allows Rank selection offline and reports that it needs a server on Create Game. The local lobby shows this message on Start Game. Acknowledge it and choose another mode to play offline.
- After a private skirmish, Continue returns to the lobby. Older imports display the score table without the outcome artwork. The campaign and replay routes retain their prior behavior.

## Score accounting

The original English executable at 0x461614 adds the unit or building value on creation. At 0x4619b5 it credits the attacker type's value for a kill or razing. The tally at 0x41279e includes gathered berries. The display at 0x4134f6 removes the ordering offset. The audit's human row is consistent with eight workers at 100, a Sanctuary at 1,000, one worker razing at 100 and 348 berries, giving 2,248.

The port counts starting forces, completed training and construction, combat credit and delivered berries. It excludes starting cash, refunds and cheat grants from berry income. The outcome table sorts winners before other players, then by score. The audit did not establish point effects for all transformations or special events. The bar widths compare the players in the current match.

The original kill handler at `0x4619b5` checks the attacker's player slot. It also counts victims owned by slot 8. The branches at `0x4619e4` and `0x4619f3` separate units (type below 96) from buildings. OpenRA skips noncombatant victims in its standard counters. For the OpenPW results table we add animals killed and rooted plants destroyed under `Creeps` to the corresponding columns. The score already includes the attacker's value for those events, so we credit it only once.
