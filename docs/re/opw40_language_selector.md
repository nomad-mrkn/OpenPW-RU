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
