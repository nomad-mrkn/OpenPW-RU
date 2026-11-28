"""Double an authored image or uniform-grid RGBA sheet offline."""

import argparse
import ctypes
import hashlib
import os
import subprocess
from contextlib import nullcontext
from pathlib import Path
from tempfile import TemporaryDirectory

from PIL import Image

SCALE = 2
NEAREST = Image.Resampling.NEAREST
MODEL = "realesr-animevideov3"
TOOL_HASHES = {
    "realesrgan-ncnn-vulkan.exe": "07e49f7cbb4ede01ae4dd4c399d3a7e5846e3d2085c3128eff881e55cb7b1a0c",
    "vcomp140.dll": "8f72ef2e483465444b2059fc6744d6cb22cd8d8a27f6fa56befd2a42dcd0f78b",
    f"models/{MODEL}-x2.param": "b88ff4f00ebf019a7fdac17fdd45a7fd3665d37509efc5baf2e4da2e24420a04",
    f"models/{MODEL}-x2.bin": "548a36f9c3f4ab8da56cd3b13badf23968bee207b396dad14d04b830e5f2ab2d",
}


def load_source(path, cell_size):
    with Image.open(path) as image:
        if image.width <= 0 or image.height <= 0 or getattr(image, "n_frames", 1) != 1:
            raise ValueError("input must be a single image with positive dimensions")
        if cell_size is not None:
            width, height = cell_size
            if (
                width <= 0
                or height <= 0
                or image.width % width
                or image.height % height
            ):
                raise ValueError(
                    "positive cell dimensions must divide the image dimensions"
                )
            if image.mode != "RGBA":
                raise ValueError("a grid sheet must be RGBA")
        source = image.convert("RGBA")
        source.info.clear()
        return source


def pin_cpu():
    """Limit this Windows process and its inference child to two logical CPUs."""
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.GetCurrentProcess.restype = ctypes.c_void_p
    kernel.GetProcessAffinityMask.argtypes = (
        ctypes.c_void_p,
        ctypes.POINTER(ctypes.c_size_t),
        ctypes.POINTER(ctypes.c_size_t),
    )
    kernel.SetProcessAffinityMask.argtypes = (ctypes.c_void_p, ctypes.c_size_t)
    process = kernel.GetCurrentProcess()
    allowed, system = ctypes.c_size_t(), ctypes.c_size_t()
    if not kernel.GetProcessAffinityMask(
        process, ctypes.byref(allowed), ctypes.byref(system)
    ):
        raise ctypes.WinError(ctypes.get_last_error())
    first = allowed.value & -allowed.value
    rest = allowed.value ^ first
    selected = first | (rest & -rest)
    if not kernel.SetProcessAffinityMask(process, selected):
        raise ctypes.WinError(ctypes.get_last_error())
    return hex(selected)


def remove_hidden_rgb(rgb, alpha):
    rgb.paste((0, 0, 0), mask=alpha.point([255] + [0] * 255))


def model_upscale(source, size, tool_dir, driver, work):
    alpha = source.getchannel("A")
    rgb = source.convert("RGB")
    remove_hidden_rgb(rgb, alpha)
    rgb.save(work / "input.png")
    command = [
        str(tool_dir / "realesrgan-ncnn-vulkan.exe"),
        "-i",
        "input.png",
        "-o",
        "model-rgb.png",
        "-s",
        str(SCALE),
        "-t",
        "128",
        "-m",
        str(tool_dir / "models"),
        "-n",
        MODEL,
        "-j",
        "1:1:1",
        "-f",
        "png",
        "-v",
    ]
    limits = {
        "OMP_NUM_THREADS": "2",
        "OMP_THREAD_LIMIT": "2",
        "VK_DRIVER_FILES": str(driver),
        "VK_LOADER_LAYERS_DISABLE": "~implicit~",
    }
    print(f"Inference CPU affinity {pin_cpu()}", flush=True)
    for name, value in limits.items():
        print(f"{name}={value}", flush=True)
    print(f"Working directory {work}\n{subprocess.list2cmdline(command)}", flush=True)
    subprocess.run(
        command, cwd=work, env={**os.environ, **limits}, check=True, timeout=25
    )
    with Image.open(work / "model-rgb.png") as raw:
        if raw.mode != "RGB" or raw.size != size:
            raise ValueError(
                f"expected model RGB output of size {size}, got {raw.mode} {raw.size}"
            )
        result = raw.copy()
    scaled_alpha = alpha.resize(size, NEAREST)
    remove_hidden_rgb(result, scaled_alpha)
    result.putalpha(scaled_alpha)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path, help="authored single-frame image")
    parser.add_argument("output", type=Path, help="destination PNG")
    parser.add_argument("--cell-size", type=int, nargs=2, metavar=("WIDTH", "HEIGHT"))
    parser.add_argument(
        "--tool-dir", type=Path, help="enable the pinned Windows model backend"
    )
    parser.add_argument(
        "--driver", type=Path, help="Vulkan ICD JSON for the model subprocess"
    )
    parser.add_argument(
        "--model-work-dir", type=Path, help="new directory for retained model PNGs"
    )
    args = parser.parse_args()
    if bool(args.tool_dir) != bool(args.driver) or (
        args.model_work_dir and not args.tool_dir
    ):
        parser.error("model processing requires --tool-dir and --driver together")
    try:
        output = args.output.resolve()
        if output.suffix.lower() != ".png":
            raise ValueError("output must have a .png extension")
        if args.input.resolve() == output or (
            output.exists() and output.samefile(args.input)
        ):
            raise ValueError("input and output must be different files")
        source = load_source(args.input, args.cell_size)
        size = source.width * SCALE, source.height * SCALE
        if args.tool_dir:
            if os.name != "nt":
                raise ValueError("the pinned model backend requires Windows")
            tool_dir, driver = args.tool_dir.resolve(), args.driver.resolve(strict=True)
            if not driver.is_file() or driver.suffix.lower() != ".json":
                raise ValueError("driver must be a Vulkan ICD JSON file")
            for name, expected in TOOL_HASHES.items():
                with (tool_dir / name).open("rb") as stream:
                    if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
                        raise ValueError(f"pinned tool SHA-256 mismatch for {name}")
            if args.model_work_dir:
                work = args.model_work_dir.resolve()
                work.mkdir()
                workspace = nullcontext(work)
            else:
                workspace = TemporaryDirectory(prefix="upscale-", dir=output.parent)
            with workspace as work:
                result = model_upscale(source, size, tool_dir, driver, Path(work))
        else:
            result = source.resize(size, NEAREST)
        with TemporaryDirectory(prefix="upscale-", dir=output.parent) as work:
            staged = Path(work) / "result.png"
            result.save(staged)
            staged.replace(output)
    except (
        OSError,
        ValueError,
        subprocess.SubprocessError,
        Image.DecompressionBombError,
    ) as error:
        parser.error(str(error))


if __name__ == "__main__":
    main()
