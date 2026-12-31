"""Run the target-feedback fixture with the authenticated Wave 2 engine binaries."""

import argparse
import hashlib
import json
import os
import shutil
import subprocess
from pathlib import Path

ENGINE_HASHES = {
    "OpenRA.Game.dll": "77a53b61dff67517c59c0612c93bd46c51617cb2487066638e441fbf9528b6ec",
    "OpenRA.Mods.Common.dll": "ba5d2ec563d6d1cdc1b5d46ef97dbd658aeae9c385391ce26f469384c83b48e7",
    "OpenRA.Platforms.Null.dll": "a5edf454730cb4f9bb8b2b8c09143d97bde4ce8f7e821e14606cb88097aad4d6",
}
WAVE2_INVENTORY_HASH = "9e2cc876206eaf2029066f9312ec4ce259c94c0f9e8c68a0270b9f2e12597702"
RECIPE_HASH = "d3073ac57428db3cf051865953439b0d4ad67012b168b7dbbff9fc85f3307ef6"
MARKER = "OPW41_TARGET_FEEDBACK_FOCUSED PASS"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--engine", type=Path, required=True)
    parser.add_argument("--wave2-engine-inventory", type=Path,
                        help="Use the pinned tick 1608 inventory for OpenRA c544bb83")
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--compile-recipe", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--own-mobile", action="store_true", help="Check explicit Attack orders on friendly units")
    args = parser.parse_args()
    here = Path(__file__).resolve().parent
    root = here.parents[2]
    output = args.output.resolve()
    if not output.is_relative_to(root / ".runtime"):
        raise SystemExit("Place the fixture output under the worktree's .runtime directory")

    if args.wave2_engine_inventory is None:
        for name, expected in ENGINE_HASHES.items():
            if digest(args.engine / name) != expected:
                raise SystemExit(f"Engine binary differs from the pin: {name}")
    else:
        if digest(args.wave2_engine_inventory) != WAVE2_INVENTORY_HASH:
            raise SystemExit("Wave 2 engine inventory differs from the pin")
        inventory = json.loads(args.wave2_engine_inventory.read_bytes())
        if {path.name for path in args.engine.iterdir()} != inventory.keys():
            raise SystemExit("Engine directory entries differ from the Wave 2 inventory")
        for name, entry in inventory.items():
            path = args.engine / name
            if not path.is_file() or path.stat().st_size != entry["bytes"] or digest(path) != entry["sha256"]:
                raise SystemExit(f"Engine file differs from the Wave 2 inventory: {name}")
    if digest(args.compile_recipe) != RECIPE_HASH:
        raise SystemExit("Compilation recipe differs from the pin")

    output.mkdir(parents=True)
    binary = output / "bin"
    mods = output / "mods"
    fixture = mods / "minimap"
    for path in (binary, output / "support", output / "temp", output / "nuget"):
        path.mkdir()
    for path in args.engine.iterdir():
        # The SDK supplies its own framework references. Keep the OpenRA and third-party assemblies.
        framework = path.name.startswith(("System", "Microsoft.VisualBasic")) or path.name in (
            "OpenRA.Mods.Pw.dll", "mscorlib.dll", "netstandard.dll", "WindowsBase.dll", "Microsoft.CSharp.dll",
        )
        if path.suffix == ".dll" and not framework:
            shutil.copyfile(path, binary / path.name)

    shutil.copytree(here.parent / "Opw40Minimap" / "Fixture", fixture)
    manifest = (fixture / "mod.yaml").read_text(encoding="utf-8")
    manifest = manifest.split("ChromeLayout:\n", 1)[0] + "Weapons:\n\tminimap|weapons.yaml\n"
    (fixture / "mod.yaml").write_text(manifest, encoding="utf-8")
    with (fixture / "metrics.yaml").open("a", encoding="utf-8") as metrics:
        metrics.write("\tClickSound: click\n\tClickDisabledSound: click\n")
    for name in ("rules.yaml", "weapons.yaml"):
        shutil.copyfile(here / name, fixture / name)

    recipe = args.compile_recipe.read_text(encoding="utf-8").replace("../../", root.as_posix() + "/")
    project = output / "CompileMod.csproj"
    project.write_text(recipe, encoding="utf-8")
    env = {
        **os.environ,
        "DOTNET_CLI_HOME": str(output / "dotnet-home"),
        "DOTNET_CLI_UI_LANGUAGE": "en-US",
        "DOTNET_PROCESSOR_COUNT": "4",
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "1",
        "DOTNET_GENERATE_ASPNET_CERTIFICATE": "false",
        "NUGET_PACKAGES": str(output / "nuget"),
        "TEMP": str(output / "temp"),
        "TMP": str(output / "temp"),
    }

    def run(name, *argv):
        command = [str(args.dotnet.resolve()), *map(str, argv)]
        log = output / f"{name}.log"
        with log.open("wb") as stream:
            result = subprocess.run(command, cwd=root, env=env, stdout=stream, stderr=subprocess.STDOUT,
                                    timeout=100, check=False)
        (output / f"{name}.json").write_text(json.dumps({
            "argv": command, "exit": result.returncode, "log": str(log), "sha256": digest(log),
        }, indent=2), encoding="utf-8")
        message = log.read_text(encoding="utf-8", errors="replace")
        print(message, end="")
        result.check_returncode()
        return message

    common = (
        "-c", "Release", "-m:1", "--disable-build-servers", "-p:UseSharedCompilation=false",
        "-p:NuGetAudit=false", f"-p:RestoreSources={output / 'nuget'}", f"-p:EngineBin={binary}",
    )
    run("compile-mod", "build", project, *common, "-o", output / "compiled")
    shutil.copyfile(output / "compiled/OpenRA.Mods.Pw.dll", binary / "OpenRA.Mods.Pw.dll")
    run("compile-probe", "build", here / "Opw41TargetFeedback.csproj", *common,
        f"-p:BaseIntermediateOutputPath={output.as_posix()}/probe-obj/", "-o", binary)
    engine_dir = args.engine.resolve()
    if args.wave2_engine_inventory is not None:
        # The inventory contains binaries only. NullPlatform ignores the shader source,
        # but Renderer still reads these two files when it constructs the bindings.
        engine_dir = output
        shaders = engine_dir / "glsl"
        shaders.mkdir()
        for name in ("combined.vert", "combined.frag"):
            (shaders / name).touch()
    options = ["--own-mobile"] if args.own_mobile else []
    result = run("focused", binary / "Opw41TargetFeedback.dll",
                 engine_dir, mods, output / "support", *options)
    marker = "OWN_MOBILE PASS" if args.own_mobile else MARKER
    if marker not in result.splitlines():
        raise SystemExit("The focused probe exited without its PASS marker")


if __name__ == "__main__":
    main()
