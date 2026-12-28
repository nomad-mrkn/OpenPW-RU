# Briefing locale regression

Start in the OpenPW repository root after building the engine and mod. Use .NET SDK 10.

```powershell
rtk dotnet run --project tools/tests/BriefingLocale/BriefingLocale.csproj -c Release -- mods/pw/fluent
```

The probe reads prebuilt assemblies from `engine/bin`. For a separate QA build, pass `-p:OpenRABin=<absolute path to the build directory>` before `--`. Use a clean, isolated build output for the probe. It reads the EN and RU mod catalogs. It uses in-memory Fluent bundles to exercise blank, absent, stale and mismatched entries. It never opens a window or loads a map.

Expect 37 PASS lines and exit 0. A fallback keeps the header supplied by the map or the artwork for the button. A map cannot assign these UI labels through its own bundle. The map UID checks here test key selection. Compare the catalog IDs with independent campaign recordings when changing mission data. Test the constructor and screen layout separately.
