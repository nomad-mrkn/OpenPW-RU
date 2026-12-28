# Briefing locale regression

Start in the OpenPW repository root after building the engine and mod. Use .NET SDK 10.

```powershell
rtk dotnet run --project tools/tests/BriefingLocale/BriefingLocale.csproj -c Release -- mods/pw/fluent
```

The probe reads prebuilt assemblies from `engine/bin`. For a separate QA build, pass `-p:OpenRABin=<absolute path to the build directory>` before `--`. Use a clean, isolated build output for the probe. It reads the EN and RU mod catalogs. It uses in-memory Fluent bundles to exercise blank, absent, stale and mismatched entries. It never opens a window or loads a map.

Expect 352 PASS lines and exit 0. The first 301 cover fallback controls, the intro header and the Continue button across all 48 missions in both locales. The catalog check rejects duplicate map IDs, malformed page digests, missing Russian text and unintended English overrides. The remaining 51 exercise the campaign converter and Game Info selector. Rebuild OpenRA.Mods.Common with the current campaign menu patch before testing.

The menu checks generate a synthetic page and a separate Fluent message from one fixture. Each of the four first-mission Russian entries must reject that page. The test then binds its digest in memory to exercise the positive path without modifying any tracked catalog. The test also checks EN fallback, edited text and mismatched map metadata. It does not validate installed maps or screen layout.
