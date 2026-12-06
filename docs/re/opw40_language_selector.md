# OPW-40d language selector

Settings → Language saves the selected value as `PwUi.Locale` in the active
support folder's `settings.yaml`. The active catalogs stay mounted until
restart. The settings window uses the existing restart dialog, and a restart
from that dialog passes the current support folder to the new process. If the
game has no registered launcher, the dialog asks the player to restart manually.

Precedence is an explicit `OPENPW_UI_LOCALE`, then a valid saved `ru` or `en`,
then the Windows launcher's Russian default, then English. Both input sources
accept case variants. An invalid explicit value still selects English, as it
did before the selector. An invalid saved value behaves like an absent setting.
Both Windows entry points mark a Russian value they supply automatically.
This distinguishes the distribution default from a caller explicitly setting
Russian. The dropdown shows the saved preference and indicates when the
launcher controls the active language.

The game mount and first-run installer share the resolver. The installer
applies its Russian overlay to its own English catalog, so its untranslated
messages retain their English fallback. The shared settings window adds the
Language tab when the mod provides the panel, including when the mod supplies
its own settings layout.

`tools/tests/LanguageSelector/check.py --archive <pinned-engine.zip> --dotnet
<dotnet.exe> --feed <offline-NuGet-feed>` rebuilds the patched engine and the
mod in `.runtime/opw40-locale-1374/`. It runs the locale mounts, settings
dropdown and restart prompt on OpenRA's Null platform with empty game rules.
The test confirms a restart into a second headless process using a support
directory with a space in its name. That process reads the saved selection and
checks the game and installer catalogs again.

## INC-025 Windows packaging regression

The pinned engine can reach packaging with just the campaign patch or with
both the campaign and language patches. The campaign patch's launcher hunk
matches the first state directly. In the second state the language patch has
changed the body of `ConfigureUiLocale`, and Git needs both patches in one
input, in application order, to reverse them in memory. Each script still
attempts the ordinary forward application if neither reverse check succeeds.
The engine patches and selector code retain their original bytes after Git
line-ending normalization.

To reproduce, extract the verified OpenRA base and apply the MP3Sharp and
Eluant pins. Stamp the effective engine version and seed the offline NuGet
and GeoIP dependencies. Run `make.ps1 all` from the OpenPW root. On that
engine, the original Windows packager from `0b6581da` must exit before build
with a patch failure in `OpenRA.WindowsLauncher/Program.cs`. The repaired
`packaging/windows/package-windows.ps1 -NoInstaller` must finish and preserve
the launcher and widget loader SHA-256 hashes. Replacing the campaign-only
`ConfigureUiLocale(modID)` call in the built engine must still make the
repaired packager exit at the patch check.

For the stand-alone path, extract a second base with the same dependency setup
and apply the renderer and sprite patches. Run the repaired packager with a
distinct tag and output directory. Its final affected source hashes must
match the first engine. Check both ZIPs for the portable and game launchers,
the support settings, the selector layout, the locale manifest and the
English and Russian catalogs. When using an alternate Git index, include the
delivery paths and check that the archive contains all indexed mod files
eligible for release.
