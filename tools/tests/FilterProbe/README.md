# Load game filter regression

Use the .NET 10 SDK. Set ENGINE_BIN to the full path of a trusted engine build with its dependencies. Set EMPTY_TEST_DIR to a fresh, empty directory for this test. From this project directory run

```powershell
rtk dotnet build FilterProbe.csproj -c Release
rtk dotnet ./bin/Release/net10.0/FilterProbe.dll "$env:ENGINE_BIN/OpenRA.Mods.Common.dll" "$env:ENGINE_BIN" "$env:EMPTY_TEST_DIR"
```

Check the printed DLL hash and the process exit code. The test calls the real load browser methods with synthetic rows. A visible second selection must remain selected. An empty result must clear selection. Four refreshes of the empty directory must leave no stale rows. The test uses private fields for setup and checks. Update the fixture if those fields change. For the UI check, use one disposable save, toggle the filter four times, check that Delete All counts one and choose Cancel. No deletion is required.
