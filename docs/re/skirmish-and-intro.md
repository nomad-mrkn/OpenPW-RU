# Briefings, campaign endings and local skirmish results

## Local import

Build the mod and its matching OpenRA utility. Back up the installed support profile and work on a complete copy with its `install-manifest.txt`. Set `PW_GAME` to the installed English or Russian game directory and `PW_CONTENT` to the copy's existing `Support/Content/pw` directory. Use the same source edition as the copied profile. For optional videos, set `PW_DISC` to the root of your mounted 16-entry play disc and `FFMPEG` to the path of an FFmpeg build with the Bink decoder. Run from the worktree root.

```powershell
$env:ENGINE_DIR = (Resolve-Path ./engine).Path
$env:MOD_SEARCH_PATHS = "./mods,./engine/mods"
rtk dotnet engine/bin/OpenRA.Utility.dll pw --install-assets "$env:PW_GAME" --out "$env:PW_CONTENT" --only "campaign,chrome"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
```

If you have both editions, set `PW_RECAP_SOURCE` to the other installed game directory. Use the following import in place of the one above, with the same engine environment. It adds the other language's recap text, bitmap fonts and result artwork. The primary installation still supplies the missions, scripts and voice tracks. With one installation the game retains the original recap text and uses translated interface labels where available.

```powershell
rtk dotnet engine/bin/OpenRA.Utility.dll pw --install-assets "$env:PW_GAME" --recap-source "$env:PW_RECAP_SOURCE" --out "$env:PW_CONTENT" --only "campaign,chrome"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
```

Refresh both parts together. Check for a fresh `install-manifest.txt`, `chrome/campaign-outcome.png`, `chrome/result-continue.png` and 48 copies each of `campaign-score.txt` and `campaign-order.txt` under `maps`. A failed conversion can leave a pending manifest. In that case, restore the copy from the backup. Use `Engine.SupportDir` to launch with the copy's folder above `Content`. The utility's `--out` only selects the conversion destination.

Reimporting Elf IX changes that map's identity because it now loads the active scenario. Keep the old profile with its matching build for saves and replays. See [OPW-55](OPW-55-campaign-results.md) for the checks and limits.

For the full RU play disc, run this once on a profile without either movie directory. Allow 12 GB of free space. It imports all 16 clips, including the 25 fps Arxel logo, credits and four campaign openings. The first main menu plays the intro once per process. The eye replays it. Credits plays the disc movie. Solo mission I plays the race opening before narration. Escape skips the current clip.

```powershell
rtk python -B tools/convert_intro.py (Join-Path $env:PW_DISC Jw2_08.trc) "$env:PW_CONTENT" --ffmpeg "$env:FFMPEG" --all
```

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

### Campaign results and controls

In a private campaign, wait for GameOver. On victory, advance the battlefield plaque, read the recap if the map supplies ending text, then inspect the scores. On defeat, go from the plaque to the scores. The game stays paused during these pages. A transmission can still appear behind the plaque.

Click Continue with a fresh left press and release inside the button, or press Enter, C or Space. Escape advances the plaque and recap. On the table, Escape opens the in-game menu. Continue also falls back to that menu if the game cannot verify the current or destination map, or if the profile lacks the required win. Releasing a button held during battle does not confirm Continue.

The plaque and campaign scores accept fresh input immediately. The recap accepts input after 80 ms. Enter and C hold the pressed button image for about 200 ms on the plaque and recap. Space and Escape skip that feedback. The 800 ms input delay applies to skirmish results. Victory narration and score music wait until at least five seconds after the victory cue starts. You can advance before the sound starts.

### After Continue

| Result | Optional clip | Destination |
| --- | --- | --- |
| Win VI | VI | VII |
| Lose VII | VI | Retry VII |
| Win Elf IX | Elf XII | Single Player |
| Lose Elf IX | None | Elf XII briefing and mission |
| Win XII | XII | Single Player |
| Lose XII | None | Retry XII |

Other wins advance one mission and other losses retry the current mission. A win in VIII requests IX for all four tribes. On a fresh import, Elf IX keeps the IX introduction text but uses XII illustrations, voice, scenario and recap. A win records Elf IX and unlocks X in the campaign selector. Check this through Single Player, Campaign, Elf. Back from Single Player returns to the main menu.

Press Escape to skip a clip. Missing or incomplete media leaves the destination unchanged. Release the key before advancing again. Held Enter, Space or Escape cannot dismiss the next briefing. A fresh Escape closes it and resumes play.

Older imports without `ActiveStage` use the mission folder number, so an old Elf IX can advance to X or retry IX. Refresh the campaign in a separate profile before comparing routes. See the [headless route checks](../../tools/tests/CampaignRoutes/README.md) for the expected movie keys and the limits of that test.

## Score accounting

The original English executable at 0x461614 adds the unit or building value on creation. At 0x4619b5 it credits the attacker type's value for a kill or razing. The tally at 0x41279e includes gathered berries. The display at 0x4134f6 removes the ordering offset. The audit's human row is consistent with eight workers at 100, a Sanctuary at 1,000, one worker razing at 100 and 348 berries, giving 2,248.

Fresh imports use the starting counters and points from the scenario. Imports without a usable starting ledger and skirmishes count starting actors. During play, the port credits training, successful summons, new illusions, foundation placement, combat and delivered berries. Resurrection reuses the existing unit. When a copy expires the owner loses one unit and nobody earns a kill. Completing a foundation adds no second credit. Destroying one before completion gives the attacker a razing and leaves the owner's ruin count unchanged. Starting cash, refunds and cheat grants do not count as berries.

The campaign records the table at the final victory cue or the outcome notification. A delivery during the delay before GameOver cannot change the displayed result. The ranking uses the scenario's slot limit, exact alliance masks and the original pairwise swaps for ties. The seven bars use the maxima within that limit, including rows that the table hides. Demon I shows two rows. Demon VII places the two 700-point rows in opposite orders on victory and defeat. Without a valid `campaign-order.txt`, the game uses player order to break ties.

The original kill handler at `0x4619b5` checks the attacker's player slot. It also counts victims owned by slot 8. The branches at `0x4619e4` and `0x4619f3` separate units (type below 96) from buildings. OpenRA skips noncombatant victims in its standard counters. For the OpenPW results table we add animals killed and rooted plants destroyed under `Creeps` to the corresponding columns. The score already includes the attacker's value for those events, so we credit it only once.
