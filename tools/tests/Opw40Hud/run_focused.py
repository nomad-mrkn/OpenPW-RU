"""Compile and exercise the OpenPW bottom HUD on OpenRA Null."""

import argparse
import hashlib
import json
import os
import shutil
import subprocess
from pathlib import Path

ENGINE = "a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697"
ENGINE_HASHES = {
    "OpenRA.Game.dll": "24c6e5af47e029acd343314270721a15f59d26c5d57109cc342236000317b493",
    "OpenRA.Mods.Common.dll": "8c8eb2770883f0424fecf5cd0fb10597eacd9544c1c78c5672d5863d0c0b28f1",
    "OpenRA.Platforms.Null.dll": "715998676d37b41f49029cf8e63a9d2a6e444c041645f88aff377d9d73d053c9",
}
MARKER = "OPW40_HUD_FOCUSED PASS"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--replay-root", type=Path, required=True)
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--compile-recipe", type=Path, required=True)
    parser.add_argument("--attempt", default="coordinator-replay")
    args = parser.parse_args()
    if not args.attempt or not args.attempt.replace("-", "").replace("_", "").isalnum():
        parser.error("--attempt must be a directory name")

    probe = Path(__file__).resolve().parent
    source = probe.parents[2]
    fixture = args.replay_root.resolve()
    output = source / ".runtime" / "opw40-hud-1374" / args.attempt
    pinned = fixture / "engine"
    if (pinned / "VERSION").read_text(encoding="ascii").strip() != ENGINE:
        raise SystemExit("Pinned engine version mismatch")
    for name, expected in ENGINE_HASHES.items():
        actual = hashlib.sha256((pinned / "bin" / name).read_bytes()).hexdigest()
        if actual != expected:
            raise SystemExit(f"Pinned engine binary mismatch: {name}")

    output.mkdir(parents=True)
    build = output / "build"
    build.mkdir()
    logs = output / "logs"
    logs.mkdir()
    temp = output / "temp"
    temp.mkdir()
    nuget = output / "nuget"
    nuget.mkdir()
    engine = output / "engine"
    shutil.copytree(pinned, engine)
    shutil.copytree(source / "mods" / "pw", output / "mods" / "pw")
    support = output / "support"
    content = support / "Content" / "pw"
    shutil.copytree(
        fixture / "support" / "Content" / "pw",
        content,
        ignore=lambda folder, names: set(names) - {"primitive-01"} if Path(folder).name == "maps" else (),
    )
    bin_path = engine / "bin"
    recipe = args.compile_recipe.read_text(encoding="utf-8").replace("../../", source.as_posix() + "/")
    (build / "CompileMod.csproj").write_text(recipe, encoding="utf-8")
    env = {
        **os.environ,
        "OPENPW_UI_LOCALE": "ru",
        "DOTNET_CLI_HOME": str(output / "dotnet-home"),
        "DOTNET_CLI_UI_LANGUAGE": "en-US",
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "true",
        "DOTNET_GENERATE_ASPNET_CERTIFICATE": "false",
        "DOTNET_NOLOGO": "1",
        "NUGET_PACKAGES": str(nuget),
        "TEMP": str(temp),
        "TMP": str(temp),
    }

    def run(name, *params):
        command = [str(args.dotnet.resolve()), *map(str, params)]
        record = {"command": command, "exit": None}
        try:
            with (output / f"{name}.log").open("wb") as log:
                result = subprocess.run(command, cwd=source, env=env, stdout=log, stderr=subprocess.STDOUT,
                                        check=False, timeout=105)
            record["exit"] = result.returncode
        finally:
            (output / f"{name}.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
        result.check_returncode()
        return (output / f"{name}.log").read_text(encoding="utf-8", errors="replace")

    options = ("-c", "Release", f"-p:EngineBin={bin_path}", "--disable-build-servers",
               "-p:UseSharedCompilation=false", "-p:NuGetAudit=false", f"-p:RestoreSources={nuget}")
    run("compile-mod", "build", build / "CompileMod.csproj", *options)
    shutil.copyfile(build / "compiled" / "OpenRA.Mods.Pw.dll", bin_path / "OpenRA.Mods.Pw.dll")
    run("compile-probe", "build", probe / "Opw40Hud.csproj", *options,
        f"-p:BaseIntermediateOutputPath={build.as_posix()}/probe-obj/", "-o", build / "probe")
    for artifact in (build / "probe").glob("Opw40Hud.*"):
        shutil.copyfile(artifact, bin_path / artifact.name)
    result = run("focused", "exec", "--additional-deps", bin_path / "OpenRA.Game.deps.json",
                 "--additional-deps", bin_path / "OpenRA.Mods.Pw.deps.json", bin_path / "Opw40Hud.dll",
                 engine, f"{output / 'mods'},{engine / 'mods'}", support, logs)
    if MARKER not in result.splitlines():
        raise SystemExit(f"Focused marker missing from {output / 'focused.log'}")
    print(result, end="")


if __name__ == "__main__":
    main()
