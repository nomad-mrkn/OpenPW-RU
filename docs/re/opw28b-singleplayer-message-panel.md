# INC-023 single-player message panel

## First bad revision

OpenPW `48e45598099228589ffbd1cf2361cae2ae979f0b` introduced the failing route. Its parent opened Options through the regular menu and had no `MSG_BUTTON` or explicit `IngameInfoPanel.Chat` request. The new interface bar wired `MSG_BUTTON` through `InterfaceBarLogic.OpenMenuPanel` to `INGAME_MENU` with `initialPanel = Chat`. `7e8723c6312640052133ca40af2a999293c0a1fd` added P07 to the converter and made the reported campaign route available.

The engine at `48e4559` was OpenRA `release-20250330`. Its `GameInfoLogic` already sets `activePanel` to the requested panel, registers Chat only when there is more than one human lobby client, and populates the panel only while setting up registered tabs. This leaves `CHAT_PANEL` empty when the campaign explicitly requests Chat. The Options callback sees Chat as the active panel, calls `LeaveChatPanel`, and throws on the required lookup for `CHAT_TEXTFIELD`. The same control flow appears in `syw-20250330.2`, OpenRA `4cc9a9f6299c807c373bb233d9729518c0160c77` and the published `a539bcd57def6eab4319c2a34c46635d46a57fd3`. Tick 853 captured the crash and the unmodified package reproduced it in the regression probe. These source and runtime checks date the OpenPW exposure to the Messages binding. The first upstream revision of the latent engine behavior was outside this trace.

The smallest rollback is to set `MSG_BUTTON.IsDisabled` when the non-bot client count is at most one, alongside its Click binding in `InterfaceBarLogic`. That would withdraw campaign Messages. A whole revert of `48e4559` would also remove the race HUD, button layout and selection panel. Later revisions build on those changes, including `74a2706` (shared bar layout), `2f44f0d` (race button labels), `2c52e70` (selection panel meat button), and `e8cb833` (private campaign HUD input). The examined earlier engine pins have the same tab behavior.

## Repair

An explicit Chat request can either be treated like AutoSelect and open a different panel, or represent a request to read mission messages. The dedicated Messages control and the mission notifications supplied through `CHAT_CONTAINER` support the second interpretation. Register and initialize Chat when opened explicitly, then disable its menu text field in a one-human session. This gives Options a real field to release and lets the user return to the message history. The existing more-than-one-human predicate still governs network chat and its focus behavior. The private phrase continues to use the separate HUD field. The engine archive and existing patch and content pins stay in place.

## Replay

The lane uses the tick 852 Windows x64 Release ZIP, SHA-256 `c2c9586e647459f56f16cfc5203c852405446c93d081149e4a194e1cd1b3cd90`, at Stage 3A `25e7fd30bda3c0bbf50122d52318d1f33b1b6878` and effective engine `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`. The `baseline` tree is a local extraction of that ZIP with a copy of the converted content from tick 853. The candidate uses a copy of the extracted game directory with the patched Release `OpenRA.Mods.Common.dll` and its matching PDB. The reproduced Primitive 7 map UID is `639e4981e3c49b45877934bc48ea1b9063fc2d0b`. This exercise directly launches that converted map with its default options and uses a separate support, replay and log directory for each process.

The checked-in `tools/tests/MessagePanel` probe uses the actual Messages and Options button callbacks. The campaign run also checks the read-only history, Resume, and the 10,000-berry private HUD input with no chat notification. The multiplayer host and peer run headless on a loopback port. They check the menu input's normal focus transitions, receipt of the exact phrase as ordinary chat, and no berry grant for either player. The live observer records state and widget coordinates. The live script performs input only by `PostMessageW` to the verified process-owned window, then confirms selection of the Giant after Resume.

The lane's runners, verified inputs, exact subprocess arguments, and per-process receipts are in `.runtime/opw28b-singleplayer-message-panel-854/`. From the worker root, with the lane's verified SDK, package and converted content staged, reproduce with PowerShell. Use fresh case directory names on repeat runs.

```powershell
$r = '.runtime/opw28b-singleplayer-message-panel-854'
$py = 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe'
& $py "$r/prepare-engine.py"
& $py "$r/build.py"
Copy-Item "$r/engine/bin/win-x64/OpenRA.Mods.Common.dll", "$r/engine/bin/win-x64/OpenRA.Mods.Common.pdb" "$r/candidate/OpenPW/game" -Force
& $py "$r/run.py" baseline baseline-verified
& $py "$r/run.py" candidate candidate-verified
& $py "$r/run.py" multiplayer multiplayer-verified
& $py "$r/live.py" candidate-live-1
```

`prepare-engine.py` needs an unused `engine` directory and applies the authenticated LF blob for the pre-existing campaign and settings patch, as tick 852 did. The live runner uses the separate `live-observer/bin/LiveObserver/release/LiveObserver.dll` startup hook built in the lane. The test runner accepts the baseline only when the program exits nonzero and writes the expected exception with the matching stack frame. Candidate checks require exit 0 and zero exception logs.
