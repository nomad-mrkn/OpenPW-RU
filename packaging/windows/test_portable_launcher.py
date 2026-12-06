"""Exercise the Windows portable entry point with a child that reports its locale."""

import os
import subprocess
import time
from pathlib import Path

import pytest

LOCALE = "OPENPW_UI_LOCALE"
LOCALE_DEFAULT = "OPENPW_UI_LOCALE_DEFAULT"


@pytest.mark.skipif(os.name != "nt", reason="Windows launcher")
@pytest.mark.parametrize(("caller_locale", "expected"), [(None, "ru"), ("en", "en")])
def test_portable_launcher_child_locale(tmp_path, caller_locale, expected):
    csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    top = tmp_path / "OpenPW.exe"
    game = tmp_path / "game"
    game.mkdir()
    stub = tmp_path / "Stub.cs"
    stub.write_text(
        """using System;
using System.IO;
class Stub
{
    static void Main(string[] args)
    {
        File.WriteAllText("locale-default.txt", Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE_DEFAULT") ?? "");
        File.WriteAllText("locale.tmp", Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE") + "|" + args[0]);
        File.Move("locale.tmp", "locale.txt");
    }
}
""",
        encoding="ascii",
    )
    env = os.environ.copy()
    env["TEMP"] = env["TMP"] = str(tmp_path)
    env.pop(LOCALE, None)
    env.pop(LOCALE_DEFAULT, None)
    if caller_locale is not None:
        env[LOCALE] = caller_locale
    for source, target in (
        (Path(__file__).with_name("PortableLauncher.cs"), top),
        (stub, game / "OpenPW.exe"),
    ):
        subprocess.run(
            [str(csc), "/nologo", "/target:winexe", f"/out:{target}", str(source)],
            cwd=tmp_path, env=env, check=True, timeout=15,
        )

    subprocess.run([str(top), "argument with spaces"], cwd=tmp_path, env=env, check=True, timeout=10)
    output = game / "locale.txt"
    deadline = time.monotonic() + 10
    while not output.exists() and time.monotonic() < deadline:
        time.sleep(0.05)
    assert output.read_text(encoding="utf-8") == f"{expected}|argument with spaces"
    assert (game / "locale-default.txt").read_text(encoding="utf-8") == ("ru" if caller_locale is None else "")
