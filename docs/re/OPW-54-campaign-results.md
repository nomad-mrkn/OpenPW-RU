# OPW-54 campaign endings and statistics

For the subsequent corrections to routing, input, recap rendering and score
accounting, see [OPW-55](OPW-55-campaign-results.md). This report records the
earlier build.

On 2026-12-31 we compared the local English and Russian editions with OpenPW on
`candidate-075`. This work follows [the INC-033 checks at OPW-49](OPW-49-integration.md#mission-results-and-inc-033).
The earlier port went from a battle message to the table and opened the options
menu on dismissal. It also computed the starting score from surviving actors.
Both choices affected what a player saw at the end of a mission.

## Result pages and navigation

| Outcome | Pages in order | Continue on the table |
|---|---|---|
| Victory with a recap | Victory over the battlefield, scrolling recap over a monochrome view, scores | Start the next mission after the game records the win |
| Victory without a recap | Victory, scores | Same route. Elf II has no recap in either edition |
| Defeat | Defeat over the battlefield, scores | Restart the same mission |

In the original Russian Primitive I victory capture, the recap remained on screen
60 seconds after the first press, past the end of the 55.93-second voice track.
A second press opened the table. In the defeat capture a single press led from
the plaque to the table. The original Tyrano I trace records a further press
from the table to the second briefing. These observations establish the order
of the pages. We did not use the gaps between screenshots to infer exact delays.

OpenPW accepts a fresh press of Continue, Enter, Space or Escape after 800 ms
on each page. Escape on the table restores one in-game menu. The result screen
also restores the HUD if the options menu was open when the game ended. The
recap waits for player input even after the voice ends. The port retains the
5-second interval from the victory cue to the start of speech or score music.
Closing a page cancels its pending sound. The early recorded
`PwCampaignOutroFinished` order lets the mission finish before the player reads
the recap. Older recorded acknowledgements and the headless timeout still work.

Only a private campaign with one human can move on automatically. The game
checks the current world, campaign status, installed map files and destination
again after a movie. It carries over only compatible, visible, unlocked lobby
choices. If the current session lacks the win or a required mission is missing,
the player can still use the menu. A win held in memory after a profile write
error can unlock the next mission for that session. A failed disk write can
still cost the player that progress on exit. Replay playback never starts a
new mission through this path.

## Reading the results

The reference executable has SHA-256
`11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`.
The following addresses are virtual addresses in that x86 build, image base
`0x400000`. We checked the result code against the two local `Jw2_06.trc`
archives and the captured tables. The executable passes the statistics base
`0x549784` at `0x468870`. Add four bytes per player slot to each JW2 offset.

| Column | JW2 offset | During play |
|---|---|---|
| Produced | `0x1454` | Count trained units |
| Killed | `0x14d4` | Include wildlife kills |
| Lost | `0x1494` | Count unit deaths |
| Built | `0x1474` | Count a foundation on placement |
| Ruin | `0x14b4` | Exclude destroyed unfinished foundations |
| Razing | `0x14f4` | Include unfinished enemy buildings and rooted hostile plants |
| Berries | `0x1514` | Count deliveries, excluding grants and refunds |
| Total | `0x15d4`, `0x15f4`, `0x1654`, `0x1674` plus berries | Add production cost and the attacker's own type cost per kill or razing |

All 48 missions start with zero kills, losses, ruins, razings and berries.
Each map's `campaign-score.txt` stores the internal player name, Produced, Built,
starting points and the alliance mask from `P_PLAYE + 0x234`. The loader accepts
one complete set of rows. A missing file, an unreadable file, a malformed
number, a duplicate or a missing player makes the entire mission use actor
costs. Private skirmishes retain their winner-first ordering.

| Per edition | Count |
|---|---:|
| Player slots checked against JW2 | 384 |
| Named participants exported | 230 |
| Initially visible rows | 222 |
| Hidden rows retained for later events and scaling | 8 |
| Visible starting totals that differ from actor costs | 206 |
| Missions with at least one such difference | 47 |

Elf VI is the exception. The other 154 slots have zero in all seven bar
columns, although 15 of them have points. Elf II needs its initially empty
Demon slot for scripted transfers. For Primitive I the local player starts with
9,400 unit points plus 5,400 building points, or **14,800**. The actor sum was
7,900. Tyrano I starts with **10,400**.

At `0x461657` and `0x46165e` the original credits a building and its cost
together. A Primitive I House adds 200 points at 1 HP. Completion, removal and
re-entry, and transfer did not grant a second credit in the port. The original
death path at `0x456eb1` skips the owner's Ruin call for an unfinished site.
The attacker still receives credit at `0x4619b5`. The Demon I event test
exercises a foundation, training, cash, delivery, a wildlife kill and combat.
With the complete import, the two affected rows in column order were `14,2,4,15,3,1,37,13637` for
Primitive and `8,5,2,1,0,3,0,9200` for Demon. The table keeps the snapshot
taken when the widget opens.

The ranking code compares complete alliance masks at `0x412442`. For matching
slots it adds 100,000,000 on victory or subtracts 100,000,000 on defeat. The
original adds points at `0x41279e` and removes the sorting adjustment from the
display at `0x4134fd`. The port keeps the displayed total separate.

The original takes seven maxima at `0x412b39` before skipping zero-production
rows at `0x413270`. In Elf V the hidden Tyrano2 has 16 buildings and the
visible Elf has one. The Elf bar now spans 2 pixels out of 36 instead of 36.
The comparison found all 374 changed pixels inside that bar. The first row
starts at y=85 in an 800 × 600 frame. Subsequent rows advance by 45 pixels.

## Local imports and video routes

Use [the local import instructions](skirmish-and-intro.md#local-import) with
a copy of the matching support profile. Refresh `campaign,chrome` together.
The installer reads `P_SCENA` at `0x8` and `0x1808` for the recap header
and body. It keeps the place, spaces and line breaks. It packs `Jw2_02.trc`
entries 53–57 and 76–77 with palette 52 into `chrome/campaign-outcome.png`.
Older installations can use the fallback plaque and actor totals. Keep the
old build and profile together for rollback and for old saves or recordings.
Converting a map again can change its UID.

The post-victory call at `0x456b94` reaches `0x467441`. For the
[16-entry play disc](../formats/trc.md), `0x58de30` uses four times the
incremented selector plus the race index. The movie follows the score table.

| Mission won | Disc entries | Frames in Primitive, Elf, Tyrano, Demon order | Destination in OpenPW |
|---|---|---|---|
| VI | 8–11 | 172, 140, 159, 207 | VII |
| XII | 12–15 | 914, 971, 1424, 2057 | Main menu |

The optional `--campaign-results` conversion wrote eight frame and audio pairs
to `campaign-movies` using FFmpeg 7.1.1. Together they used 4,986,795,520 bytes.
The player streams 640 × 320 BGRA frames at 15 fps and plays 22,050 Hz stereo
PCM. Missing or incomplete pairs skip the movie. Escape advances once.
A deadline two seconds beyond the expected duration protects the transition if
the audio clock stalls. Checking file lengths cannot detect arbitrary corruption
that preserves the lengths. The game and this repository do not require the
optional videos.

## Checks and local evidence

We used isolated support directories, seed 45 and a private engine with the
solo replay patch from `743258b`. Paths in this section are relative to the
local `.runtime/OPW-54/` directory. This report contains no game assets.

| Check | Result | Evidence |
|---|---|---|
| Russian Tyrano I with normal orders | 16 Move orders. The mission triggered victory at tick 842. The three pages stayed at world tick 1731. The private profile recorded the win and Tyrano II reached playable tick 37. | `integration/score-t01/run.log` and PNGs |
| Russian Primitive IX without orders | The loss triggered at tick 2321. Both pages stayed at world tick 4686. The same mission restarted and reached playable tick 36. No win was recorded. | `integration/score-p09/run.log` and PNGs |
| English and Russian menu already open | Both forced outcomes in both languages restored a single menu with Escape. | `victory/movie-menu/report.md` |
| Original records and row checks | All 384 slots per language checked. All exported counts, points and seven maxima agreed with the source. | `counters/headers.csv`, `counters/final-rows.csv` |
| Renderer | At equal values, 28 bar rectangles matched 16,800 pixels after RGB565 conversion. All 28 Tyrano I borders stayed continuous at 800 × 600 and 1200 × 900. | `outro/visual/report.md`, `outro/visual/scaling.log`, `outro/visual/elf05-compare.log` |
| Forced outcomes on Null | 96 launches covered 48 missions in both languages, 192 result sheets, 888 visible row checks and 94 victory recaps. | `integration/score-final/full/summary.json` and per-map logs |
| Demon I starting scores | The independent probe improved from 2/5 to 5/5. The results hook confirmed the four fallback cases and rejected the intact file under the actor-only expectation. | `counters/fallback/report.md` |
| Full movies after forced wins | All eight imported pairs reached the end without input or timeout. Each VI opened its own VII. All four XII movies returned to the main menu. Each process exited with code 0. | `victory/movie-all/report.md` |
| Video controls | Double Escape, missing files, partial pairs, truncated frames, loss, menu access and natural Tyrano VI completion. A separate stalled-clock check returned control. | `outro/cutscene/summary.txt`, `victory/movie-review/` |
| Strict solo replays | A Tyrano I win consumed 734/734 orders and 732/732 checksums. A Primitive IX loss consumed 1,618/1,618 and 1,616/1,616 with expected exit 1. Neither changed progress. | `victory/movie-menu/report.md` |
| Legacy inputs | Eleven replay controls included wrong map, client, outcome, checksum and digest. W300 and W450 restores matched all 6,866 ticks against the uninterrupted run. | `victory/compat/report.md` |
| Importer tests | 30 Python tests and 10 subtests passed. | `integration/movie-green/converter-check/rerun.log` |
| Clean Release | 30/30 English test maps passed with .NET 10.0.405. The final ticks and sync hashes matched the preceding clean run on all 30 maps. The existing CS9107 warning remains in `PwDevilArmament.cs`. | `test-maps/score-final/clean-release.md` and `comparison.txt` |

The two natural runs used the campaign scripts, hidden SDL windows and silent
audio. The Null matrix forced both outcomes at the start of each map. It checks
the UI, values and controls independently of the time needed to win a mission.
We did not play all 48 missions to completion. The two general test maps
`campaign-items-test` and `completion-cues-test` have English string expectations
that fail under a Russian UI.

The full movie runs used the build before the last score loader fix, with a
hidden SDL window and OpenAL Soft set to No Output. The final matrix and both
natural runs used the corrected loader. The two natural result tables matched
the previous screenshots pixel for pixel.

For Demon I, the complete import gave starting totals of 12,000, 1,400, 100
and 5,800. Without the file, or with a bad number, missing player or duplicate
player, all four slots fell back together to 7,500, 700, 100 and 5,200.
We also held a private copy open with sharing disabled. Windows reported
error 32 on a second read. Both outcomes passed with actor costs, and the
file digest stayed unchanged. The folder package returns a null stream in
this case. This check does not cover an exception after opening the stream.

### Repeat the probes

Follow [the CampaignResults build steps](OPW-48z-integration.md#run-the-results-probe).
Use a private `OPENPW_TEST_SUPPORT` with matching converted content. The normal
probe forces both results. Demon I additionally tests the event counters and
the frozen rows. To test the actor fallback on a damaged copy of Demon I,
set `OPENPW_TEST_EXPECT_ACTOR_SCORES=1` in a separate process. A complete,
unmodified import must fail this negative control.

For the open-menu test, build the same hook and set the same engine, mod and
support paths. Run the following in a fresh PowerShell process with those
variables and `DOTNET_STARTUP_HOOKS` set. Leave uncapped mode off to exercise
the real input timers. The hook waits up to 30 seconds.

```powershell
foreach ($mode in 'won', 'lost') {
    $env:OPENPW_TEST_RESULT_MENU = $mode
    rtk proxy "$bin/OpenRA.exe" Game.Mod=pw "Engine.EngineDir=$engine" "Engine.SupportDir=$env:OPENPW_TEST_SUPPORT" "Engine.ModSearchPaths=$root/mods,$engine/mods" Game.Platform=Null Launch.Map=tyrano-01 Launch.Seed=45 Launch.MaxTicks=10000 Game.FetchNews=false Game.EnableDiscordService=false Server.AdvertiseOnline=false
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
```

## Limits of the comparison

- The original Elf IX request can load the physical XII scenario. The reference
  analysis shows a terminal selector after that scenario. We retained the port's
  Elf IX map and progression to X so players can still reach X–XII. The existing
  Elf IX narration uses XII audio. We lack a live reference capture of that win
  and of the screen following the final XII movie.
- We tested the movie lookup for the 16-entry disc. The other lookup at
  `0x58df30` uses a different layout. The opening path at `0x467503` is separate.
  We checked audio timing without listening on physical speakers.
- Mixed-language profiles retain the source edition's recap text and race
  artwork. Dialogue can remain visible beside the outcome plaque in both games.
  The thin leading 1 in the Russian total can be hard to see against the artwork.
- We checked specific battle events and the starting counters for every map.
  We did not establish every original transformation, cancellation or transfer
  rule, or the exact interval between a change in win state and the first draw.
