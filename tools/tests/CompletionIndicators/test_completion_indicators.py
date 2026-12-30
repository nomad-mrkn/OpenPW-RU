import os
import re
import struct
import subprocess
import wave
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parents[3]
MOD = ROOT / "mods/pw"
CODE = ROOT / "OpenRA.Mods.Pw"


def check_radar_and_progress_wiring():
    radar = (CODE / "Widgets/ExposureRadarWidget.cs").read_text(encoding="utf-8")
    assert "DrawAttackMarkers(mapRect, scale);" in radar
    assert "DrawCompletionIndicators(mapRect, scale);" in radar
    completion, attack = radar.split("void DrawCompletionIndicators(", 1)[1].split("void DrawAttackMarkers(", 1)
    assert "PwAttackAnnouncement.FrameAt(" in attack
    assert "PwAttackAnnouncement.RingColor(ring)" in attack
    assert "world.Map.CellContaining(cue.Position)" in completion
    assert "ProjectCell(cell, world.Map.Bounds, mapRect, mapScale)" in completion
    assert "radar.IsVisible() && RadarOpen?.GetValue(radar) is true" in completion
    assert "bar.NoticeBottom - bar.NoticeHeight" in completion
    assert "NoticeBottom => Top - 4" in (CODE / "Widgets/InterfaceBarWidget.cs").read_text(encoding="utf-8")
    assert "cue.NoticeText()" in completion
    assert "PwCompletionIndicators:" in (MOD / "rules/player.yaml").read_text(encoding="utf-8")

    selection = (CODE / "Widgets/Logic/SelectionPanelLogic.cs").read_text(encoding="utf-8")
    assert "training = new PwTrainingStrip(root, worldRenderer);" in selection
    assert "training?.Refresh(world, panel, bar.SelectionArea, bar.Scale, TrainingSprite)" in selection
    strip = (CODE / "Widgets/PwTrainingStrip.cs").read_text(encoding="utf-8")
    assert "Bind(SelectedQueue(world), spriteFor);" in strip
    progress = strip.split("static ProductionQueue SelectedQueue(", 1)[1]
    assert "q.CurrentItem()" in progress
    assert "HasTraitInfo<PwUpgradeInfo>()" in progress
    assert "icon.Visible = sprite != null;" in progress
    assert "icon.Item = icon.Visible ? item : null;" in progress
    assert "back.Visible = fill.Visible = icons[0].Visible;" in progress
    assert "progress = active == null ? 0f : active.Done ? 1f" in progress
    assert "active.TotalTime - active.RemainingTime" in progress
    assert "fill.Bounds = new WidgetBounds(trackX, trackY, (int)(track * progress), height);" in progress

    chrome = (MOD / "fluent/chrome.ftl").read_text(encoding="utf-8")
    assert "notification-construction-completed = Construction complete: { $name }" in chrome
    assert "notification-research-completed = Research complete: { $name }" in chrome
    manifest = (MOD / "mod.chrome.yaml").read_text(encoding="utf-8")
    assert "common|chrome/ingame.yaml" in manifest
    # DEEP-026: the PW layout keeps the 4000 ms default and gives attack feedback 5683 ms.
    assert "pw|chrome/layouts/ingame-transients.yaml" in manifest
    assert "common|chrome/text-notifications.yaml" in manifest


def test_production_completion_paths():
    check_radar_and_progress_wiring()
    required = ("OPW37_DOTNET", "OPW37_PROBE", "OPW37_OUTPUT")
    if not all(name in os.environ for name in required):
        pytest.skip("Set OPW37_DOTNET, OPW37_PROBE and OPW37_OUTPUT for the built offline probe")

    output = Path(os.environ["OPW37_OUTPUT"])
    fixture = output / "fixture"
    fixture.mkdir(parents=True, exist_ok=True)
    for path in (
        "fluent/chrome.ftl",
        "fluent/rules.ftl",
        "fluent/upgrades.ftl",
        "fluent/ru/ui.ftl",
        "voices/units.yaml",
        "notifications/pw.yaml",
    ):
        source = MOD / path
        destination = "notifications.yaml" if path == "notifications/pw.yaml" else source.name
        (fixture / destination).write_bytes(source.read_bytes())

    # Keep the completion fixture's building and upgrade names while loading the training names.
    polish = (MOD / "fluent/ru/polish.ftl").read_text(encoding="utf-8")
    names = re.findall(
        r"^actor-(?:primitive-(?:buildman|soldier)|story-deca) =\n    \.name = .+$",
        polish,
        re.MULTILINE,
    )
    assert len(names) == 3
    (fixture / "polish.ftl").write_text("\n\n".join(names) + "\n", encoding="utf-8")

    # Distinct PCM fixtures for the shipped audio bindings.
    for name, value in (
        ("primitive-buildman-built-0", 1),
        ("primitive-buildman-trained-0", 4),
        ("ui-29", 2),
        ("primitive-under-attack-1", 3),
        ("primitive-under-attack-2", 3),
    ):
        with wave.open(str(fixture / f"{name}.wav"), "wb") as wav:
            wav.setparams((1, 2, 22050, 0, "NONE", "not compressed"))
            wav.writeframes(struct.pack("<h", value) * 32)

    result = subprocess.run(
        [os.environ["OPW37_DOTNET"], os.environ["OPW37_PROBE"], str(output)],
        check=False,
        capture_output=True,
        text=True,
        encoding="utf-8",
        timeout=30,
    )
    assert result.returncode == 0, result.stdout + result.stderr
    assert "Production completion path checks passed" in result.stdout.splitlines()
    assert "Action notices reached the in-game display" in result.stdout.splitlines()
    assert "OPW47F_ATTACK_CAPTION_5683_MS PASS" in result.stdout.splitlines()
    print("OPW37_COMPLETION_CUES_FOCUSED PASS")
    print("OPW40_ACTION_NOTICES_FOCUSED PASS")
    print("OPW47F_ATTACK_CAPTION_5683_MS PASS")
