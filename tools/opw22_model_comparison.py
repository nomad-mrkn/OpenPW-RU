"""Replay or check the offline OPW-22 comparison on Vulkan device 0."""

import argparse
import hashlib
import io
import json
import os
import platform
import re
import subprocess
import time
import zipfile
from pathlib import Path

from opw22_fixtures import sprite, structure, terrain
from PIL import Image, ImageChops, ImageDraw
from PIL import __version__ as pillow_version

ROOT = Path(__file__).resolve().parents[1]
RUNTIME = ROOT / ".runtime/opw22-model-comparison-808"
MANIFEST = ROOT / "docs/re/opw22-samples.json"
REVIEW = ROOT / "docs/re/opw22-model-comparison.md"
MODELS = ("realesrgan-x4plus", "realesrgan-x4plus-anime")
TOOL_FILES = {
    "realesrgan-ncnn-vulkan.exe", "vcomp140.dll",
    *(f"models/{model}.{extension}" for model in MODELS for extension in ("bin", "param")),
}
GENERATORS = {"terrain": terrain, "sprite": sprite, "structure": structure}
BACKGROUND = {"light": "#ece6db", "dark": "#242932"}
SETTINGS = ("-s", "4", "-t", "128", "-g", "0", "-j", "1:1:1", "-f", "png", "-v")
ENV = {"OMP_NUM_THREADS": "2", "OMP_THREAD_LIMIT": "2", "VK_LOADER_LAYERS_DISABLE": "~implicit~"}
DEVICE = "NVIDIA GeForce GTX 1650 Ti"
NEAREST = Image.Resampling.NEAREST


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def save_json(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8", newline="\n")


def load_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def png_bytes(image):
    stream = io.BytesIO()
    image.save(stream, format="PNG")
    return stream.getvalue()


def read_png(path, mode):
    with Image.open(path) as image:
        require(image.format == "PNG" and image.n_frames == 1, f"expected one PNG frame: {path}")
        if mode:
            require(image.mode == mode, f"expected {mode} PNG: {path}")
        return image.copy()


def alpha_counts(image):
    bins = image.getchannel("A").histogram()
    return [bins[0], sum(bins[1:255]), bins[255]]


def source_bytes(sample):
    if "path" in sample:
        return (ROOT / sample["path"]).read_bytes()
    image = GENERATORS[sample["group"]](sample["id"], tuple(sample["size"]))
    return png_bytes(image)


def read_samples(manifest, directory, generate=False):
    require(pillow_version == manifest["pillow"], "Pillow version differs from fixture pin")
    samples = manifest["samples"]
    require(10 <= len(samples) <= 20, "expected 10–20 fixtures")
    ids = {sample["id"] for sample in samples}
    require(len(ids) == len(samples), "duplicate fixture id")
    require({sample["group"] for sample in samples} == GENERATORS.keys(), "missing fixture group")
    sources = {}
    for sample in samples:
        name = sample["id"]
        path = directory / "inputs" / f"{name}.png"
        data = source_bytes(sample)
        require(hashlib.sha256(data).hexdigest() == sample["sha256"], f"fixture pin mismatch: {name}")
        if generate:
            path.write_bytes(data)
        require(sha256(path) == sample["sha256"], f"staged fixture mismatch: {name}")
        image = read_png(path, None).convert("RGBA")
        require(list(image.size) == sample["size"], f"fixture size mismatch: {name}")
        require(alpha_counts(image) == sample["alpha_0_partial_255"], f"fixture alpha mismatch: {name}")
        sources[name] = image
    require(any(sum(alpha_counts(image)[:2]) == 0 for image in sources.values()), "missing opaque tile")
    require(any(alpha_counts(image)[1] for image in sources.values()), "missing translucent edges")
    require(any(
        sample["group"] == "sprite" and max(sample["size"]) <= 32
        and alpha_counts(sources[sample["id"]])[0] and alpha_counts(sources[sample["id"]])[2]
        for sample in samples
    ), "missing small sprite with opaque foreground and transparent background")
    require(any(image.width > 128 for image in sources.values()), "missing tile-boundary sample")
    return sources


def verify_tool(manifest, archive, tool, extract=False):
    require(manifest["tool_sha256"].keys() == TOOL_FILES, "incomplete executable or model pins")
    require(sha256(archive) == manifest["archive_sha256"], "release archive hash mismatch")
    if extract:
        with zipfile.ZipFile(archive) as release:
            for name in manifest["tool_sha256"]:
                path = tool / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(release.read(name))
    for name, expected in manifest["tool_sha256"].items():
        require(sha256(tool / name) == expected, f"tool pin mismatch: {name}")


def scrub_rgb(image, alpha):
    rgb = image.convert("RGB")
    rgb.paste((0, 0, 0), mask=alpha.point([255] + [0] * 255))
    return rgb


def combine(source, raw):
    size = (source.width * 4, source.height * 4)
    require(raw.size == size and raw.mode == "RGB", "expected 4x RGB model output")
    alpha = source.getchannel("A").resize(size, NEAREST)
    result = scrub_rgb(raw, alpha)
    result.putalpha(alpha)
    return result


def inspect_pair(source, raw, result):
    expected = combine(source, raw)
    require(result.mode == "RGBA" and result.size == expected.size, "expected 4x RGBA result")
    require(
        result.getchannel("A").tobytes() == expected.getchannel("A").tobytes(),
        "alpha differs from nearest-neighbor source alpha",
    )
    require(result.tobytes() == expected.tobytes(), "RGB differs from sanitized model output")
    return {"size": list(result.size), "alpha_0_partial_255": alpha_counts(result)}


def command(model, name):
    return [
        "../tool/realesrgan-ncnn-vulkan.exe", "-i", f"rgb/{name}.png",
        "-o", f"{model}/raw/{name}.png", "-m", "../tool/models", "-n", model,
        *SETTINGS,
    ]


def infer(tool, directory, model, name, env):
    log = directory / model / "logs" / f"{name}.log"
    args = command(model, name)
    with log.open("wb") as stream:
        started = time.perf_counter_ns()
        completed = subprocess.run(
            args, executable=tool / "realesrgan-ncnn-vulkan.exe", cwd=directory, env=env,
            stdout=stream, stderr=subprocess.STDOUT, timeout=100, check=False,
        )
        finished = time.perf_counter_ns()
    completed.check_returncode()
    return {"start_ns": started, "end_ns": finished, "elapsed_ns": finished - started}


def artifact(directory, path):
    return {"path": path, "sha256": sha256(directory / path)}


def inference_record(directory, model, name, source, timing):
    raw = f"{model}/raw/{name}.png"
    out = f"{model}/rgba/{name}.png"
    log = f"{model}/logs/{name}.log"
    content = (directory / log).read_text(encoding="utf-8", errors="replace")
    require(f"[0 {DEVICE}]" in content, f"selected NVIDIA device missing from {log}")
    require(re.search(rf"{re.escape(name)}\.png -> [^\r\n]*{re.escape(name)}\.png done", content),
            f"inference completion missing from {log}")
    metrics = inspect_pair(source, read_png(directory / raw, "RGB"), read_png(directory / out, "RGBA"))
    return {
        **timing, "argv": command(model, name), **metrics,
        "input_rgb": artifact(directory, f"rgb/{name}.png"),
        "raw": artifact(directory, raw), "rgba": artifact(directory, out), "log": artifact(directory, log),
    }


def sheets(directory, samples, sources, generate=False):
    labels = ("Nearest neighbor 4x", "RealESRGAN x4plus", "RealESRGAN x4plus-anime (anime6B)")
    for group in GENERATORS:
        names = [entry["id"] for entry in samples if entry["group"] == group]
        width = max(sources[name].width * 4 for name in names) + 32
        height = 28 + sum(sources[name].height * 4 + 30 for name in names)
        for background, color in BACKGROUND.items():
            canvas = Image.new("RGB", (max(width, 188) * 3, height), color)
            draw = ImageDraw.Draw(canvas)
            ink = "#211e1a" if background == "light" else "#f0ece4"
            for column, label in enumerate(labels):
                draw.text((column * (canvas.width // 3) + 8, 6), label, fill=ink)
            y = 28
            for name in names:
                source = sources[name]
                size = (source.width * 4, source.height * 4)
                draw.text((8, y), f"{name} ({source.width}x{source.height})", fill=ink)
                images = [source.resize(size, NEAREST)]
                images.extend(read_png(directory / model / "rgba" / f"{name}.png", "RGBA")
                              for model in MODELS)
                for column, image in enumerate(images):
                    canvas.paste(image, (column * (canvas.width // 3) + 8, y + 18), image)
                y += size[1] + 30
            path = f"sheets/{group}-{background}.png"
            if generate:
                canvas.save(directory / path)
            actual = read_png(directory / path, "RGB")
            require(actual.size == canvas.size and ImageChops.difference(actual, canvas).getbbox() is None,
                    f"paired sheet differs from PNGs: {path}")
            yield artifact(directory, path)


def capture_hardware(directory, env):
    commands = {
        "nvidia-smi.txt": ["nvidia-smi", "--query-gpu=name,memory.total,driver_version", "--format=csv"],
        "vulkaninfo.txt": ["vulkaninfo", "--summary"],
    }
    for path, args in commands.items():
        with (directory / path).open("wb") as stream:
            subprocess.run(
                args, env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=15, check=True,
            )


def hardware(directory):
    nvidia = (directory / "nvidia-smi.txt").read_text(encoding="utf-8")
    match = re.search(rf"^{DEVICE}, (4096) MiB, ([\d.]+)$", nvidia, re.MULTILINE)
    require(match, "expected GTX 1650 Ti with 4096 MiB in nvidia-smi")
    vulkan = (directory / "vulkaninfo.txt").read_text(encoding="utf-8", errors="replace")
    require(re.search(rf"deviceName\s*= {DEVICE}", vulkan), "missing NVIDIA Vulkan device")
    return {
        "backend": "Vulkan (NVIDIA proprietary)", "device": DEVICE, "device_index": 0,
        "vram_mib": int(match[1]), "driver": match[2], "child_environment": ENV,
        "nvidia_smi": artifact(directory, "nvidia-smi.txt"),
        "vulkaninfo": artifact(directory, "vulkaninfo.txt"),
    }


def comparison(directory, manifest, sources, runs, generate_sheets=False):
    previous_end = 0
    totals = {}
    for model in MODELS:
        total = 0
        for name, source in sources.items():
            record = runs[model][name]
            started, ended, elapsed = (record[key] for key in ("start_ns", "end_ns", "elapsed_ns"))
            require(previous_end <= started < ended and elapsed == ended - started,
                    f"invalid or overlapping timing: {model}/{name}")
            previous_end = ended
            total += elapsed
            require(read_png(directory / "rgb" / f"{name}.png", "RGB").tobytes()
                    == scrub_rgb(source, source.getchannel("A")).tobytes(), f"incorrect model input: {name}")
            expected = inference_record(directory, model, name, source, {
                "start_ns": started, "end_ns": ended, "elapsed_ns": elapsed,
            })
            require(record == expected, f"inference record mismatch: {model}/{name}")
        totals[model] = total
    require(any(runs[MODELS[0]][name]["rgba"]["sha256"] != runs[MODELS[1]][name]["rgba"]["sha256"]
                for name in sources), "both models produced identical PNGs for every fixture")
    return {
        "selection_sha256": hashlib.sha256(MANIFEST.read_text(encoding="utf-8").encode()).hexdigest(),
        "archive_sha256": manifest["archive_sha256"],
        "tool_sha256": manifest["tool_sha256"], "hardware": hardware(directory),
        "runtime": {"python": platform.python_version(), "pillow": pillow_version},
        "inputs": {name: artifact(directory, f"inputs/{name}.png") for name in sources},
        "runs": runs, "total_child_ns": totals,
        "sheets": list(sheets(directory, manifest["samples"], sources, generate_sheets)),
    }


def review_evidence(manifest, report):
    review = REVIEW.read_text(encoding="utf-8")
    _, _, recommendation = review.partition("## Recommendation\n")
    first_paragraph = recommendation.split("\n## ", maxsplit=1)[0].strip()
    require(any(first_paragraph.startswith(f"Use `{model}`") for model in MODELS),
            "missing model recommendation")
    require(all(example in report["inputs"]
                and re.search(rf"^\| `{re.escape(example)}` \| [^|\r\n]+ \|$", review, re.MULTILINE)
                for example in manifest["review_examples"]), "missing side-by-side observations")
    require(all(f"[`{sheet['path']}`]" in review for sheet in report["sheets"]),
            "review does not link all paired sheets")
    return sha256(REVIEW)


def run(directory, manifest, tool):
    directory.mkdir()
    for folder in ("inputs", "rgb", "sheets", *(f"{model}/{kind}" for model in MODELS
                                               for kind in ("raw", "rgba", "logs"))):
        (directory / folder).mkdir(parents=True, exist_ok=True)
    sources = read_samples(manifest, directory, generate=True)
    for name, image in sources.items():
        scrub_rgb(image, image.getchannel("A")).save(directory / "rgb" / f"{name}.png")
    env = {key: value for key, value in os.environ.items() if not key.upper().startswith("VK_")}
    env.update(ENV)
    capture_hardware(directory, env)
    hardware(directory)
    runs = {model: {} for model in MODELS}
    for model in MODELS:
        for name, source in sources.items():
            timing = infer(tool, directory, model, name, env)
            raw = read_png(directory / model / "raw" / f"{name}.png", "RGB")
            combine(source, raw).save(directory / model / "rgba" / f"{name}.png")
            runs[model][name] = inference_record(directory, model, name, source, timing)
            print(f"{model} {name} {timing['elapsed_ns'] / 1e9:.3f}s", flush=True)
    save_json(directory / "comparison.json", comparison(directory, manifest, sources, runs, True))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("run", "check"))
    parser.add_argument("run_id")
    args = parser.parse_args()
    if not re.fullmatch(r"[a-z0-9][a-z0-9-]*", args.run_id) or args.run_id == "tool":
        parser.error("use a lowercase alphanumeric run id, with optional hyphens")
    try:
        manifest = load_json(MANIFEST)
        directory = RUNTIME / args.run_id
        tool = RUNTIME / "tool"
        archive = RUNTIME / manifest["archive"]
        verify_tool(manifest, archive, tool, extract=args.action == "run")
        if args.action == "run":
            run(directory, manifest, tool)
        else:
            report_path = directory / "comparison.json"
            report = load_json(report_path)
            sources = read_samples(manifest, directory)
            require(set(report["runs"]) == set(MODELS)
                    and all(set(report["runs"][model]) == set(sources) for model in MODELS),
                    "unexpected inference records")
            require(report == comparison(directory, manifest, sources, report["runs"]),
                    "comparison report mismatch")
            print(f"comparison.json sha256 {sha256(report_path)}")
            print(f"review sha256 {review_evidence(manifest, report)}")
            print("OPW22_STAGE3A_MODEL_COMPARISON PASS")
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        parser.error(str(error))


if __name__ == "__main__":
    main()
