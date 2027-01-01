# OPW-59 campaign results

## 30. Demon I recap

The [OPW-55 captures](OPW-55-campaign-results.md) compare time since Escape
in the original with time since page start in OpenPW. For a recap with a
terminator, `PwBriefingCrawl.Travel` and `PwBriefingWidget` place the first
row at `481 - floor(elapsedMs / 80)` until the final stop. At 7,000 ms this
gives y = 394. The next step to the recorded y = 393 begins at 7,040 ms.
The recordings lack a shared page-start timestamp. They establish neither
the cause of the difference nor a persistent offset. A one-pixel adjustment
would break the matching samples at 1.6, 2 and 12 seconds. We kept the
clock unchanged. A new comparison needs timestamps relative to the first
recap frame in both games. We did not capture new frames.

## 31. First-run prompts after a campaign finale

On direct launch the player can finish a campaign before reaching the main
menu for the first time. The shell map opens setup prompts. In OPW-55
the game selected Single Player behind the prompts. The final prompt then
ran `MainMenuLogic.OnSysInfoComplete`, which selected Main.

`PwCampaignContinuation.OpenSinglePlayer` now appends a callback to the
active setup prompt's Continue button. The engine handles the player's
choices and closes the prompt first. The callback checks for another setup
prompt or opens Single Player. Closing the UI discards the button and its
callback. No pending menu choice survives a UI reset.

We ran [CampaignRoutes](../../tools/tests/CampaignRoutes/README.md) under
Null with English UI, seed 45 and separate profiles. Before the change the
Demon XII victory check failed after both prompts. It passed after the
change with both prompts pending, either prompt alone and both complete.
Elf IX also passed with both prompts pending and unlocked Elf X. We checked
Back to Main on each terminal route. Demon I advanced to II on a fresh profile.
The hook forces the outcome and records progress. Null skips movie playback.
