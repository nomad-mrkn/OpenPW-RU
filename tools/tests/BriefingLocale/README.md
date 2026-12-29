# Briefing locale regression

Start in the OpenPW repository root after building the engine and mod. Use .NET SDK 10.

```powershell
rtk dotnet run --project tools/tests/BriefingLocale/BriefingLocale.csproj -c Release -- mods/pw/fluent
```

The probe reads prebuilt assemblies from `engine/bin`. For a separate QA build, pass `-p:OpenRABin=<absolute path to the build directory>` before `--`. Use a clean, isolated build output for the probe. It reads the EN and RU mod catalogs. It uses in-memory Fluent bundles to exercise blank, absent, stale and mismatched entries. It never opens a window or loads a map.

Expect 461 PASS lines and exit 0. The test covers the intro header and Continue button across all 48 missions in both locales, plus the campaign converter and Game Info selector. It rejects duplicate map IDs, malformed page digests, missing Russian text and unintended English overrides. Rebuild OpenRA.Mods.Common with the current campaign menu patch before testing.

For a local content check, append one or more English conversion directories after `mods/pw/fluent`. Each directory must contain all 48 mission folders directly under `maps`. Pass the path to `maps` itself. The test computes the engine UID and feeds the unescaped page to the production crawl selector in both locales. Each directory adds 96 checks. Current maps and the older line-preserving conversion share a page digest. The oldest conversion joins lines and needs its own digest. The synthetic controls reject changes to the page, unknown IDs and swapping page formats across IDs.

The menu checks generate a synthetic page and a separate Fluent message from one fixture. Each of the four first-mission Russian entries must reject that page. The test then binds its digest in memory to exercise the positive path without modifying any tracked catalog. The test also checks EN fallback, edited text and mismatched map metadata. The optional map check covers the crawl selector only. It does not validate screen layout.
