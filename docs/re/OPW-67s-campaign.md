# OPW-67s campaign hunting, assembly and research

## Evidence

Inputs were OPW-66o, OPW-66k, OPW-64d, the EN and RU Pw.exe images and
both Jw2_14/Ai_00.txt extracts. The scripts compare equal and set
`SET_HUNT 70`. The RU image SHA-256 matched the pe-ru/pw-exe manifest.
I compared each pair with pefile using `get_data(VA - ImageBase, length)`
and checked both length and equality. These ten OPW-66o pairs matched
(VA / byte count, hex).

```text
421d60/4e9  421f30/480  420d50/711  421561/4ff  41ce78/52f
420eab/6c0  422540/3e7  41ede0/020  41f5f0/0be  4192a0/16c
```

I also matched 421ab2/2ae and 41af27/105 for the dispatch table, wave
and settings. The original games were not traced live.

## Row 13

The state table at 0x421f1a and dispatch table at 0x421ab2 correct the
offset in OPW-66k. At 0x4221f2 the strict integer test is
`100 * strength(5) / (strength(3,4) + 1) < SET_HUNT`. States 6–9 skip.
Campaign recruitment now shares the widened arithmetic in BelowQuota.
Home excludes alarms and outgoing waves. Existing assignments contribute
before new recruits, each of which updates one bucket. The single write
at 0x4222eb agrees with removing wave members from the pending hunt party.

0x41d1c0 stores the closest owner-8 position at startup. OpenPW uses
the main drop-off placement as the slot-zero anchor and Creeps as owner 8.
The stored point guides visible prey selection. A meatless alien still
enables hunting, but sending the party to a vanished alien broke six
campaign checks. With no live prey the order only enables hunting.
The exact native slot-zero mapping and subsequent reacquisition need traces.

## Row 14

Assembly uses the target center directly for units, missing main buildings
or failed routes (0x41ce78, 0x41d15f). Main buildings use the existing
OpenRA path search, ten-step window and spiral (0x48f9d0, 0x41d2f0).
0x41d0a3 multiplies by the per-player ATTACK_MOVE value, default 70.
The 50 percent detour fixture still selects (47,34). Air-only groups
without a ground walker fall back to attack coordinates.

0x421b88 uses unsigned jae to keep the percentage when it is already
at least ATTACK_UNIT. This makes the fixed count a floor. The percentage
now uses the whole army, but only home states 3–5 supply the type-10 wave.
Initial orders, retries and departure use the inclusive radius
`32 * (count / 2 + 8)` (0x421561, 0x421603). The first eight incomplete
updates wait and the ninth departs (0x420f87). Saves record AssemblyUpdates.
An older GatherUntil-only save starts a fresh wait. Subsequent attacks
still share OpenPW's attacking roster. The test Skeleton and replacements
start at (45,43) because (45,41) was already within eight cells.

At 0x421766 a **clear** bit 4 jumps to 0x421819, the order path.
A null object or **set** bit leads to the type-6 lookup at 0x421774.
This reverses the prose in OPW-66o. Campaign alarms release guards with
no valid weapon against any current threat and exclude them from recruitment
for that alarm. This approximates the transition using OpenRA weapon rules.
There is no literal state-6 pool or demonstrated native air flag mapping.

## Row 18

0x41af27 sets UPGRADE_BERY. The existing threshold honors equality and
the -1 worker-demand default. Of the 64 slots at 0x422638, known persistent
targets are gathering 0/11/20/31 and Tyrano Morphosis 24. Tyrano checks
20 before 24, independent of YAML order. The 0x422758 cases map to no
idle producer (0), shortfall (1), missing producer or choice via wanted
and Needed (2/3), disabled, queued or complete (4/5), and an order plus
local debit for a producer pointer. Queued producers are now excluded from
later selections and a shortfall reduces the remaining scan budget without
charging player cash. The original writes 0xec2f30 at 0x4226cc but reads
0xeb9950 at 0x4228a4. Cross-ID reservation is the requested policy.
These instructions alone do not prove the two totals interact.

Runtime evidence is still needed for 0x4178a0, 0x417b70, 0x417ab0,
0x4180f0, 0x418140, 0x4178d0, 0x4183b0, 0x41fae0, 0x48f9d0,
0x406fe0, 0x45bdcb, 0x418bf0 and the target helpers. CHR masks,
actor +0xa0 bits 0x80/4 and +0x58 bit 0x40, the +0x18/+0x1c/+0x20
strength writers and difficulty globals 0xebc470/0xebc490 remain unresolved.
No new difficulty add/subtract behavior was inferred.

## Verification

Git Bash, private engine copy, .NET 10.0.405. The engine Support junction
used Standard RU content for the full YAML run. EN used the installed
OpenRA Content folder and RU used Standard RU Content in separate support
directories. Both content manifests identify the same conversion source.
These are locale checks of the repository fixtures.

```bash
set -euo pipefail
root=$(rtk cygpath -m "$PWD")
export ENGINE_DIR="$root/engine" MOD_SEARCH_PATHS="$root/mods,$root/engine/mods"
export SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy
rtk dotnet build OpenRA.Mods.Pw -c Release -m:1 -p:NuGetAudit=false
rtk dotnet engine/bin/OpenRA.Utility.dll pw --check-yaml
for lang in en ru; do
  export OPENPW_UI_LOCALE="$lang"
  for map in campaign-ai-test combat-test unit-ai-test bot-modules-test; do
    rtk dotnet engine/bin/OpenRA.dll Game.Mod=pw Engine.EngineDir="$ENGINE_DIR" \
      Engine.SupportDir="$root/.runtime/s/$lang-$map" Engine.ModSearchPaths="$MOD_SEARCH_PATHS" \
      Launch.Map="$map" Launch.Seed=45 Game.Platform=Null Launch.Uncapped=true \
      Graphics.Mode=Windowed Graphics.WindowedSize=800,600 Game.FetchNews=false \
      Game.EnableDiscordService=false Debug.CheckVersion=false Server.AdvertiseOnline=false \
      Server.AdvertiseOnLocalNetwork=false Server.DiscoverNatDevices=false Server.EnableGeoIP=false \
      Server.QueryMapRepository=false Game.AllowDownloading=false Debug.SendSystemInformation=false
  done
done
```

Build passed with 0 errors and one existing CS9107 in PwDevilArmament.
YAML passed 109 maps. Both locales reported success and identical results.

| Map | Checks | World tick | Sync hash |
|---|---:|---:|---:|
| campaign-ai-test | 71 | 11493 | -1316484483 |
| combat-test | 514 | 1876 | 1744328826 |
| unit-ai-test | 158 | 4360 | -446195350 |
| bot-modules-test | 37 | 3575 | -2109086801 |

Rollback by reverting this commit and rebuilding. Resume pre-change saves
with their original build to retain the old gathering deadline.
