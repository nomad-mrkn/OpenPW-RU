import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
MOD = ROOT / "mods/pw"


def test_hd_startup_load_screen_uses_both_locale_catalogs():
    manifest = (MOD / "mod.yaml").read_text(encoding="utf-8")
    assert re.search(r"^LoadScreen: PwLoadScreen$", manifest, re.MULTILINE)
    locale_manifest = (MOD / "mod.locale.yaml").read_text(encoding="utf-8")
    assert "\tpw-ui|hd-startup.ftl\n" in locale_manifest

    screen = (ROOT / "OpenRA.Mods.Pw/PwLoadScreen.cs").read_text(encoding="utf-8")
    key = re.search(r'const string VerifyingHd = "([\w-]+)";', screen)[1]
    for locale in ("en", "ru"):
        catalog = (MOD / f"fluent/{locale}/hd-startup.ftl").read_text(encoding="utf-8")
        message = re.search(rf"^{re.escape(key)} = (.+)$", catalog, re.MULTILINE)[1]
        assert "{ $sheet }" in message
