import re
from pathlib import Path

MOD = Path(__file__).resolve().parents[3] / "mods/pw"


def messages(path):
    entries = re.findall(r"^([a-z][a-z0-9-]+) = (.*)$", path.read_text(encoding="utf-8"), re.MULTILINE)
    assert len(entries) == len(dict(entries)), path
    return dict(entries)


def test_combined_panel_catalog_registration():
    catalogs = MOD / "fluent"
    english = messages(catalogs / "en/selection-panel.ftl")
    russian = messages(catalogs / "ru/selection-panel.ftl")
    position = messages(catalogs / "ru/unit-position-commands.ftl")

    panel_labels = {
        "label-selection-guard-short",
        "label-selection-hold-short",
        "label-selection-base-buildings",
        "label-selection-war-buildings",
    }
    assert english.keys() == panel_labels
    assert panel_labels <= russian.keys()
    assert russian.keys() - panel_labels <= messages(catalogs / "chrome.ftl").keys()
    for path in ("ru/ui.ftl", "ru/unit-position-commands.ftl"):
        assert russian.keys().isdisjoint(messages(catalogs / path))
    assert russian["label-selection-guard-short"] == "Охрана"
    assert russian["label-selection-hold-short"] == "Стой"
    assert position["label-pw-hold-position"] == "Удерживать позицию"
    assert position["tooltip-pw-hold-position"] == "Остановиться и атаковать врагов в радиусе атаки до нового приказа."

    locale = (MOD / "mod.locale.yaml").read_text(encoding="utf-8").splitlines()
    assert locale.count("\tpw-ui|selection-panel.ftl") == 1
    assert locale.count("\tpw-ui|unit-position-commands.ftl") == 1
