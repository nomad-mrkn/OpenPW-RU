"""Run the menu bounds calculations without a renderer, using the RU Main.mnt reference."""
from pathlib import Path
import re
import subprocess
import tempfile


def test_main_menu_version():
    root = Path(__file__).resolve().parents[2]
    mod = root / "mods/pw"
    layout = (mod / "chrome/layouts/mainmenu.yaml").read_text()
    label = re.search(r"Label@VERSION_LABEL:\n((?:\t{3}.+\n)+)", layout)[1]
    logic = (root / "OpenRA.Mods.Pw/Widgets/Logic/PwMainMenuLogic.cs").read_text()
    assert "version.IsVisible" not in logic
    assert "VersionLabelLogic" not in label
    assert "Align: Right" in label
    key = re.search(r"Text: (\S+)", label)[1]
    base = (mod / "fluent/chrome.ftl").read_text(encoding="utf-8")
    for locale in ("ru", "en"):
        overlay = (mod / f"fluent/{locale}/ui.ftl").read_text(encoding="utf-8")
        values = re.findall(rf"^{re.escape(key)} = (.+)$", base + "\n" + overlay, re.M)
        assert values and values[-1] == "V2.0 2001-9-12", (locale, values)


def test_main_menu_layout():
    root = Path(__file__).resolve().parents[2]
    chrome = root / "mods/pw/chrome"
    regions = (chrome / "main-menu.yaml").read_text()
    layout = (chrome / "layouts/mainmenu.yaml").read_text()
    logic = (root / "OpenRA.Mods.Pw/Widgets/Logic/PwMainMenuLogic.cs").read_text()
    for name, rect in zip(
        ("single", "multi", "replay", "credit", "quit", "bink"),
        ("151, 463, 101, 83", "267, 463, 95, 83", "393, 476, 95, 69",
         "521, 470, 121, 77", "659, 468, 81, 75", "68, 168, 671, 283"),
    ):
        assert f"area-{name}: {rect}" in {line.strip() for line in regions.splitlines()}
    footer = layout.split("Container@PANEL_BUTTONS:", 1)[1].split("Container@MENUS:", 1)[0]
    width, height = re.search(r"Width: (\d+)\s+Height: (\d+)", footer).groups()
    buttons = re.findall(r"X: PARENT_WIDTH - (\d+)\s+Y: (\d+)\s+Width: (\d+)\s+Height: (\d+)", footer)
    assert len(buttons) == 2
    scene = re.search(r"scene.Bounds = shade.Bounds = (new WidgetBounds\([^;]+;)", logic)[1]
    anchor = re.search(r"panelButtons.Bounds = (new WidgetBounds\([^;]+;)", logic)[1]
    program = f"""#:property PublishAot=false
using System;
int left = 0, top = 0, ScreenHeight = 600;
float scale = 1;
var panel = new WidgetBounds(68, 168, 671, 283);
var panelButtons = new {{ Bounds = new WidgetBounds(0, 0, {width}, {height}) }};
var scene = {scene}
var footer = {anchor}
if (scene != new WidgetBounds(68, 168, 668, 277)) throw new Exception("Scene bounds");
"""
    for offset, y, w, h in buttons:
        program += f"""
if (footer.Y + {y} < 570 || footer.Y + {y} + {h} > 600 ||
    footer.X + footer.Width - {offset} < 0 || footer.X + footer.Width - {offset} + {w} > 475)
    throw new Exception("Button outside free footer space");
"""
    program += "record WidgetBounds(int X, int Y, int Width, int Height);"
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp)
        (path / "NuGet.Config").write_text("<configuration><packageSources><clear/></packageSources></configuration>")
        (path / "probe.cs").write_text(program)
        subprocess.run(["dotnet", "run", "--file", "probe.cs", "--no-cache", "--disable-build-servers"],
                       cwd=tmp, check=True, timeout=90)


if __name__ == "__main__":
    test_main_menu_version()
    test_main_menu_layout()
