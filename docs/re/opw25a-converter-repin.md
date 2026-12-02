# OPW-25a Stage 3A converter re-pin

The worker check compares clean conversions of the published Stage 3A
source against the two inventories authenticated in tick 816. The
coordinator acceptance check repeats the build and conversion and
matches the replacement pins.

## Provenance and comparison

- The historical shared folder supports two interpretations. Its path set
  matches the player installer, while its audio receipt names a different
  manifest. Tick 816 established the shared output baseline and recorded
  the historical invocation as unverified. This lane reproduces the
  supported player mode by calling the same converter entry point with
  all stages and `testMaps: false`, as in `PwContentLogic.StartInstall`.
  It uses a headless C# caller and a fresh output directory.
- The verified Stage 2 CLI used `--install-assets` with an explicit
  output directory and the default developer maps. This lane runs the
  rebuilt OpenRA Utility with the same arguments and a fresh output.
  Both modes read `D:\Primitive Wars`. The available historical receipts
  identify the installation by path. The replacement pins also bind
  each of the 11 required TRC files and 17 skirmish map inputs by SHA-256.
- The previous converter was fork `4a8b183a553c0cd9ee916ad87c2323a88d6832c1`,
  packaged as SHA-256
  `493b011e16d9905021bdda668288b9f2fb9d7072b9ed8890c1e27d203309d9ae`.
  The replacement is published fork `d8735328075a873ec023be93a895b8865e3b8ef1`,
  tree `d67a3d2d5b759b4d5541bc8dbe2e6262ac2f5594`. Both use
  `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.
  The lane builds with SDK `10.0.100` and verifies the six applied patches
  and restored MP3Sharp and Eluant binaries against the tick 823 feed.
- The first diagnostic build showed why runtime DLL hashes matter. Git
  reported success from a nested directory while skipping the patch
  paths. The stock MP3Sharp DLL logged double the decoded byte count
  for 96 mono narrations. This replay sets a Git discovery ceiling,
  checks each applied patch in reverse and verifies the deployed DLLs
  against their authenticated packages before conversion.

## Sprite evidence

Both modes retain the exact manifest path sets and inventory
classification counts. The 221 affected PNGs comprise 116 unit and
building sheets, 57 effect sheets, 44 object sheets and four chrome
sheets. In 19,143 frames, each odd-sized axis moves by exactly half a
pixel toward the integer anchor, while each even-sized axis keeps its
previous value. The comparison retains every indexed frame value,
packed rectangle and non-frame PNG chunk digest. The packed image data
and all non-frame chunks agree byte for byte.

For example, `units/wild-picatyrano.png` frame 0 retains rectangle
`0,0,186,327` and changes its anchor from `0,-39.5` to `0,-40`.
The sheet SHA-256 moves from
`20a419fd7bc5dfff7f25d5b04375ff9428b29f9ae678b30d9b42242d25cead47`
to `b2d3e6a5e1370cfe24b635c506a022669134669a1dcab3206d0fd4e90fe9066e`.

## Previous and replacement pins

All values below are SHA-256. The manifest lists output paths, so the
same manifest can bind inventories with different file hashes.

| Mode | Manifest, previous and replacement | Previous inventory | Replacement inventory |
|---|---|---|---|
| Player, compared with tick 816 shared content | `c3c25fd56d6fafda8c7f8dce59d5119db738c88402e3bf7fe2863d3fa43c84b4` | `c316f4f56cb0def78ff47e4216e31fbbb0de6267187ada105a1ecfae454f0225` | `150fc80d32137cfee3bbb880b5930836d190e5b88119276340b579be0d0e9ae5` |
| CLI, including developer maps | `07212f87c5231223451128eae227d26f3e798ffeb5a07ec203d0d96a59ab3d63` | `66c520c87e0a9fbdff8c93f89cdb2365d82961e84f7d0d7da8189dd3dcbead9c` | `dc2bb207740a45ea5f700fd1762c2f4166c30c25c04cc3f5234c5e916751e496` |

The player inventory has 1,349 entries. It retains 1,127 entries
byte for byte and records one difference in addition to the 221 sheets.
The shared audio receipt SHA-256 was
`b891911a2813654b1cce6c34893556707826c9efd57cac5038a1df06f79668a3`.
The fresh receipt SHA-256 is
`dd57d6e1b28fd02bd86fef5dcb057a8ab3f723ca6aa0096e43b28991634410b9`,
matching tick 792's player reconversion. Its only changed field is the
embedded manifest SHA-256, which now matches the enclosing manifest.
All 680 audio receipt rows agree with the shared baseline. The CLI
inventory has 1,403 entries and retains 1,182 byte for byte. Its audio
receipt retains SHA-256
`24f0209a4da5bd8f3be083d3f51652904d20d5129fc961ecd52e27991324a504`.

The OPW-24 input lists retain the relative path, dimensions, layout and
input SHA-256 for each PNG. The 369-entry player list is pinned to
`5aeacb479424da81f20a1aba822e0de9a9a47fe7863026a6163f4fe3adee5937`.
The 378-entry CLI list is pinned to
`303b08bbd681d60b4d526bb0cf8888cbdc593729826f59e000d7e9942b657851`.

## Coordinator replay

Run once from the worker worktree at the published fork revision.

```powershell
& 'D:\PW\primitive-wars-goal\.venv\Scripts\python.exe' -B .runtime/opw25a-converter-repin-830/replay.py --expect .runtime/opw25a-converter-repin-830/run-nzc15htn/replacement-pins.json
```

The invocation creates a fresh build, conversion and cache root under
`.runtime/opw25a-converter-repin-830`. It matches both manifest and
inventory digests, the per-mode PNG input lists and detailed comparisons,
and the installed input hashes against the worker pins. The worker's
`run-nzc15htn/receipt.json` records all 27 successful commands, source
and build identities, and fixture and output hashes. Each inventory
matched its repeat byte for byte. The 14 focused pytest checks and Ruff
passed. The worker marker is `OPW25_STAGE3A_CONVERTER_REPIN PASS`.
Coordinator replay remains the OPW-25a acceptance gate.
