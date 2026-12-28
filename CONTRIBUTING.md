# Contributing to OpenPW

Thanks for helping. OpenPW recreates Primitive Wars on the OpenRA engine. This guide says how to send changes so
they can be merged without rework. It applies the same way to changes written by people and by AI agents.

## Before you start

- **One topic per pull request.** A bug fix, a feature, or a set of findings. Several small pull requests merge faster
  than one large one.
- **Start from the current `main`,** and rebase onto it before you open the pull request.
- **Ask first for larger features** (new options, new screens, translations, changes to how the campaign plays) by
  opening an issue. Some design decisions are already made; see [Design decisions](#design-decisions).
- **Engine bugs** belong in our engine fork (`iakraptis/OpenRA`, the commit pinned in `mod.config`), not in this
  repository. Report them as an issue there rather than patching the engine from here.

## Code

- **Mod code goes in `OpenRA.Mods.Pw`.** Rules, sequences and chrome go in `mods/pw`.
- **No engine patches.** Don't apply patches to the engine at build time. If a change needs the engine, report it, or
  find a way to do it from the mod.
- **No new packages or patched libraries** (NuGet packages, custom builds of MP3Sharp, Eluant and so on) without
  asking first.
- **Every new C# file starts with the OpenPW licence header,** copied from any existing file ("The OpenPW Developers
  and Contributors").
- **The style check must pass:** `make.cmd check` on Windows, `make check` elsewhere.
- **Comments explain why,** in plain English, and cite the original where it matters (for example `Pw.exe`
  `FUN_0045bb14`, or a `.chr` offset).
- **Times are original ticks** in rules comments, docs and tests. One original tick is two world ticks:
  `PwTime.Ticks(n)` converts.

## The original game's files

- **Never commit anything from the original game:** no art, sounds, maps or text, not even converted or upscaled.
  The installer (`OpenRA.Mods.Pw/AssetInstaller`) converts each player's own copy on their machine.
- **If you change the installer,** say in the pull request which install stages players must run again (for example
  `--only campaign`).

## Tests

Tests are Lua test maps in `mods/pw/maps/<name>-test/`, run by `run_tests.py`. Please don't add standalone test
programs, startup hooks or scripts outside it: they don't run with the suite and stop working unnoticed.

- **Copy `testlib.lua`** from an existing test map into the new one, and list it before `test.lua` in the map's
  `LuaScript`.
- **Use `testlib.lua`:** `Check`, `WaitFor`, `Later` and `FinishWhenDone`. Don't hand-roll pass and fail.
- **Start `test.lua` with a header** naming what is tested and listing each check. Indent with 4 spaces.
- **Prefer adding a section** to an existing test map when the change belongs to its area (combat, economy,
  wildlife, ...). Add a new map when the setup differs, such as a different lobby option or player setup.
- **Helpers the Lua API lacks** go in `OpenRA.Mods.Pw/Tests/PwTestGlobal.cs` (`PwTest.*`). Give real orders through
  them where a player would, rather than calling activities directly.
- **Read numbers from the rules** (`PwTest.Rule`, `PwTest.Weapon`) instead of copying them, so balance changes don't
  break tests.
- **Run the maps your change touches:**

  ```
  python run_tests.py --only economy-test,berry-count-test
  ```

  A full run (`python run_tests.py`) is for changes that touch many areas. Run each map once; to set a time limit,
  measure a few runs and leave a margin.

## Documentation

- **`docs/formats`:** the original's file formats.
- **`docs/game`:** the original's rules. Mark evidence the way the files already do: **C** confirmed in
  the reference program's code (static analysis of the owner's own copy), **D** deduced from the values only; say in words what was seen in the original
  game. Don't redefine the marks per section. Label anything the mod does differently as **Mod change**.
- **`docs/mod`:** systems of the mod itself, written so other OpenRA mods could reuse them.

Put findings in the existing file that covers them. Please don't add per-task or per-ticket notes, new top-level docs
folders, file checksums or step-by-step reproduction logs.

## Design decisions

- **The campaign plays as the original:** tribe selection, then the mission, its briefing and the map, with no
  settings screen in between. Missions keep their designed values, such as each berry bush's stock.
- **Mission text lives in each mission's `map.ftl`.** `mission.lua` refers to it by key. The engine loads Lua scripts
  without UTF-8, so text kept in them loses every character outside ASCII.
- **Balance may differ from the original** where testing shows it should; record such changes as **Mod change** in
  `docs/game`.

## The pull request

- **Title:** what it does, in a few words.
- **Description:**
  - what changed and why;
  - which test maps you ran;
  - which install stages players must rerun, if any.
- **Commit messages:** a short summary line, then a body explaining why.
