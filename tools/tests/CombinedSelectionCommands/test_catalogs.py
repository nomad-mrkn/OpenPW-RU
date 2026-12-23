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

    panel_labels = {
        "label-primitive-rally",
        "label-selection-guard-short",
        "label-selection-hold-short",
        "label-selection-base-buildings",
        "label-selection-war-buildings",
        "label-selection-tech-buildings",
    }
    assert english.keys() == panel_labels
    assert panel_labels <= russian.keys()
    assert russian.keys() - panel_labels <= messages(catalogs / "chrome.ftl").keys()
    assert russian.keys().isdisjoint(messages(catalogs / "ru/ui.ftl"))
    assert english["label-primitive-rally"] == "Set rally point"
    assert russian["label-primitive-rally"] == "Указать точку сбора"
    assert russian["label-selection-guard-short"] == "Охрана"
    assert russian["label-selection-hold-short"] == "Стой"

    locale = (MOD / "mod.locale.yaml").read_text(encoding="utf-8").splitlines()
    assert locale.count("\tpw-ui|selection-panel.ftl") == 1


if __name__ == "__main__":
    test_combined_panel_catalog_registration()
    print("Combined panel catalogs PASS")
