# OPW-29 global event announcements

The mod baseline is `c2dd5d33f07277decfb08d78d06b9bbf8de18729`. The engine
baseline is `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.
Addresses below are for the unrelocated Russian `Pw.exe`.

| Russian input | SHA-256 |
|---|---|
| `Pw.exe` | `15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8` |
| `Jw2_05.trc` | `709b62bc931d78ceae6acf9d3be7e1bb3e0d5a3a95499c966061c64f352c6bb3` |
| `Jw2_09.trc` | `0d808f18f620fcc8a17eacc77bb5984e86084cd21af0c1d7ab74d88a6fc5fd90` |

OPW-7's tick 605 receipt authenticates the Russian executable and global archive.
OPW-12b's tick 753 replay verifies CHR WAV PCM preservation. OPW-12c's tick 757
replay verifies the converter's output through the pinned engine loaders. This
audit reads the source entries again for event attribution. It uses the emitted
`ui-NN.wav`, race attack aliases and `Built` voice sets.

## Research completion

The producer checks its progress at `0x4570e4` and commits the research through
`0x476970` at `0x4570f6`. The owner comparison at `0x457104` gates marker 1
and the call to `0x462849`. That helper reads the owner's race and plays global
entry `29 + race` through `0x462366`. At tick 832 in Russian P01, Improve
StoneTower Detection completed at the Sanctuary (type 96), followed by marker
1 and entry 29. The separate caller of the state mutation at `0x45f545` has no
such audio call. Bind the announcement to a successful producer completion.

| Owner race | `Jw2_05.trc` entry | Converted file |
|---|---:|---|
| Primitive | 29 | `ui-29.wav` |
| Elf | 30 | `ui-30.wav` |
| Tyrano | 31 | `ui-31.wav` |
| Demon | 32 | `ui-32.wav` |

All four WAV payloads are byte-identical across the installed RU and EN
editions. The trace establishes the Primitive runtime selection. The indexed
dispatch and the archive establish the other three mappings.

## Construction completion

The first completion chain finalizes the site at `0x45e421`. The local builder
owner branch calls `0x462680` at `0x45e436`; the alternate finalization chain
calls the same helper at `0x45fbbd`. The helper looks up the builder's type,
reads its group 8 count, and queues the type's group 8 clip at pan and distance
zero through `0x462306`. At tick 561, P01 BuildMan (type 0) completed a House.
The helper's live CHR group base and the queued sample index were both 44.
Marker 2 followed at that same tick.

| `Jw2_09.trc` entry | Worker voice set with a group 8 clip |
|---:|---|
| 0 | `primitive-buildman` |
| 16 | `elf-wizard` |
| 23 | `elf-manaspread` |
| 27 | `elf-angelelf` |
| 32 | `tyrano-dinos` |
| 48 | `demon-insect` |

Each listed set exports one `<voice-set>-built-0.wav`. These six PCM payloads
match across the installed editions. A group 8 payload establishes the clip
for that actor type when it builds. In the baseline rules the Wizard is the
Elf builder. Retain the available ManaSpread and AngelElf voices.

The baseline calls `IVoiced.PlayVoice("Built")` as it releases the builder,
using the engine actor voice channel. A pending work or acknowledgement sound
can block that channel. `ConstructionCompleted` instead selects the existing
`Built` pool and uses head-relative world playback, matching the reference's
global dispatch without contending for the worker's actor voice channel.

## Under attack

The unit and building damage paths reach `0x458203`. The victim must belong to
the local player and the attacker must have a different owner. A shared
10,000 ms wall-clock gate is consumed before marker 0 admission by `0x40dd20`.
Only an admitted marker calls `0x46288b`, which selects
`9 + 2 * race + random(2)`. At P01 tick 10, marker 0 admission led to entry 10.

| Victim race | `Jw2_05.trc` entries | Converted file stems |
|---|---|---|
| Primitive | 9, 10 | `primitive-under-attack-1`, `primitive-under-attack-2` |
| Elf | 11, 12 | `elf-under-attack-1`, `elf-under-attack-2` |
| Tyrano | 13, 14 | `tyrano-under-attack-1`, `tyrano-under-attack-2` |
| Demon | 15, 16 | `demon-under-attack-1`, `demon-under-attack-2` |

All eight RU PCM payloads differ from the corresponding EN payloads. The
converter already writes the RU alias from the corresponding local archive
entry. The existing `Speech/BaseAttack` pool keeps those variants and uses
OpenRA's shuffle without replacement. The original draws independently.

## Adjacent events

- The item creation path around `0x45704f` adds marker 1. Its marker is
  independent of the owner-race research cue.
- After successful allocation at `0x4572b6`, the local-owner path at
  `0x45736b` adds marker 2 and `0x457375` calls `0x4625cf` for the newly
  produced actor. This helper reads its CHR group 7 count and queues a
  head-relative clip. In a separate P01 run, training a BuildMan at the
  Sanctuary produced marker 2 and queued sample 43 at tick 271. Sample 43 was
  the live group 7 base for type 0. This separate production cue requires a
  group 7 export since the current converter skips that group.
- `0x462870` selects global entry 2 on rejected actions, including failed
  construction placement paths at `0x45e351` and `0x45fc31`. Keep that
  feedback distinct from construction completion.
- The result UI calls `0x46248d` from `0x46ab5f` and picks entry 6 or 7.
  The baseline already binds both files to mission outcomes.
- OPW-33's `audio-unit.json` assigns the per-actor level-up effect to
  `Jw2_11.trc#entry=23&effect=23&slot=0`. OPW-33 covers action sounds and that
  effect. OPW-29 covers the head-relative group 8 cue.

## Coordinator bindings

Apply these edits with the shared gameplay files and OPW-30. The lane compiled
all three insertions on local copies of the gameplay files against the pinned
engine. `PwEventAnnouncements.cs` contains the dispatch methods.

1. In `OpenRA.Mods.Pw/Traits/Population.cs`, replace the `if (isUpgrade)`
   statement inside `PwProductionQueue.BuildUnit` after the `done == null`,
   out-of-world and dead checks. Keep the existing item branch and
   `EndProduction(done)`.

   ```csharp
   if (isUpgrade)
   {
       var upgrades = Actor.Owner.PlayerActor.Trait<PwUpgrades>();
       if (!upgrades.IsResearched(unit.Name))
       {
           upgrades.Complete(unit);
           PwEventAnnouncements.ResearchCompleted(Actor.Owner);
       }
   }
   ```

2. In `OpenRA.Mods.Pw/Traits/Buildings/UnderConstruction.cs`, keep the
   dead/disposed guard and worker placement inside the frame-end callback in
   `ReleaseBuilder`. Replace the remaining local-owner check and
   `IVoiced.PlayVoice("Built")` loop with
   `PwEventAnnouncements.ConstructionCompleted(worker);`.
3. In OPW-30's `PwMinimapAttackIndicator.INotifyDamage.Damaged`, call
   `PwEventAnnouncements.UnderAttack(local);` only after a successful
   `TryAdd`. In the tested OPW-30 snapshot, the resulting block is

   ```csharp
   var position = self.CenterPosition;
   if (world.Map.Contains(world.Map.CellContaining(position)) && TryAdd(Game.RunTime, world.WorldTick, position))
       PwEventAnnouncements.UnderAttack(local);
   ```

   In `mods/pw/rules/player.yaml`, remove the entire stock `DamageNotifier`
   stanza and its comment when enabling the OPW-30 trait. That leaves one
   attack admission point for speech and the minimap.

For group 7 integration, the separate converter change belongs in the
`VoiceGroups` table in `OpenRA.Mods.Pw/AssetInstaller/Units.cs`. Associate the
new voice label with the CHR group, then dispatch it from the produced actor
when the normal unit production path successfully introduces it to the world
for its local owner. Include a naturally completed order in the focused check.

## Replay and acceptance

The disposable Russian P01 run used the lane's own HWND and the
`launch_windowed.py --parallel` path. The launch image SHA-256 was
`2541adf6e952a6c2a1c7397c856c7e7cff18e59e5ecfce07af8461bac17306cd`.
The 47-file source inventory matched after the run. The verified game window
was 800 by 600. Select the Sanctuary, click Improve StoneTower Detection, then
select BuildMan, open Build and place a House. The reference script reads the
camera and actor positions before choosing the selection clicks and uses
PostMessageW for input. Hooks record markers at `0x40dd20`, event entries
at `0x462849`, `0x462680` and `0x46288b`, and the playback index in EAX at
`0x462366` and `0x462306`.

The lane keeps `reference.py`, both traces,
`audio-global.json`, the compile overlay and all logs under
`.runtime/opw29-event-announcements-876/`.

| Trace | SHA-256 |
|---|---|
| `p01-event-final/events.jsonl` | `5b7a2933800de20951c31fb75e110f60d0a77dc6a70b7231a5824f28a4020c30` |
| `p01-training/events.jsonl` | `7fe33aaf68c1ee3ada548a0e9e211dc83cd892ed431720463644d5b4970139de` |

Run these commands from the worktree root in Git Bash.

```bash
lane=.runtime/opw29-event-announcements-876
python=D:/PW/primitive-wars-goal/.venv/Scripts/python.exe
test_file=tools/tests/EventAnnouncements/test_event_announcements.py
OPW29_RU_SOURCE='D:/Primitive Wars' OPW29_EN_SOURCE=D:/PW/game-src \
  OPW29_EVENT_TRACE="$lane/p01-event-final/events.jsonl" \
  OPW29_TRAINING_TRACE="$lane/p01-training/events.jsonl" PYTHONDONTWRITEBYTECODE=1 \
  "$python" -m pytest -q -p no:cacheprovider "$test_file"
"$python" -m ruff check --no-cache "$test_file"
"$python" -m ruff format --check --no-cache "$test_file"
"$python" "$lane/build.py"
```

The five focused tests, both Ruff checks and the Release compile passed. The
compile used .NET SDK 10.0.100, one MSBuild worker and the assemblies in the
coordinator's tick 872 release stage. The coordinator still needs to apply the
three bindings and verify audible research and construction completion across
one mission per campaign race. For attack audio, verify a unit and a building
can each trigger the warning, and that rejected or cooldown-limited markers
produce no warning.

## Tick 901 training completion

Tick 882's `delivery-authentication.json` authenticates the retained Russian
P01 training observation. At tick 271, BuildMan finished training at the
Sanctuary, marker 2 was admitted, and sample 43 played from the live CHR group
7 of type 0. Tick 900's `integration.json` identifies the implementation
baseline `e5f3a888f353b0629c1e0c2dd2c11464dc8854aa` and authenticates the
OPW-30 marker replay. Both receipts use the engine revision above. The
description of group 7 as unplayed in `docs/formats/chr.md` conflicts with
the retained training observation. The converter follows that observation.

`ProductionQueue.BuildUnit` reports success when a producer accepts the
spawn and the queue item ends. In the pinned engine, `Production.DoProduction`
enqueues a frame-end action that creates and adds the actor, then notifies
`INotifyProduction` on the producer if it is alive. Scripted production also
raises this notification. `PwProductionQueue` brackets its base call's
spawn action using the engine's FIFO frame-end actions so only that queue's
successful spawn can announce. Upgrade and item completion follow their
existing branches. The handler uses the produced actor's ownership and
`Trained` voice pool. It plays through the same head-relative world sound
path as the construction completion cue.

The Russian and English unit conversions produced the same voice mappings
and 51 group 7 WAV stems. Eleven of those clips have different PCM between
editions. The Russian BuildMan clip contains 31,866 PCM bytes, with SHA-256
`4c157be453ceb13b87b3e9108549eebea563a3049b7ad73a8140ac52daf4c59e`,
matching group 7 of entry 0 from `Jw2_09.trc`. Run the installer `units` stage
again on previously converted content to generate the new WAVs.

The focused probe runs `Units.Export`, compares the WAV inventory and voice
mappings, and checks Russian BuildMan's PCM against the archive. It drives
training orders in a minimal OpenRA world and captures playback through the
engine WAV loader. A blocked exit stays quiet until training successfully
retries, when exactly one head-relative cue plays. A scripted spawn on the
same frame, standalone scripted production, a separate queue on the same
factory, remote training, and a voice set without `Trained` stay quiet.

From the worktree root, build the overlay and probe with .NET SDK 10.0.100.
The lane's overlay project compiles every overlay C# source against the
engine assemblies from the tick 872 release stage. The paths in this check
refer to the retained lane artifacts.

```powershell
$lane = '.runtime/opw29-training-cue-901'
$sdk = 'D:/PW/primitive-wars-goal/.runtime/coordinator/tick868-20261202/sdk/dotnet.exe'
$bin = 'D:/PW/primitive-wars-goal/.runtime/coordinator/tick872-20261203/stage'
$python = 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe'
$test = 'tools/tests/EventAnnouncements/test_training_cue.py'
& $sdk build "$lane/overlay/OpenRA.Mods.Pw.csproj" -c Release -m:1 --disable-build-servers "-p:EngineBin=$bin" -p:NuGetAudit=false
$overlay = (Resolve-Path "$lane/overlay/bin/Release/net10.0").Path
& $sdk build tools/tests/TrainingCue/TrainingCue.csproj -c Release -m:1 --disable-build-servers --artifacts-path "$lane/recheck" "-p:EngineBin=$bin" "-p:OverlayBin=$overlay" -p:NuGetAudit=false
$env:OPW29_RU_SOURCE = 'D:/Primitive Wars'
$env:OPW29_DOTNET = $sdk
$env:OPW29_TRAINING_PROBE = (Resolve-Path "$lane/recheck/bin/TrainingCue/release/TrainingCue.dll").Path
$env:OPW29_TRAINING_OUTPUT = Join-Path (Resolve-Path "$lane/recheck").Path 'converted'
& $python -B -m pytest -q -s -p no:cacheprovider $test
& $python -B -m ruff check --no-cache $test
& $python -B -m ruff format --check --no-cache $test
```

Tick 901 returned `OPW29_TRAINING_CUE_FOCUSED PASS`. The Release overlay
and probe builds, archive cross-check, and both Ruff checks passed. The
local receipt is `.runtime/opw29-training-cue-901/delivery.json`.
