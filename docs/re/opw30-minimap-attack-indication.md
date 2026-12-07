# OPW-30 minimap attack indication

## Reference

The probe ran the original English Primitive Man mission 1 in an 800 × 600 window. The parallel launcher checked 41 installation files before copying them and applied its window and multi-instance changes to the disposable copy. The instrumented runs addressed only their own process and window. All 41 installed files matched the baseline inventory again after the capture. The installed `Pw.exe` SHA-256 was `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`. The disposable executable SHA-256 was `4c7fb83f7ca1ff7c90e8cf0b00e4034a47c59148d3d75febbf81d56e089162cc`. The window wrapper ZIP SHA-256 was `0b13ab89a64c9918189b1dadd449ef6ed3cb3b7b19cabd96d8adbd95505bb908`.

The natural first hit at tick 10 took place outside the camera, with player 2 hitting player 0's unit at world pixel `(611, 588)`. The camera covered `(1811, 2091)` to `(2867, 2947)`. The type-zero queue entry projected the victim's tile `(19, 18)` to `(358, 498)` using the minimap origin `(339, 480)`. The center stayed there as the victim moved. A separate controlled case did one point of damage to a local unit inside the camera at `(2759, 2540)` and displayed the same animation at `(425, 559)`. An owned source hitting an owned victim and an owned source hitting a nonlocal victim each reduced HP without advancing the alert timestamp or adding a queue entry.

Each frame consists of nested one-pixel square outlines with a transparent center. The table gives the outer width and the number of outlines per frame. The framebuffer words from outer to inner were RGB565 `9820`, `F800`, and `FB01`, which expand to `#9C0400`, `#FF0000`, and `#FF6108`.

| Frame | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Side in reference pixels | 25 | 23 | 21 | 19 | 17 | 15 | 13 | 11 |
| Outlines | 3 | 3 | 3 | 3 | 3 | 3 | 2 | 1 |

The natural trace captured ten cycles at ticks 10 through 89, one frame per reference tick. The retirement pass at tick 90 still drew frame 7 with the slot already cleared. The first draw through the retirement draw spanned 5,683 ms. The blitter used the full 800 × 600 framebuffer. The controlled marker at `(425, 559)` draws across the side of the 96-pixel map at its largest size.

The ownership branch at `0x458203` checks for local victims and sources owned by a different player. It compares elapsed milliseconds to 10,000 and updates the shared alert timestamp before calling the queue at `0x40dd20`. The controlled on-camera hit at tick 211 opened a new marker. A hit 1,135 ms later left that marker and timestamp in place. Subsequent hits to the same moving unit after 10,299 ms and another 10,078 ms opened fresh phase-zero markers at their new positions. The queue checks all 16 slots and rejects a type-zero entry if an active type-zero entry lies strictly within 480 reference world pixels on both axes. The comparison uses the original world coordinates before tile projection. The retirement and phase wrap are in the draw loop at `0x40dee0`, reached from `0x468ec9` in the minimap presentation routine.

## OpenPW behavior

The ownership checks support a victim-side damage event with no camera gate. The original source ownership comparison also accepts nonlocal neutral actors. The OpenPW player trait listens to positive applied damage and requires an actor source other than the world actor. A marker stores the victim's world position at the hit. Distance uses that position and drawing uses its minimap cell. Repeat gating uses elapsed milliseconds. The logical marker uses two OpenPW world ticks per reference frame and retains its retirement frame at age 160. Exact same-position reappearance and the 15-cell rejection threshold are covered by the focused behavior check. The controlled trace exercised reappearance on a moving victim.

The overlay draws for the local player's view on an open radar, using the existing HUD scale for the outline size and thickness. HUD scaling and spectator exclusion are OpenPW presentation choices. The reference observations were from an active player's window. The existing exposure dots retain their drawing conditions and coordinate calculation. Wave 1 uses the upstream `PwAttackAnnouncement` player trait and its hunter/prey filter. The attack and completion indicators use the same `EXPOSURE_RADAR` projection. Attack speech plays on marker admission. The coordinator owns the paired stock and Wave 1 Windows acceptance.

## Tick 1522 renderer timing

Tick 1521 authenticated a P01 interval of 5,757.1784 ms from first draw to the retirement draw on the two-world-tick cadence. Its retirement draw occurred at age 160. Retaining age 160 as the renderer's retirement trigger at the default 36 ms world step would target 5,760 ms. The owner kept the 5,683 ms stock endpoint and authorized a renderer clock for the normal-speed live game. The logical marker still uses `FrameAt(age)`, including phase seven at age 160 and expiry at age 161. Other game speeds and game replay playback use the logical frames.

The first eligible age-zero draw starts the presentation clock at phase zero. For a radar first drawn later, logical age supplies the elapsed fraction of the 160-tick lifetime. Each presentation phase occupies 71.0375 ms. The first render opportunity at or after 5,683 ms draws phase seven once for retirement, provided the marker is still logically eligible. The next draw omits the marker, and age 161 always suppresses it, including after a missed render opportunity. At normal speed the deadline falls near age 157. The clock stops while the world is paused. Radar visibility, admission, cooldown and speech continue to use their existing gates.

Renderer sampling can delay the measured retirement draw by a frame interval, and a gap spanning a phase can leave that phase unsampled. The stock endpoint is a draw timestamp. The Windows desktop visibility bracket spans first visibility through first absence and includes presentation latency. The existing paired release check retains its own comparison.

The marker probe exercises all eighty phase boundaries and the retirement deadline with a synthetic clock. The minimap fixture supplies a deterministic renderer timestamp while retaining its world-age and geometry assertions, and checks all eighty phases along the same rectangle drawing path. The local P01 run observed all eighty phases in renderer and desktop samples. The retirement draw was at 5,681.6576 ms (age 158), 1.3424 ms before the stock pin. First absence was at 5,689.5593 ms (also age 158), and the age-161 draw confirmed absence. The raw desktop visibility bracket was 5,683.0154–5,699.7397 ms. The paired release check remains pending.

## Checks

The mod pin is `c2dd5d33f07277decfb08d78d06b9bbf8de18729` and the effective engine pin is `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`. The focused project was compiled and run against the accepted Windows package's assemblies from the tick 872 stage. `OpenRA.Game.dll` SHA-256 is `52a50fce9195cc9640537b983aa33c7932d562db2f6e7a04c33457c6c869fa5f` and `OpenRA.Mods.Common.dll` SHA-256 is `4b4e6a324cfe1410cac09c111351908f4e46b3e36aefda6cb0aa015acd3bcdca`.

The instrumented trace check reads `stock-01/events.jsonl` and `controlled-04/events.jsonl` in the lane runtime. Their SHA-256 values are `aa4f2492e87a1919f67f7fcbe676eaef7978ef956564540072a754fad8963a55` and `cae6e9aef495ceee20c2d10555bcb6cc46c61c701b18b8f7a1fcc6ec02ffc603`. It checks the input window, source and victim ownership, projection, framebuffer outline pixels, phase progression and repeated hits. The lane also retains the instrumented runner, static branch dumps, and a compile-only project covering all mod C# sources, including the widget.

For the Wave 1 rebase, build the Release mod against the pinned engine and run the existing behavior assertions against that output from the worktree root:

```powershell
dotnet build OpenRA.Mods.Pw/OpenRA.Mods.Pw.csproj -c Release -p:TargetPlatform=win-x64 -p:CopyOpenRAFiles=true
dotnet run --project tools/tests/MinimapAttackIndicator/MinimapAttackIndicator.csproj -c Release
```

The following commands record the historical lane check against the original sources and assemblies. The Frida capture commands use fresh output names on a replay.

```powershell
$r = (Resolve-Path '.runtime/opw30-minimap-attack-indication-876').Path
$py = 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe'
$sdk = 'D:/PW/primitive-wars-goal/.runtime/coordinator/tick868-20261202/sdk/dotnet.exe'
$bin = 'D:/PW/primitive-wars-goal/.runtime/coordinator/tick872-20261203/stage'
$env:DOTNET_CLI_HOME = "$r/.dotnet"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
& $py -B "$r/verify-reference.py"
& 'D:/PW/primitive-wars-goal/.venv/Scripts/ruff.exe' check --no-cache "$r/verify-reference.py"
& $sdk build tools/tests/MinimapAttackIndicator/MinimapAttackIndicator.csproj -c Release -m:1 --disable-build-servers --artifacts-path "$r/focused-published" "-p:EngineBin=$bin"
& $sdk "$r/focused-published/bin/MinimapAttackIndicator/release/MinimapAttackIndicator.dll"
& $sdk build "$r/compile-mod.csproj" -c Release -m:1 --disable-build-servers --artifacts-path "$r/compile-mod" "-p:EngineBin=$bin"
git diff --check
```

The completed capture commands were `& $py -B "$r/record.py" stock-01 32` and `& $py -B "$r/record.py" controlled-04 37`. `record.py` uses `launch_windowed` in parallel mode and closes the process it started. The plan label `repeat_same_place` identifies the same victim, which moved before the next hit. Earlier controlled runs lacked full timestamp and queue readback or timed out before campaign entry. The two accepted traces contain the assertions used for this increment.
