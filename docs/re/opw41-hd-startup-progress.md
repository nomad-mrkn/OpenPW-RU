# HD startup verification progress

OPW-41m11 uses the OpenPW load screen to report the HD sheets being checked
during startup. The tick 1447 review identified two kinds of verification.
Opening the pack authenticates the manifest and input list. Loading a sheet
then checks its converted and HD PNG hashes and decodes the pinned output.
The screen counts sheets as the second kind of verification begins.

The count is an ordinal within this startup. The engine requests individual
sheets during shell map loading, and the selected categories and sheet limits
determine which requests enter the HD path. A pack-wide percentage would
need a separate inventory of the sheets this startup will actually use.

`PwLoadScreen` uses the renderer and fonts available when OpenRA calls
`StartGame`. It presents the first eligible sheet immediately and limits
updates to five per second. It inherits the blank screen behaviour when the
pack is absent. A rejected sheet keeps the standard sprites and the existing
diagnostic. The progress display ends when startup returns.

The focused check compares the tick 1497 portable with the patched mod using
the tick 1498 content and published v0.5-RU HD pack. It measures process
launch to the first visible setup screen. The lane receipt records the
serial Windows runs, progress screenshots, input pins, build logs and exits.
The HD pack smoke and toggle tests exercise the existing routing and size
limits. `test_hd_startup_wiring.py` checks the load screen and both locales.
