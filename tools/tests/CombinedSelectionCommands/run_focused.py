import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
from pathlib import Path

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parents[2]
LANE = "opw34-opw36-combined-fixture-969"
ENGINE_VERSION = "a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697"
ENGINE_BINARIES = {
    "OpenRA.Game.dll": "24c6e5af47e029acd343314270721a15f59d26c5d57109cc342236000317b493",
    "OpenRA.Mods.Common.dll": "8c8eb2770883f0424fecf5cd0fb10597eacd9544c1c78c5672d5863d0c0b28f1",
    "OpenRA.Platforms.Null.dll": "715998676d37b41f49029cf8e63a9d2a6e444c041645f88aff377d9d73d053c9",
}
HISTORICAL_PROGRAM = "2d8169498340fd463309efef7f335eb6dd1b5051c71e7e56c2a64c08ca80334e"
COMBINED_PROGRAM = "77323ec0ab6cc50670feda324d2e71cdd57ce2cbdacace6ef25b52b4118a1300"
COMPILE_RECIPE = "d3073ac57428db3cf051865953439b0d4ad67012b168b7dbbff9fc85f3307ef6"


def require_hash(path, expected):
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise SystemExit(f"SHA-256 mismatch for {path}")


def main():
    parser = argparse.ArgumentParser(description="Replay the combined OpenPW panel fixture on OpenRA Null.")
    for name in ("replay-root", "dotnet", "compile-recipe"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    parser.add_argument("--attempt", required=True)
    args = parser.parse_args()
    if not re.fullmatch(r"[a-zA-Z0-9_-]+", args.attempt):
        parser.error("--attempt must be a directory name using letters, digits, underscores or hyphens")

    engine_input = args.replay_root.resolve() / "engine"
    support_input = args.replay_root.resolve() / "support"
    dotnet = args.dotnet.resolve(strict=True)
    mod_recipe = args.compile_recipe.resolve(strict=True)
    old_probe = HERE.parent / "UnitPositionCommands"
    if (engine_input / "VERSION").read_text(encoding="utf-8").strip() != ENGINE_VERSION:
        raise SystemExit("Engine version mismatch")
    require_hash(old_probe / "Program.cs", HISTORICAL_PROGRAM)
    require_hash(mod_recipe, COMPILE_RECIPE)
    for name, digest in ENGINE_BINARIES.items():
        require_hash(engine_input / "bin" / name, digest)

    output = SOURCE / ".runtime" / LANE / args.attempt
    output.mkdir(parents=True, exist_ok=False)
    engine = output / "engine"
    bin_dir = engine / "bin"
    build = output / "build"
    mods = output / "mods"
    for name in ("temp", "offline-feed"):
        (output / name).mkdir()
    env = os.environ | {
        "OPENPW_UI_LOCALE": "ru",
        "DOTNET_CLI_HOME": str(output / "dotnet-home"),
        "DOTNET_CLI_UI_LANGUAGE": "en-US",
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "true",
        "DOTNET_NOLOGO": "1",
        "NUGET_PACKAGES": str(output / "nuget"),
        "TEMP": str(output / "temp"),
        "TMP": str(output / "temp"),
    }

    def run(name, argv, cwd):
        command = [str(arg) for arg in argv]
        (output / f"{name}.argv.json").write_text(json.dumps(command, indent=2) + "\n", encoding="utf-8")
        log_path = output / f"{name}.log"
        with log_path.open("wb") as log:
            try:
                result = subprocess.run(command, cwd=cwd, env=env, stdout=log, stderr=subprocess.STDOUT,
                                        timeout=110, check=False)
                exit_code = result.returncode
            except subprocess.TimeoutExpired as error:
                (output / f"{name}.exit.txt").write_text("timeout\n", encoding="utf-8")
                raise SystemExit(f"{name} timed out. See {log_path}") from error

        (output / f"{name}.exit.txt").write_text(f"{exit_code}\n", encoding="utf-8")
        if exit_code:
            raise SystemExit(f"{name} exited with code {exit_code}. See {log_path}")
        return log_path.read_text(encoding="utf-8", errors="replace").splitlines()

    def compile_project(project, name):
        run(name, [
            dotnet, "build", project, "-c", "Release", f"-p:EngineBin={bin_dir}",
            f"-p:RestoreSources={output / 'offline-feed'}", "-m:1", "--disable-build-servers",
            "-p:UseSharedCompilation=false",
        ], build)

    def stage_project(source_dir):
        project_dir = build / source_dir.name
        project_dir.mkdir()
        for name in ("Program.cs", f"{source_dir.name}.csproj"):
            shutil.copyfile(source_dir / name, project_dir / name)
        return project_dir / f"{source_dir.name}.csproj"

    def replay(name, project, markers, *options):
        log_dir = output / name
        log_dir.mkdir()
        support = log_dir / "support"
        shutil.copytree(support_input / "Content", support / "Content")
        lines = run(name, [
            dotnet, "exec", "--additional-deps", bin_dir / "OpenRA.Game.deps.json",
            "--additional-deps", bin_dir / "OpenRA.Mods.Pw.deps.json", bin_dir / f"{project.stem}.dll",
            engine, f"{mods},{engine / 'mods'}", support, log_dir, *options,
        ], bin_dir)
        for marker in markers:
            if marker not in lines:
                raise SystemExit(f"Missing {marker} in {name}.log")
            print(marker, flush=True)

    shutil.copytree(engine_input, engine)
    shutil.copytree(SOURCE / "mods/pw", mods / "pw")
    build.mkdir()
    private_recipe = build / "CompileMod.csproj"
    private_recipe.write_text(mod_recipe.read_text(encoding="utf-8").replace("../../", SOURCE.as_posix() + "/"),
                              encoding="utf-8")
    compile_project(private_recipe, "compile-mod")
    shutil.copyfile(build / "compiled/OpenRA.Mods.Pw.dll", bin_dir / "OpenRA.Mods.Pw.dll")

    position = stage_project(old_probe)
    panel = stage_project(HERE.parent / "SelectionPanel")
    patch = build / "position-commands.patch"
    patch.write_text((HERE / patch.name).read_text(encoding="utf-8"), encoding="utf-8", newline="\n")
    run("apply-presentation", ["git", "apply", "--no-index", "--unidiff-zero", patch], position.parent)
    require_hash(position.parent / "Program.cs", COMBINED_PROGRAM)
    for project in (position, panel):
        compile_project(project, f"compile-{project.stem}")
        for artifact in (project.parent / "bin/Release/net10.0").glob(f"{project.stem}.*"):
            shutil.copyfile(artifact, bin_dir / artifact.name)

    replay("position-commands", position, (
        "OPW34_OPW36_COMMAND_GRID PASS", "OPW34_GUARD_TARGET_LOSS PASS",
        "OPW34_DEMON_POSITION_COMMANDS PASS", "OPW34_POSITION_COMMANDS_FOCUSED PASS",
    ))
    replay("selection-lifetime", position, ("OPW34_SELECTION_LIFETIME PASS",), "--selection-lifetime")
    replay("selection-panel", panel, ("OPW36_SELECTION_PANEL_FOCUSED PASS",))
    if list(output.rglob("exception*.log")):
        raise SystemExit(f"Unexpected exception logs under {output}")
    print("OPW34_OPW36_COMBINED_FIXTURE PASS")


if __name__ == "__main__":
    main()
