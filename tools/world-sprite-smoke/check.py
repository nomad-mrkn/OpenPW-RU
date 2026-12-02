"""Replay OPW-21 with the pinned OpenRA archive and a hidden SDL window."""

import argparse
import ctypes
import hashlib
import json
import os
import re
import shutil
import subprocess
import tempfile
import zipfile
from itertools import pairwise
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
LANE = ROOT / ".runtime" / "opw21-stage3a-rendering-803"
PATCHES = (
    "packaging/mp3sharp/openra-1.0.5-opw7.1.patch",
    "packaging/eluant/openra-1.0.23-opw6.697.patch",
    "tools/patches/openra-high-resolution-world-rendering.patch",
)
MARKER = "OPW21_STAGE3A_WORLD_SPRITE PASS"


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def measure(directory, density):
    with Image.open(directory / "fixture.png") as fixture:
        require(fixture.size == (18 * density, 14 * density), "Wrong fixture size")
    with Image.open(directory / "frame.png") as capture:
        image = capture.convert("RGB")
    require(image.size == (320, 240), "Wrong capture size")
    bounds = image.getbbox()
    require(bounds == (166, 82, 202, 110), f"Wrong projected bounds {bounds}")
    mask = image.convert("L").point(lambda level: 255 if level > 0 else 0)
    pixels = image.load()
    anchors = [
        (x, y)
        for y in range(bounds[1], bounds[3])
        for x in range(bounds[0], bounds[2])
        if pixels[x, y] == (0, 255, 255)
    ]
    require(
        anchors == [(x, y) for y in range(88, 92) for x in range(174, 178)],
        f"Wrong cyan anchor pixels {anchors}",
    )
    stripes = [[pixels[x, y][0] for x in range(174, 194)] for y in range(98, 104)]
    return {
        "sprite_bounds_xyxy_exclusive": bounds,
        "anchor_bounds_xyxy_exclusive": (174, 88, 178, 92),
        "silhouette_area_px": mask.histogram()[255],
        "silhouette_sha256": hashlib.sha256(mask.tobytes()).hexdigest(),
        "stripe_sample_xyxy_exclusive": (174, 98, 194, 104),
        "stripe_rows": stripes,
        "stripe_transitions_per_row": [sum(a != b for a, b in pairwise(row)) for row in stripes],
        "fixture_sha256": sha256(directory / "fixture.png"),
        "frame_sha256": sha256(directory / "frame.png"),
    }


def replay(args, work, receipt):
    env = os.environ | {
        "DOTNET_CLI_HOME": str(LANE / "dotnet-home"),
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_CLI_UI_LANGUAGE": "en-US",
        "DOTNET_GENERATE_ASPNET_CERTIFICATE": "false",
        "DOTNET_EnableDiagnostics": "0",
        "MSBUILDDISABLENODEREUSE": "1",
        "NUGET_PACKAGES": str(LANE / "nuget"),
        "NUGET_HTTP_CACHE_PATH": str(LANE / "nuget-http"),
        "SDL_VIDEODRIVER": "windows",
        "OPENRA_DISPLAY_SCALE": "1",
    }

    def run(name, command, timeout=30, cwd=ROOT):
        logfile = work / f"{name}.log"
        command = [str(arg) for arg in command]
        step = {"command": command, "cwd": str(cwd), "log": str(logfile)}
        receipt["steps"][name] = step
        with logfile.open("wb") as stream:
            result = subprocess.run(
                command,
                cwd=cwd,
                env=env,
                stdout=stream,
                stderr=subprocess.STDOUT,
                timeout=timeout,
                check=False,
            )
        step["exit_code"] = result.returncode
        require(result.returncode == 0, f"{name} exited {result.returncode}. See {logfile}")
        return logfile.read_text(encoding="utf-8", errors="replace").strip()

    config = dict(
        re.findall(r'^([A-Z_0-9]+)="([^"]+)"$', (ROOT / "mod.config").read_text(), re.MULTILINE)
    )
    digest = sha256(args.archive)
    receipt["pins"] = {
        "fork": run("fork", ["git.exe", "rev-parse", "HEAD"]),
        "branch": run("branch", ["git.exe", "branch", "--show-current"]),
        "engine_base": config["ENGINE_BASE_VERSION"],
        "engine_effective": config["ENGINE_VERSION"],
        "engine_archive": str(args.archive),
        "engine_archive_sha256": digest,
        "expected_archive_sha256": config["ENGINE_ARCHIVE_SHA256"],
        "dotnet_sdk": run("dotnet-sdk", [args.dotnet, "--version"]),
    }
    require(digest == config["ENGINE_ARCHIVE_SHA256"], "Archive SHA-256 differs from mod.config")
    receipt["source_sha256"] = {
        name: sha256(ROOT / name)
        for name in (
            "mod.config",
            *PATCHES,
            "tools/world-sprite-smoke/WorldSpriteSmoke.csproj",
            "tools/world-sprite-smoke/Program.cs",
            "tools/world-sprite-smoke/check.py",
            "docs/re/opw21-world-sprite.md",
        )
    }
    with zipfile.ZipFile(args.archive) as source:
        source.extractall(work)
    engine = work / f"OpenRA-{config['ENGINE_BASE_VERSION']}"
    apply = ["git.exe", "apply", f"--directory={engine.relative_to(ROOT).as_posix()}"]
    run("apply-mp3sharp", [*apply, ROOT / PATCHES[0]])
    run("apply-eluant", [*apply, "--unidiff-zero", ROOT / PATCHES[1]])
    (engine / "VERSION").write_text(config["ENGINE_VERSION"] + "\n", encoding="utf-8")

    # Keep the actual SDL/OpenGL backend and hide its native window from creation.
    # This fixture-only change is shared by the baseline and candidate builds.
    platform = engine / "OpenRA.Platforms.Default" / "Sdl2PlatformWindow.cs"
    code = platform.read_bytes()
    flags = b"| SDL.SDL_WindowFlags.SDL_WINDOW_ALLOW_HIGHDPI;"
    require(code.count(flags) == 1, "Could not locate the SDL window flags")
    platform.write_bytes(code.replace(flags, flags[:-1] + b" | SDL.SDL_WindowFlags.SDL_WINDOW_HIDDEN;"))
    receipt["hidden_sdl_source_sha256"] = sha256(platform)
    receipt["render_environment"] = {name: env[name] for name in ("SDL_VIDEODRIVER", "OPENRA_DISPLAY_SCALE")}

    project = engine / "WorldSpriteSmoke"
    project.mkdir()
    for name in ("Program.cs", "WorldSpriteSmoke.csproj"):
        shutil.copyfile(HERE / name, project / name)
    executable = engine / "bin" / "WorldSpriteSmoke.dll"
    build = [
        args.dotnet, "build", project / "WorldSpriteSmoke.csproj", "-c", "Release",
        "--source", "https://api.nuget.org/v3/index.json",
        "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
    ]
    if args.feed:
        build.extend(("--source", args.feed))

    def capture(name, density, enabled):
        directory = work / name
        directory.mkdir()
        command = [args.dotnet, executable, engine, directory, density, str(enabled).lower()]
        log = run(name, command, cwd=engine)
        rows = log.splitlines()
        receipt["renders"][name] = {
            "renderer": next(line for line in rows if line.startswith("OpenGL renderer: ")),
            "version": next(line for line in rows if line.startswith("OpenGL version: ")),
            "profile": next(line for line in rows if line.startswith("profile=")),
            "camera": next(line for line in rows if line.startswith("surface=")),
            "source": next(line for line in rows if line.startswith("source=")),
            "graphics_log": str(directory / "logs" / "graphics.log"),
            **measure(directory, density),
        }
        return receipt["renders"][name]

    def build_engine(name):
        run(name, build, cwd=engine, timeout=105)
        receipt["steps"][name]["engine_dll_sha256"] = sha256(engine / "bin" / "OpenRA.Game.dll")
        receipt["steps"][name]["platform_dll_sha256"] = sha256(
            engine / "bin" / "OpenRA.Platforms.Default.dll"
        )

    build_engine("build-baseline")
    baseline = capture("baseline", 1, False)
    undersampled = capture("stock-2x-texture", 2, False)
    run("apply-prototype", [*apply, ROOT / PATCHES[2]])
    build_engine("build-candidate")
    default = capture("patched-default", 1, False)
    candidate = capture("candidate", 2, True)

    for current in (undersampled, default, candidate):
        for key in ("renderer", "version", "profile", "camera", "silhouette_sha256"):
            require(current[key] == baseline[key], f"{key} changed at the fixed camera")
    require(default["frame_sha256"] == baseline["frame_sha256"], "Default output changed")
    require(undersampled["fixture_sha256"] == candidate["fixture_sha256"], "2x fixtures differ")
    require(all(row == [128] * 20 for row in baseline["stripe_rows"]), "Wrong stock 1x pixels")
    require(
        max(undersampled["stripe_transitions_per_row"]) < 10,
        "Stock framebuffer retained at least half the stripe transitions",
    )
    require(
        all(row == [48, 208] * 10 for row in candidate["stripe_rows"]),
        "Candidate did not resolve the 2x stripe pattern",
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--archive", type=Path, default=LANE / "engine.zip")
    parser.add_argument("--dotnet", type=Path, default=LANE / "sdk" / "dotnet.exe")
    parser.add_argument("--feed", type=Path, help="Local NuGet feed with the effective engine packages")
    args = parser.parse_args()
    args.archive = args.archive.resolve()
    args.dotnet = args.dotnet.resolve()
    if args.feed:
        args.feed = args.feed.resolve()

    # Inherit no-crash-dialog behavior in the bounded SDL subprocess.
    ctypes.windll.kernel32.SetErrorMode(3)
    LANE.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="replay-", dir=LANE))
    receipt = {
        "task": "OPW-21",
        "status": "incomplete",
        "evidence_directory": str(work),
        "assumptions": [
            "Windows SDL hidden window, with the original OpenGL world and UI buffers.",
            "Camera center (240,180), viewport 160x120 world pixels at 320x240 output.",
            "OpenRA sprite scale changes logical size independently of atlas texel bounds.",
            "Opt-in at exact 2x output density, without the depth buffer or custom world renderers.",
        ],
        "changes": [
            "Use the existing Sprite scale to retain the logical dimensions of the 2x texture.",
            "Allow a 2x world raster density and use it for the projection, composite and scissors.",
            "Build and capture stock and candidate OpenRA with a fixture-only hidden SDL flag.",
        ],
        "steps": {},
        "renders": {},
    }
    try:
        replay(args, work, receipt)
        receipt["status"] = "passed"
        receipt["marker"] = MARKER
    except Exception as error:
        receipt["failure"] = f"{type(error).__name__}: {error}"
        raise
    finally:
        (LANE / "delivery.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(MARKER)


if __name__ == "__main__":
    main()
