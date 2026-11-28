"""Exercise the offline upscale CLI and replay the retained OPW-8 validators."""

import json
import os
import runpy
import subprocess
import sys
from pathlib import Path

import pytest
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
CLI = [sys.executable, "-I", "-B", str(ROOT / "tools/upscale.py")]


def invoke(*args):
    return subprocess.run(
        [*CLI, *map(str, args)],
        cwd=ROOT,
        capture_output=True,
        encoding="utf-8",
        errors="replace",
        timeout=35,
        check=False,
    )


def test_rectangular_grid_nearest(tmp_path):
    source, output = tmp_path / "source.png", tmp_path / "output.png"
    image = Image.new("RGBA", (6, 2))
    image.putpixel((0, 0), (100, 40, 90, 0))
    image.putpixel((2, 1), (40, 90, 100, 96))
    image.putpixel((3, 1), (90, 100, 40, 255))
    image.save(source)
    proc = invoke(source, output, "--cell-size", 3, 2)
    assert proc.returncode == 0, proc.stderr
    with Image.open(output) as scaled:
        assert (scaled.mode, scaled.size) == ("RGBA", (12, 4))
        for y in range(4):
            for x in range(12):
                assert scaled.getpixel((x, y)) == image.getpixel((x // 2, y // 2))


def test_rgb_image_without_grid(tmp_path):
    source, output = tmp_path / "source.bmp", tmp_path / "output.png"
    Image.new("RGB", (3, 2), (17, 32, 48)).save(source)
    proc = invoke(source, output)
    assert proc.returncode == 0, proc.stderr
    with Image.open(output) as scaled:
        assert (scaled.mode, scaled.size) == ("RGBA", (6, 4))
        assert scaled.getpixel((5, 3)) == (17, 32, 48, 255)


@pytest.mark.parametrize(
    ("mode", "width", "height", "message"),
    [
        ("RGBA", 0, 2, "positive cell dimensions"),
        ("RGBA", 3, -2, "positive cell dimensions"),
        ("RGBA", 4, 2, "must divide the image dimensions"),
        ("RGBA", 3, 3, "must divide the image dimensions"),
        ("RGB", 3, 2, "a grid sheet must be RGBA"),
    ],
)
def test_invalid_grid(tmp_path, mode, width, height, message):
    source, output = tmp_path / "source.png", tmp_path / "output.png"
    Image.new(mode, (6, 2)).save(source)
    proc = invoke(source, output, "--cell-size", width, height)
    assert proc.returncode == 2
    assert message in proc.stderr
    assert not output.exists()


@pytest.mark.skipif(os.name != "nt", reason="the pinned release is Windows-only")
def test_unpinned_model_is_rejected(tmp_path):
    source, output = tmp_path / "source.png", tmp_path / "output.png"
    driver = tmp_path / "driver.json"
    Image.new("RGBA", (2, 2)).save(source)
    driver.write_text("{}", encoding="utf-8")
    (tmp_path / "realesrgan-ncnn-vulkan.exe").write_bytes(b"different executable")
    proc = invoke(source, output, "--tool-dir", tmp_path, "--driver", driver)
    assert proc.returncode == 2
    assert "pinned tool SHA-256 mismatch" in proc.stderr
    assert not output.exists()


@pytest.mark.skipif(
    not os.environ.get("OPW3_SWIFTSHADER_ICD"),
    reason="requires the staged OPW-8 replay",
)
def test_opw3_replay(tmp_path):
    runtime = ROOT / ".runtime"
    baseline = runtime / "opw8-baseline"
    staged = runtime / "inputs"
    prior = json.loads(
        (staged / "opw8-coordinator-comparison.json").read_text(encoding="utf-8")
    )
    checks = runpy.run_path(str(baseline / "probe.py"))
    sha256 = checks["sha256"]
    driver = Path(os.environ["OPW3_SWIFTSHADER_ICD"]).resolve(strict=True)
    sheet = tmp_path / "units.png"
    checks["unit_sheet"]().save(sheet)
    report = {"cwd": str(ROOT), "fixtures": {}}
    for key, source_path, grid in (
        ("tile", staged / "test.png", []),
        ("units", sheet, ["--cell-size", 16, 16]),
    ):
        source_sha = sha256(source_path)
        assert source_sha == prior["fixtures"][key]["input_sha256"]
        with Image.open(source_path) as source:
            fixture = {
                "source": str(source_path),
                "source_sha256": source_sha,
                "source_size": source.size,
                "runs": [],
            }
            report["fixtures"][key] = fixture
            run_files = []
            for run in (1, 2):
                dest = tmp_path / f"{key}-{run}"
                dest.mkdir()
                nearest, model = dest / "nearest.png", dest / "model.png"
                work = dest / "model-work"
                nn = invoke(source_path, nearest, *grid)
                sr = invoke(
                    source_path,
                    model,
                    *grid,
                    "--tool-dir",
                    baseline / "tool",
                    "--driver",
                    driver,
                    "--model-work-dir",
                    work,
                )
                (dest / "backend.txt").write_text(
                    sr.stdout + sr.stderr, encoding="utf-8"
                )
                assert nn.returncode == 0, nn.stderr
                assert sr.returncode == 0, sr.stdout + sr.stderr
                files = {
                    "nearest": nearest,
                    "upscale": model,
                    "model_rgb": work / "model-rgb.png",
                    "model_input_rgb": work / "input.png",
                }
                detail = {
                    "commands": [nn.args, sr.args],
                    "sha256": {name: sha256(path) for name, path in files.items()},
                    "checks": {},
                }
                fixture["runs"].append(detail)
                for name in ("nearest", "upscale"):
                    with Image.open(files[name]) as output:
                        checks["check_raster"](
                            source, output, baseline=name == "nearest"
                        )
                        detail["checks"][name] = {
                            "size": output.size,
                            "alpha": checks["alpha_counts"](output.getchannel("A")),
                            "placement": checks["tile_registration"](source, output)
                            if key == "tile"
                            else checks["sheet_registration"](output),
                        }
                with Image.open(files["model_rgb"]) as raw:
                    assert (raw.mode, raw.size) == ("RGB", (64, 64))
                    if key == "units":
                        detail["checks"]["model_rgb_markers"] = checks[
                            "sheet_registration"
                        ](raw)
                run_files.append(files)
            for name, path in run_files[0].items():
                assert path.read_bytes() == run_files[1][name].read_bytes(), (key, name)
    (tmp_path / "verification.json").write_text(
        json.dumps(report, indent=2), encoding="utf-8"
    )
    print("OPW3_UPSCALE_PIPELINE PASS")
