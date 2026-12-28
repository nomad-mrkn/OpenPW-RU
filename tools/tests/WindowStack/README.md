# Window stack regression

Run with the .NET 10 SDK and a trusted OpenRA.Game.dll. Set ENGINE_BIN to the absolute directory containing the assembly. Run from this test directory with the SDK on PATH. The project uses a local restore source and has no package dependencies.

```powershell
rtk dotnet build WindowStack.csproj -c Release "-p:EngineBin=$env:ENGINE_BIN"
rtk dotnet ./bin/Release/net10.0/WindowStack.dll "$env:ENGINE_BIN"
```

For an A/B run, build once, then run the same test binary twice with different engine directories. Use separate processes because the UI keeps a static window stack. Check the printed SHA-256 against each input. A passing run exits 0 with `checks=122 failures=0`. A failed assertion exits 1. A crash or missing summary indicates a setup failure.

The fixture uses the engine's Ui.OpenWindow, Ui.CloseWindow, WidgetLoader, focus management and child lists. Reflection supplies the minimal mod data, widget definitions and type caches. A probe widget skips renderer initialization. The test opens a browser under the default root or a nested menu container, then opens and dismisses zero, one or three root prompts before closing the browser.

Each prompt must detach the browser while preserving its parent and siblings. Its dismissal must restore exactly one browser reference and clear prompt focus. Back must remove the browser once, leave the menu intact, empty the stack and release keyboard and mouse focus. In the faulty implementation, three dismissals leave four references and Back removes one.

This test exercises the common window lifecycle. It does not send input, start a game, load saves, render the UI or validate individual button bindings. If the engine changes its private initialization fields, update Configure before interpreting the results.
