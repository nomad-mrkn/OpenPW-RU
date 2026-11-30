# OPW-11 Windows portable release

The portable Windows launcher defaults `OPENPW_UI_LOCALE` to `ru` in the
child environment. A caller that explicitly sets the locale keeps its
selection. The Windows packager applies the existing OPW-1b engine patch
before it publishes the runtime. The engine and dependency pins are the
same as in the published pilot `83f44ff1`.

The release check uses the packaged settings on a fresh RU conversion.
It passes `Launch.Map=primitive-01` to the top-level `OpenPW.exe` to reach
the mission deterministically. The game probe records the inherited
locale and resolves `button-main-menu-intro` and `button-settings-title`
through the running game's Fluent provider. The viewport runner checks
the original opening, the visible world crop, SDL's acknowledgment of
the target before the click, and the camera position after the click.
These are the same P01 gameplay criteria as the authenticated OPW-1b
replay. OPW-1a supplies the archive and clean-conversion criteria.

The portable README lists the first-run conversion dialog, campaign
names and briefing placeholders, lobby entries, and raw settings values
reported in the authenticated OPW-10 operator review. Tick733 accepted
that review on `e4521132`. The release check covers the changed artifact,
the launcher default and the P01 viewport.
