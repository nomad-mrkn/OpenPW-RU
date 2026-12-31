# Briefing locale regression

Start in the OpenPW repository root after building the engine and mod. Use .NET SDK 10.

```powershell
rtk dotnet run --project tools/tests/BriefingLocale/BriefingLocale.csproj -c Release -- mods/pw/fluent
```

The probe reads prebuilt assemblies from `engine/bin`. For a separate QA build, pass `-p:OpenRABin=<absolute path to the build directory>` before `--`. Use a clean, isolated build output for the probe. It reads the EN and RU mod catalogs. It uses in-memory Fluent bundles to exercise blank, absent, stale and mismatched entries. It never opens a window or loads a map.

Expect 476 PASS lines and exit 0. The test covers the intro header and Continue button across all 48 missions in both locales, plus the campaign converter and Game Info selector. Six checks exercise the optional picture list, including missing and locked files. It rejects duplicate map IDs, malformed page digests, missing Russian text and unintended English overrides. Rebuild OpenRA.Mods.Common with the current campaign menu patch before testing.

For a local content check, append one or more English conversion directories after `mods/pw/fluent`. Each directory must contain all 48 mission folders directly under `maps`. Pass the path to `maps` itself. The test computes the engine UID and feeds the unescaped page to the production crawl selector in both locales. Each directory adds 96 checks. Current maps and the older line-preserving conversion share a page digest. The oldest conversion joins lines and needs its own digest. The synthetic controls cover edited pages, unknown IDs, swapped formats, conflicting IDs and attempts to supply missing mod attributes from the map.

The menu checks generate a synthetic page and a separate Fluent message from one fixture. Each of the four first-mission Russian entries must reject that page. The test then binds its digest in memory to exercise the positive path without modifying any tracked catalog. The test also checks EN fallback, edited text and mismatched map metadata. The optional map check covers the crawl selector only. It does not validate screen layout.

## Headless opening frames

Install the English campaign under `engine/Support/Content/pw` and run the Release probe above to build the startup hook. Run the following command from the repository root with Python and .NET on PATH.

```powershell
rtk python tools/tests/BriefingLocale/run_openings.py --all
```

Expect 96 opening checks. Omit `--all` for the eight first-mission checks. Use `--jobs` to set the number of concurrent clients. Each client writes logs and replays to a temporary directory.

The Null platform skips the normal briefing trigger. The test hook adds the campaign widget to the UI of the loaded mission and calls its normal draw method through the render loop. After one line of travel it checks the first picture, header, button caption, story and active text layout against the selected locale. This test cannot establish pixel, audio or timing parity with the original game.
