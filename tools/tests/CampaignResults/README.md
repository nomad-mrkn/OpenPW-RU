# Campaign results smoke test

Use Tyrano I for all three checks. Run each in a separate process with a fresh private profile. You need the .NET 10 SDK, a matching OpenPW build and a [fresh campaign and chrome import](../../../docs/re/skirmish-and-intro.md#local-import).

## Run one case

Copy the [CampaignRoutes PowerShell example](../CampaignRoutes/README.md#one-case-on-windows) into a scratch script. Keep its temporary support directory, private content copy, log and replay paths, and `Game.Platform=Null`. Set `PW_CONTENT` to your imported `Content/pw` directory. Make these edits before running from the repository root.

1. Replace both occurrences of `elf-09` with `tyrano-01` for the file check and `Launch.Map`.
2. Build `tools/tests/CampaignResults/CampaignResults.csproj` with the same `EngineBin` and output directory. Set the child's `DOTNET_STARTUP_HOOKS` to `"$run/hook/CampaignResults.dll"`.
3. Replace the three `OPENPW_ROUTE_*` assignments with the block below. Keep `OPENPW_UI_LOCALE` at `en` for English or use `ru` for Russian.

```powershell
$start.EnvironmentVariables.Remove('OPENPW_TEST_EXPECT_ACTOR_SCORES')
$start.EnvironmentVariables.Remove('OPENPW_TEST_EXPECT_ORDER_FALLBACK')
$start.EnvironmentVariables.Remove('OPENPW_TEST_RESULT_MENU')
```

For a menu check, add this line after the block. Use exactly `won` or `lost`, one per run. This mode requires a local `tyrano-01` mission and rejects replays.

```powershell
$start.EnvironmentVariables['OPENPW_TEST_RESULT_MENU'] = 'won'
```

## Read the result

Require exit code 0 and the matching final message. These examples come from English Tyrano I runs. The world tick can vary.

| Menu variable | Expected message |
| --- | --- |
| Unset or empty | `Campaign results passed for tyrano-01 (en): victory and defeat, rows=4, sheets=2.` |
| `won` | `Menu after won at W9: True.` |
| `lost` | `Menu after lost at W9: True.` |

The default check sets both outcomes at tick zero. It checks the result pages, focus, input, row values, ordering and column maxima. Four rows count visible players. Two sheets mean the hook opened both outcome images. If fewer load, check the chrome import even if the fallback passed.

Menu mode replaces the tick-zero check. The hook opens Options, completes or fails the objective and waits for GameOver. It checks that the HUD returns, late berry deliveries leave the displayed totals unchanged and Escape advances the paused pages. Victory includes a recap. After scores, exactly one menu must remain open. Keep the printed run directory for diagnosis if the hook times out or reports an exception.

Neither check plays through the mission or compares rendered pixels, sound or all score rules with the original game. Use [CampaignRoutes](../CampaignRoutes/README.md) for Continue and the next destination, and the [interactive checks](../../../docs/re/skirmish-and-intro.md#campaign-results-and-controls) for presentation and natural outcomes.
