import re
from pathlib import Path

MOD = Path(__file__).resolve().parents[3] / "mods" / "pw"


def test_hd_tab_uses_the_standard_settings_window():
    manifest = (MOD / "mod.chrome.yaml").read_text(encoding="utf-8")
    assert "common|chrome/settings.yaml" not in manifest
    assert "\tpw|chrome/layouts/settings.yaml\n" in manifest
    assert "\tpw|chrome/layouts/settings-hd.yaml\n" in manifest

    root = (MOD / "chrome/layouts/settings.yaml").read_text(encoding="utf-8")
    assert root.startswith("Background@SETTINGS_PANEL:\n\tLogic: SettingsLogic\n")
    assert re.findall(r"^\t{3}([A-Z_]+_PANEL):", root, re.MULTILINE) == [
        "GAMEPLAY_PANEL", "INPUT_PANEL", "DISPLAY_PANEL", "AUDIO_PANEL",
        "HOTKEYS_PANEL", "ADVANCED_PANEL", "HD_PACK_PANEL",
    ]
    panel = (MOD / "chrome/layouts/settings-hd.yaml").read_text(encoding="utf-8")
    assert panel.startswith("Container@HD_PACK_PANEL:\n\tLogic: PwHdSettingsLogic\n")


def test_hd_panel_keys_exist_in_both_locale_packages():
    manifest = (MOD / "mod.chrome.yaml").read_text(encoding="utf-8")
    assert "\tpw-ui|hd-settings.ftl\n" in manifest
    root = (MOD / "chrome/layouts/settings.yaml").read_text(encoding="utf-8")
    panel = (MOD / "chrome/layouts/settings-hd.yaml").read_text(encoding="utf-8")
    keys = set(re.findall(r"^\t+Text: (\S+)$", panel, re.MULTILINE))
    keys.add(re.search(r"^\t+HD_PACK_PANEL: (\S+)$", root, re.MULTILINE)[1])
    assert len(keys) == 8
    for locale in ("en", "ru"):
        catalog = (MOD / f"fluent/{locale}/hd-settings.ftl").read_text(encoding="utf-8")
        assert set(re.findall(r"^([\w-]+) = \S", catalog, re.MULTILINE)) == keys
