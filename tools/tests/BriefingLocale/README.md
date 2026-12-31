# Briefing locale regression

Start in the OpenPW repository root after building the engine and mod. Use .NET SDK 10.

```powershell
rtk dotnet run --project tools/tests/BriefingLocale/BriefingLocale.csproj -c Release -- mods/pw/fluent
```

The probe reads prebuilt assemblies from `engine/bin`. For a separate QA build, pass `-p:OpenRABin=<absolute path to the build directory>` before `--`. Use a clean, isolated build output for the probe. It reads the EN and RU mod catalogs and uses in-memory Fluent bundles to exercise blank, absent, stale and mismatched entries. It does not start a game.

Expect 623 PASS lines and exit 0 with the current catalogs. The test covers the intro header and Continue button across all 48 missions in both locales, the campaign converter, Game Info and the first speaker in a dialogue. Six checks exercise the optional picture list, including missing and locked files. The probe checks 204 distinct map IDs, including 60 additional IDs from the current exporter and v0.7.4-RU. It rejects duplicate IDs, partial matches, malformed page digests, missing Russian text and unintended English overrides. Rebuild OpenRA.Mods.Common with all three campaign menu patches before testing.

For a local content check, append one or more English conversion directories after `mods/pw/fluent`. Pass each path to `maps` itself, with all 48 mission folders directly inside it. The probe computes the engine UID and reads the header and story from the map rules in both locales. These add 192 checks per directory. Each mission with a primary or alternate UID adds six more checks for the menu title, objective and full briefing using the actual `map.ftl`. A full set adds 480 checks. Expect 1,103 PASS lines for one such directory and 1,583 for two.

Fresh Elf IX maps keep the opening of IX and use the objective of XII. The new UID is an approved alias. The mod catalog pins the SHA-256 of the active English objective and supplies the matching Russian translation. Test both a single-edition import and a second import with `--recap-source`. The extra recap cannot authorize an edited objective or change the UID.

Primary, alternate and legacy line-preserving conversions share a story digest. The oldest conversion joins lines and needs its own digest. The menu accepts only primary and alternate IDs. Synthetic fixtures cover edited pages and dialogue, unknown IDs, swapped formats, conflicting IDs and attempts to supply missing mod attributes from the map. For each first mission the probe checks rejection of a synthetic page, then binds its digest in memory to exercise the positive path. It also checks English fallback and mismatched map metadata.

## Headless opening frames

Use a private copy of the engine and its support directory. Install the campaign converted from English media under `engine/Support/Content/pw` and run the Release probe above to build the startup hook. Run the following command from the repository root with Python and .NET on PATH.

```powershell
rtk python tools/tests/BriefingLocale/run_openings.py --all
```

For a separate installation converted from Russian media, use the native source check in both interface languages.

```powershell
rtk python tools/tests/BriefingLocale/run_openings.py --native-ru --all
```

Select the mode by source media. With English maps, the Russian interface uses the verified translation. With Russian maps, both interfaces keep the original title and story. The native check compares the laid-out characters with the source in order, ignoring whitespace. It also checks the Russian header, the native text layout and the normal and hover images for Continue. Both modes check the localized button caption and require two consecutive Escape presses before widget removal to trigger just one close callback.

Expect 96 opening checks. Omit `--all` for the eight first-mission checks. Use `--jobs` to set the number of concurrent clients. Each client writes logs and replays to a temporary directory.

The Null platform skips the normal briefing trigger. The test hook adds the campaign widget to the UI of the loaded mission and calls its normal draw method through the render loop. After one line of travel it checks the first picture, header, button caption, story and active text layout against the selected locale. This test cannot establish pixel, audio or timing parity with the original game.

For the separate victory recap and final scroll position checks, see [OPW-55](../../../docs/re/OPW-55-campaign-results.md#input-timing-and-rendering).
