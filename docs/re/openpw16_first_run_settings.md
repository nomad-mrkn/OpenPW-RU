# OPW-16 first-run localization

The pre-conversion «Primitive Wars Game Files» dialog and the raw None, Joystick
and Modern settings values, on the pilot base `d295969e403b65eda86ea334b54cee7778e4d8a8`
and the engine pin `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.
The owner decision
(`.runtime/coordinator/tick763-20261201/owner-decision-stage1-localization.md` in the
coordinator checkout) names the Russian-first distribution initialization, the three
values with their Russian labels (Модификатор масштаба, Режим прокрутки, Профиль
OpenGL) and the debug keys that stay out of scope.

## Mechanism

**Russian-first launch with the locale variable unset.** The distribution's top-level
launcher (`packaging/windows/PortableLauncher.cs`) sets `OPENPW_UI_LOCALE=ru` when the
caller leaves it unset and passes an explicit selection through. That behavior is pinned
by `packaging/windows/test_portable_launcher.py` (None→ru, en→en) and is unchanged here.
The game-side default for an unset variable stays English, as the pinned OPW-10a smoke
requires (`CheckLocale(null, false)` in `tools/ui-locale-smoke/Program.cs`), so
"Russian-first with the variable unset" is proven through the launcher chain, not by
changing the loader default.

**The pre-conversion dialog.** The dialog is the pw-content mod's screen
(`mods/pw-content/content.yaml`, `PwContentLogic`), and it opens before the game mod's
locale catalogs load: `PwFileSystemLoader` mounts `pw|fluent/{locale}` for the pw mod
only, and the pw-content manifest carries English catalogs alone. Two implementations
were considered for localizing it:

1. Register a Russian catalog in `mods/pw-content/mod.yaml` (as the pinned
   `tools/ui-locale-smoke/ContentFallback.cs` rehearsal demonstrates on a disposable
   copy) plus a locale-selecting file system loader mirroring `PwFileSystemLoader`.
2. Have `PwContentLogic` layer the catalog itself, without touching the manifest.

The evidence favors (2). `ContentFallback.cs` mounts only the `common`, `content` and
`pwcontent` packages and initializes `FluentProvider` from the pw-content manifest, so a
new manifest registration such as `pw-content-ui|content.ftl` would make its
`fs.Open` throw (`FluentBundle` opens every manifest path unconditionally). The same
harness, and `check_engine_locale.py`'s `authenticate_fork`, byte-compare the fork files
`mods/pw-content/mod.yaml`, `fluent/content.ftl` and `content.yaml` against
`cb5be481bcc3870b52811d89114d5e053eedd47e`. Option (1) would therefore break a pinned
check functionally; option (2) keeps every fork file byte-identical. The dialog keeps its
keys, and `PwContentLogic` loads `pwcontent|fluent/ru/content.ftl` into a static overlay
bundle when `OPENPW_UI_LOCALE` is `ru`, consulting it before `FluentProvider` for every
dialog string; any other locale, and every key the overlay leaves out (by design
`mod-title`), stays English, and unknown keys stay raw. `LabelWidget` and `ButtonWidget`
resolve their chrome `Text` through `FluentProvider` directly, so the logic rebinds the
TITLE label and BROWSE button through the same lookup as its own message sites.

**The three raw settings values.** They are engine C#, rendered outside Fluent:
`InputSettingsLogic.cs` displayed `gameSettings.MouseScroll.ToString()` ("Joystick") and
`gameSettings.ZoomModifier.ToString()` ("None"), and `DisplaySettingsLogic.cs` displayed
`GLProfile.ToString()` ("Modern") plus the GL profile dropdown items. They are delivered
as the standalone scoped patch `tools/patches/openra-settings-values-fluent.patch`:

- The scroll-mode label now resolves through the existing `options-mouse-scroll-type`
  dictionary — the same keys its dropdown items use, Russian since OPW-10a
  («Как джойстиком»).
- The zoom-modifier label now calls `ModifiersExts.DisplayString`, the same production
  lookup its dropdown items use (`keycode-modifier.none` → «Нет»).
- The GL profile label and items resolve through a new `options-gl-profile` dictionary
  added to the engine English base (`Automatic`, `ANGLE`, `Modern`, `Embedded`).

The enum-to-key dictionaries follow the engine's `ModifierFluentKeys` pattern
(`[FluentReference(OpenRA.Traits.LintDictionaryReference.Values)]`; the
`OpenRA.Traits` qualifier is required from the Mods.Common namespaces because
`Traits` would otherwise bind to `OpenRA.Mods.Common.Traits`). The persisted settings
identities are untouched: only display lambdas changed, and the check proves the
round trip.

**Russian GL values.** The Russian values live in the dedicated settings catalog pair
`mods/pw/fluent/{en,ru}/settings.ftl`; the existing `ui.ftl` pair belongs to OPW-15.
The English file is the stub-comment pattern of `en/ui.ftl` because English resolves from
the patched engine base. «Автоматически» follows the pinned
`options-target-lines.automatic`; «Современный» and «Встроенный» agree with
«профиль» (the control-scheme value «Современная» is feminine for «схема»);
ANGLE stays a technical name, as the keycap names do.

## Registration and the pin conflict

`pw-ui|settings.ftl` is registered in `mods/pw/mod.locale.yaml` before `pw-ui|ui.ftl`,
so the pinned `manifest.FluentMessages.Last()` assertion in
`tools/ui-locale-smoke/Program.cs` keeps holding, and the Russian settings catalog
still overrides the base catalogs. This is the one deliberate conflict with a pinned
expectation, reported rather than patched:
`check_engine_locale.py`'s `authenticate_fork` compares `mod.locale.yaml` byte-exactly
(fork bytes plus the `ingame-debug` insertion). The new expected bytes insert
`\tpw-ui|settings.ftl\n` before `\tpw-ui|ui.ftl` — the same one-line precedent as the
earlier `ingame-debug` insertion, which the coordinator applied when OPW-10a landed.
No other file that existed at `cb5be481` under `mods/pw` or `mods/pw-content` is
modified; all other deliveries are new files. The zoom help `MODIFIER` token is pinned
by `EngineCoverage` (the runtime substitution must survive) and is deliberately
untouched; only the three named values are in scope. Debug-section raw keys stay out of
scope per the owner decision.

The three settings sites are engine code, but the OPW-10a replay reads engine sources
from its own pinned `--engine-source` checkout, so the patch does not disturb that
replay's inputs; its next package build must apply the patch (below).

## Engine patch wiring proposal

The standalone scoped patch is `tools/patches/openra-settings-values-fluent.patch`
(SHA-256 recorded in the run receipt). It applies with
`git apply --directory=engine` to the pinned archive extraction and was verified to
apply and reverse-check byte-exact against the staged engine. One of:

1. `packaging/windows/package-windows.ps1`, beside the viewport patch step, guarded the
   same way (`git.exe apply --reverse --check --quiet` first, apply on failure);
2. the coordinator build script's `engine_patches` list, after the viewport patch with
   its SHA-256 pinned in the receipt inventory;
3. `make.ps1` engine fetch, after the Eluant patch, for development builds.

Replay instructions: the named check itself stages the archive and applies the patch
(the mp3sharp and Eluant pins first), so replaying it re-proves the wiring end to end.
One pitfall for any wiring that runs `git apply` from a staged tree inside the worktree:
git resolves patch paths against the enclosing repository and silently skips every path
outside the current directory (it prints `Skipped patch ...` and exits 0). The staged
apply must set `GIT_WORK_TREE` (and `GIT_DIR`) to the staged tree, as the coordinator's
build script and this lane's runner do.

## Named check and replay

From the worktree root with the shared Python:

```powershell
& D:/PW/primitive-wars-goal/.venv/Scripts/python.exe -B tools/first-run-settings-smoke/check_opw16.py
```

The runner authenticates the engine archive (SHA-256
`10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3`) and the pinned
SDK, stages the tracked worktree plus this lane's new files, applies the three engine
patches, builds Release with two MSBuild nodes against the offline feed, compiles the
harness against the built assemblies and requires it to print
`OPW16_RU_FIRST_RUN_SETTINGS PASS`, writing `receipt.json` beside the logs.

The harness proves, through production code:

- **Dialog.** The English base of all fourteen dialog keys through the production
  `Manifest` + `FluentProvider` (including the formatted `pw-content-converting` and
  `pw-content-not-game-folder`), then the Russian overlay through
  `PwContentLogic.LoadUiLocale` + `GetMessage` with the exact Russian strings
  («Выбрать папку…» is the string the pinned ContentFallback rehearsal used), the
  English fallback for `mod-title`, the raw-key fallback, the explicit English control,
  and the unset-locale English base that the launcher turns into Russian.
- **Settings values.** The production `PwFileSystemLoader` mount per locale
  (unset/en/fr/ru): `ModifiersExts.DisplayString(Modifiers.None)` («Нет»),
  `FluentProvider.GetMessage(InputSettingsLogic.MouseScrollFluentKeys[Joystick])`
  («Как джойстиком»),
  `FluentProvider.GetMessage(DisplaySettingsLogic.GLProfileFluentKeys[Modern])`
  («Современный»), every other enum member for consistency, the catalog registration
  order with `pw-ui|ui.ftl` last, and the verbatim Russian catalog lookups.
- **Persisted identities.** The engine defaults (`Joystick`, `None`, `Automatic`), a
  `settings.yaml` written with the raw names loading back into the enums, and a
  production `Settings.Save()` round trip emitting raw enum names with no non-ASCII.
- **Wiring.** The patched sources contain the exact closed-dropdown lambda bodies
  (they are not reachable headless without a renderer), and an empty Fluent
  diagnostics log, as the pinned smokes require.

The launcher chain is the pinned `packaging/windows/test_portable_launcher.py`
(unset→ru, en→en), rerun in this lane. Live screenshots of the Russian dialog and
settings tabs remain operator acceptance under the owner's procedure.
