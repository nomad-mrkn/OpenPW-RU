# OPW-48z campaign and replay integration

On 2026-12-31 we tested local candidate `fc242fd` against the working baseline `6fe8b3c`. The isolated Windows build used a private engine and the Null platform. We made no release or changes to the shared engine checkout.

## Results

| Check | Observed result | Local evidence |
|---|---|---|
| Full map suite | 30/30 passed with seed -1590535724. The runner stopped campaign-lose5-test after its pass marker. Its separate rerun exited 0 at W4 with the same hash. | Integration `full-final/summary.md` and `lose5-final/summary.md` |
| Build and lint | Release engine and CampaignResults built cleanly. The mod retained CS9107 in PwDevilArmament.cs. YAML, explicit interfaces and conditional trait overrides passed. | Integration `engine-build-final.log`, `yaml-final.log`, `interfaces-final.log` and `traits-final.log` |
| Converter and audio | 40 passed, 2 skipped for missing OPW29 training and event traces. The four source archive digests matched the test pins. | Integration `python-final.log` and `opw29-archive-inventory.json` |
| Mission table | At `d39637d` we forced both outcomes in 48 missions in each language. All 96 launches passed. The final build repeated D01, T07, E05 and P01 with 4, 8, 6 and 2 rows. | Candidate `result-matrix/summary.json` and `final-results-smoke/final/summary.json` |
| Early narration acknowledgement | Direct and verified runs ended once at W304 and W454 after W300 and W450 acknowledgements. Replays checked 102/102 and 152/152 checksums. | Candidate `ack-verification/final/report.md` |
| Solo replay | All 13 runs produced the expected verdicts. Transport checked 21/21 checksums, wipeout 3/3, unwrapped loss 2/2 and victory 2289/2289. The strict loss check passed. A changed checksum produced OutOfSync at frame 1. | Integration `replay-final.log` and candidate `integrated-replays/strict_cclwnkew` |
| Patch installation | Two apply, repeat and reverse cycles restored all six source files byte for byte. Local campaign, lobby and multiplayer acknowledgement queue checks passed. | Candidate `ack-verification/patch-cycle-d7vjslyo/cycle.log` and integration `ack-drain.log` |

Candidate evidence lives in `.runtime/OPW-48z` in the candidate checkout. Integration evidence uses the same relative path in the `opw48z-integration` worktree. W denotes a world tick.

## Player-visible behavior

- The campaign keeps Deca alive as a passenger and preserves living units through scripted removal and return. The wipeout fixture checks that the last hidden soldier survives and actual death causes defeat.
- We restored ten elf spell definitions and the exact range bonuses for Phoenix, Dragon and AngelElf. The four repaired test maps cover weapon traits, resurrection bounds and regeneration, corpse timing and meat decay.
- The converter recognizes a speaker whose label ends in a dash on the first line. It preserves later line breaks and ignores a dash on a later line. Existing converted maps need a fresh conversion for this change.
- The campaign results table includes non-playable combatants, starting units and completed buildings. The eight values cover units produced, enemy units killed, unit losses, buildings built, buildings lost, enemy buildings destroyed, berries and total score. Closing the table returns to the mission menu.
- The audio changes cover placement, lobby and building cues, Wizard construction, briefing narration, faction music and the end of battle. The end sequence accepts early recorded acknowledgements, excludes duplicate submissions, and keeps a deterministic fallback if no acknowledgement arrives.
- Solo playback checks the simulated human outcome separately from the test verdict. The recorder writes pending checksums before closing only for local headless PW missions that consumed deferred solo orders. The validation rules for damaged or incomplete recordings still apply.

## Run the results probe

Use a built checkout with matching engine patches, converted content in a private support directory and .NET 10 on PATH. Set `OPENPW_TEST_SUPPORT` to that directory. In a new PowerShell process at the project root, run the following commands.

```powershell
$root = (Get-Location).Path
$engine = Join-Path $root 'engine'
$bin = Join-Path $engine 'bin'
rtk dotnet build tools/tests/CampaignResults/CampaignResults.csproj -c Release "-p:EngineBin=$bin"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$env:DOTNET_STARTUP_HOOKS = Join-Path $root 'tools/tests/CampaignResults/bin/Release/net10.0/CampaignResults.dll'
$env:OPENPW_UI_LOCALE = 'en'
rtk proxy "$bin/OpenRA.exe" Game.Mod=pw "Engine.EngineDir=$engine" "Engine.SupportDir=$env:OPENPW_TEST_SUPPORT" "Engine.ModSearchPaths=$root/mods,$engine/mods" Game.Platform=Null Launch.Map=demon-01 Launch.Seed=45 Launch.Uncapped=true Launch.MaxTicks=5 Game.FetchNews=false Game.EnableDiscordService=false Server.AdvertiseOnline=false
```

The hook sets each outcome at tick zero, checks participants, fields, icons and available result sheets, calls Draw and closes the widget. It restores the local state before exit. These checks do not measure pixel accuracy, score parity with the original or mission playthroughs.

## Earlier runs and limits

- Before the audio merge, 48 EN/RU pairs reached W6000 using the experimental Demon 03 route (1,86). The tracked driver remains unchanged. See candidate `shelter-probe/report.md`, `hash-audit/report.md` and `compare-integrated/report.md`.
- The OPW-47c live comparison at `6eec788` covered 96 briefings, eight first-mission endings and ten result cues. Later endings, some voice and music events, and RU page timing in Primitive 03 and Demon 08 remain open. See `.runtime/OPW-47c/summary.md` in the audio worktree.
- The saves worktree `.runtime/OPW-48z-saves` contains `report.md` for hidden passengers and on-foot units. In `saved-outro.md` at `2babe58`, both W300 and W450 restores matched all 6,866 sampled ticks through the fallback. Null does not play audible narration or test the desktop. Old original saves and the missing three ticks of archived AH11 remain unverified.
- INC-033 remains open for paired visual captures of victory and defeat, progression after the menu and comparison of the statistics with original results.
