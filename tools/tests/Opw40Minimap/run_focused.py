"""Build and exercise the in-game radar against the pinned OpenRA Null platform."""

import argparse
import hashlib
import json
import os
import shutil
import subprocess
from pathlib import Path

ENGINE = "a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697"
RECIPE_HASH = "d3073ac57428db3cf051865953439b0d4ad67012b168b7dbbff9fc85f3307ef6"
ENGINE_HASHES = {
    "OpenRA.Game.dll": "45355d7045a16e94c7ac0d21cd6f620e01af2a5bdffd13b60aee6e621daa52b7",
    "OpenRA.Mods.Common.dll": "057d6940cae51711f8273edad9c088b0b76cacb36e4804d94f459aeedaadc2ce",
    "OpenRA.Platforms.Null.dll": "25985f5c5461ca5e0daed206dd56e0319323e5b98b33ef6334365031849d8298",
}
MARKER = "OPW40_MINIMAP_FOCUSED PASS"


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--engine", type=Path, required=True, help="Wave 1 engine from the tick 1378 HD replay")
    parser.add_argument("--fixtures", type=Path, required=True, help="Engine fixture root from the HUD replay")
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--compile-recipe", type=Path, required=True)
    args = parser.parse_args()
    here = Path(__file__).resolve().parent
    source = here.parents[2]
    lane = source / ".runtime" / "opw40-minimap-1390"
    scratch = lane / "scratch"
    try:
        with (scratch / "build-access").open("xb"):
            pass
        (scratch / "build-access").unlink()
        staged = scratch / "staged"
    except OSError:
        staged = lane / "staged"
    engine = args.engine.resolve()
    if (engine / "VERSION").read_text(encoding="ascii").strip() != ENGINE:
        raise SystemExit("Engine version differs from the OPW-40h pin")
    for name, expected in ENGINE_HASHES.items():
        if sha256(engine / "bin" / name) != expected:
            raise SystemExit(f"Engine binary differs from the pin: {name}")
    if sha256(args.compile_recipe) != RECIPE_HASH:
        raise SystemExit("Compilation recipe differs from the OPW-40h pin")

    binary = staged / "bin"
    mods = staged / "mods"
    fixture = mods / "minimap"
    support = staged / "support"
    for path in (binary, fixture, support, staged / "temp", staged / "nuget"):
        path.mkdir(parents=True, exist_ok=True)
    for item in (engine / "bin").iterdir():
        if item.suffix == ".dll" or item.name in ("OpenRA.Game.deps.json", "OpenRA.Mods.Pw.deps.json"):
            shutil.copyfile(item, binary / item.name)
    shutil.copytree(here / "Fixture", fixture, dirs_exist_ok=True)
    recipe = args.compile_recipe.read_text(encoding="utf-8").replace("../../", source.as_posix() + "/")
    (staged / "CompileMod.csproj").write_text(recipe, encoding="utf-8")

    # Exercise the bound radar and attack overlay from the real HUD layout.
    layout = (source / "mods/pw/chrome/layouts/ingame-player.yaml").read_text(encoding="utf-8")
    radar = layout[layout.index("\t\tRadar@RADAR:"):].split("\n\t\t# ", 1)[0].rstrip()
    overlay = layout[layout.index("\t\tExposureRadar@EXPOSURE_RADAR:"):].split("\n\t\t# ", 1)[0].rstrip()
    (fixture / "layout.yaml").write_text(
        "Container@MINIMAP_FIXTURE:\n\tX: 339\n\tY: 450\n\tWidth: 118\n\tHeight: 127\n\tChildren:\n"
        f"{radar}\n{overlay}\n",
        encoding="utf-8",
    )

    env = {
        **os.environ,
        "DOTNET_CLI_HOME": str(staged / "dotnet-home"),
        "DOTNET_CLI_UI_LANGUAGE": "en-US",
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "1",
        "DOTNET_GENERATE_ASPNET_CERTIFICATE": "false",
        "DOTNET_NOLOGO": "1",
        "NUGET_PACKAGES": str(staged / "nuget"),
        "TEMP": str(staged / "temp"),
        "TMP": str(staged / "temp"),
    }

    def run(name, *argv):
        command = [str(args.dotnet.resolve()), *map(str, argv)]
        log = staged / f"{name}.log"
        with log.open("wb") as stream:
            result = subprocess.run(
                command, cwd=source, env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=105, check=False,
            )
        record = {"argv": command, "exit": result.returncode, "log": str(log), "sha256": sha256(log)}
        (staged / f"{name}.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
        if result.returncode:
            raise SystemExit(f"{name} exited with status {result.returncode}. See {log}")
        output = log.read_text(encoding="utf-8", errors="replace")
        print(output, end="")
        return output

    common = (
        "-c", "Release", f"-p:EngineBin={binary}", "--disable-build-servers", "-p:UseSharedCompilation=false",
        "-p:NuGetAudit=false", f"-p:RestoreSources={staged / 'nuget'}",
    )
    run("compile-mod", "build", staged / "CompileMod.csproj", *common)
    shutil.copyfile(staged / "compiled/OpenRA.Mods.Pw.dll", binary / "OpenRA.Mods.Pw.dll")
    run(
        "compile-probe", "build", here / "Opw40Minimap.csproj", *common,
        f"-p:BaseIntermediateOutputPath={staged.as_posix()}/probe-obj/", "-o", binary,
    )
    result = run(
        "focused", "exec", "--additional-deps", binary / "OpenRA.Game.deps.json",
        "--additional-deps", binary / "OpenRA.Mods.Pw.deps.json", binary / "Opw40Minimap.dll",
        args.fixtures.resolve(), mods, support,
    )
    if MARKER not in result.splitlines():
        raise SystemExit("The focused probe exited without its PASS marker")


if __name__ == "__main__":
    main()
