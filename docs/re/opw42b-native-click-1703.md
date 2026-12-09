# OPW-42b native Continue verification

The focus build is OpenPW-RU `10642a67d78f266106fdcf3fe6c82f48ff9bc5a7`,
tree `ccc13f8cd5641aee5ad73fd9cdf61e19b7551829`, with OpenRA
`c544bb8307000ad8d9c5e4ae5647cba2297ab933`. Tick 1703 reused the
authenticated 1688 build, four-race visual and offline evidence, stock
P01 and E01 HWND traces, and candidate crawl and keyboard traces. The
only new live route used a private copy of that delivery to click P01
Continue after the crawl completed.

The stock point is in 800×600 client coordinates. The observed stock
button begins at y=550. The candidate test measures its visible button
by comparing the idle frame against the installed picture in the
lower panel. The corresponding point preserves its proportional
offset in that measured rectangle. On this build the measured
rectangle is `(354, 550, 457, 585)` in all four races and the mapped
point is `(400, 568)`. The earlier reading placed the click at y=548
according to tick 1608's trace. In the 1688 observations the story
continues and the stock simulation tick stays at zero after that
point, then advances after the native click. The candidate likewise
keeps the briefing open after y=548.

The replay exercises the existing paired crawl timing, clipping,
Cyrillic pitch and licensed glyph assertions. The candidate controls
cover early mouse Continue, completed mouse Continue, completed Enter,
and early Escape. Completed mouse Continue requires the same settled
story pixels as completed Enter and at least the existing 3.4-second
settle interval. Positive simulation ticks in stock and campaign
triggers in the candidate establish the transition to gameplay.

## Focused replay

```powershell
$py = 'D:\PW\primitive-wars-goal\.venv\Scripts\python.exe'
$run = '.runtime/opw42b-native-click-1703'
& $py -B tools/tests/BriefingReveal/native_click.py --manifest "$run/manifest.json" --output-dir "$run/focused"
```

`native-click-replay.json` records the build, exact pytest invocation,
exit, output pins and verifier file pins. The lane's `receipt.json`
includes the separately authenticated build and evidence chain. A pin
uses `path`, `bytes` and the lowercase hex `sha256` of the file.

## Coordinator combined replay

Use one staged combined product build for the candidate captures
and both OPW-42a audit commands. The new manifest follows the focused
manifest schema and points to the combined build's inventory and
combined-build candidate observations. Authenticated stock observations
and measurements can be reused.

Create `audio-receipt.json` with `build` equal to the checked
manifest identity returned by `native_click.build_identity(manifest["build"])`.
That identity contains the source commit, tree, OpenRA revision and a
logical filename to SHA-256 map. The `editions.en` and `editions.ru`
entries each carry `argv`, `exit`, `result` and file pins in `audit`
and `log`. Use the EN raw-span audit's
`OPW42_BRIEFING_AUDIO_PAIRED PASS` and the RU payload audit's
`OPW42_BRIEFING_AUDIO_RU_PAYLOAD_PAIRED PASS`. The binder checks the
command results and audit outputs, all 48 playback traces per edition,
and their recorded mod and engine hashes against the combined build.

```powershell
$run = '.runtime/<combined-replay>'
$audioSha = (Get-FileHash "$run/audio-receipt.json" -Algorithm SHA256).Hash.ToLowerInvariant()
& $py -B tools/tests/BriefingReveal/native_click.py --manifest "$run/manifest.json" --output-dir "$run/replay" --audio-receipt "$run/audio-receipt.json" --audio-receipt-sha256 $audioSha
```

The focused marker applies to the visual and input replay. The paired
marker also requires the audio receipt, matching build identity and
passing audits for both editions.
