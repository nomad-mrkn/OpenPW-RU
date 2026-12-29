# Campaign trigger controls

Run `trigger_pairs.py` against a local OpenPW build on Windows with Python 3.12+
and the installed campaign maps in `%APPDATA%\OpenRA\Content\pw\maps`.
The 44 cases cover missions 02 through 12 in all four campaigns.
Each case launches its map directly on the Null platform in English, with
seed 45, no player orders and a limit of 6000 world ticks.

## Run

From the SDK root in PowerShell, set `DOTNET_ROOT` to the .NET 10 SDK directory.
The following commands build and test the current checkout.

```powershell
$env:Path = "$env:DOTNET_ROOT;$env:Path"
rtk cmd /d /c make.cmd all
rtk cmd /d /c make test
rtk python tools/tests/trigger_pairs.py
```

To test another local build, set `OPENPW_BUILD_ROOT` to the absolute SDK root
that contains its `mods` and `engine/bin` directories. Build that checkout with
the same commands before running this from the checkout containing the tests.

```powershell
rtk python tools/tests/trigger_pairs.py --build-root "$env:OPENPW_BUILD_ROOT" --jobs 4
```

The runner prints the selected build and creates a fresh directory under
`test-results`. Each mission gets its own support directory and stdout log.
The runner removes the temporary Content junction after each launch.
Exit zero requires 44 passes. Inspect the first differing event and final
state in the mission log when a case fails.

## Recorded values

- The 2026-12-29 release entry in the coordinator's `docs/TASKS.md` identifies
  build `93f53911f8e6d6dbbbf442705d87b771e2100fc8` and the local evidence
  under `candidate-073/.runtime/release-073/`. This is the target revision
  for reproducing the recorded sync hashes. The SDK defaults to its own
  checkout, so other revisions can report differences.
- The route names come from `docs/audit/trigger_conditions.csv` at
  `863e9a4`, referenced in the same task log. We use that table for route
  identity only. The older 301-event series belongs to a different build.
- In `trigger_pairs.csv`, `tick`, `hash` and `exit` come from the `idle,en`
  rows of `evidence.csv` (SHA-256
  `61ddca442956f54a6433dfb7bef92dbfc882650200d862c1f7512210ae3a702a`).
  For each mission, verify the raw bytes of its
  `w6000-idle/<mission>-en/stdout.log` in `w6000.zip` against
  `stdout_sha256` before extracting the ordered `triggerID@campaignTick`
  tokens. Keep events at the same tick in log order, including any event
  printed after a loss. Together the 44 logs contain 300 completions.
- The engine reports 40 tick limits (exit 2) and four campaign losses
  (exit 1, elf-03, elf-10, primitive-09 and tyrano-12). A passing control
  reproduces the recorded outcome, including the final world tick and
  signed sync hash. A tick limit does not imply a win.

The EXT labels identify the OpenPW side of each registered pair. These
checks measure local simulation only. They cannot establish any external
match, caption timing or camera framing.
