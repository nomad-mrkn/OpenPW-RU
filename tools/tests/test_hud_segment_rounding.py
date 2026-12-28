"""Check the HUD's whole-cell ceiling in .NET 10 without starting the renderer."""

import os
from pathlib import Path
import re
import subprocess
import tempfile


def test_hud_segment_rounding():
    root = Path(__file__).resolve().parents[2]
    source = (root / "OpenRA.Mods.Pw/Traits/Render/PwSelectionDecorations.cs").read_text(encoding="utf-8")
    # DrawTrack is private and draws immediately. Run its actual fill calculation in isolation.
    pitch = re.search(r"\bconst int Pitch\s*=[^;]+;", source)
    fill = re.search(r"\bvar fill\s*=[^;]+;", source.split("void DrawTrack(", 1)[1])
    assert pitch and fill, "Update the arithmetic probe if the drawing method moves"
    program = """#:property PublishAot=false
using System;

static void Check(int cells, int value, int max, int expected)
{
    checked
    {
        var settings = new { WorldBarCells = 0 };
        PITCH_DECLARATION
        FILL_CALCULATION
        if (fill != Pitch * expected)
        {
            Console.Error.WriteLine($"{value}/{max} over {cells} cells: expected {expected}, got {fill / Pitch}");
            Environment.ExitCode = 1;
        }
    }
}

// Exact 60% and the adjacent values must not cross the same boundary.
Check(45, 2399, 4000, 27);
Check(45, 2400, 4000, 27);
Check(45, 2401, 4000, 28);
Check(45, 300, 4500, 3);
Check(45, int.MinValue, 4000, 0);
Check(45, 0, 4000, 0);
Check(45, 1, 4000, 1);
Check(45, 4000, 4000, 45);
Check(45, int.MaxValue, 4000, 45);
// A 32-bit product or a 32-bit ceiling adjustment would overflow.
Check(45, int.MaxValue - 1, int.MaxValue, 45);
Check(1, int.MaxValue, int.MaxValue, 1);
Check(2, 1073741824, int.MaxValue, 2);
""".replace("PITCH_DECLARATION", pitch[0]).replace("FILL_CALCULATION", fill[0])

    sdk = os.environ.get("DOTNET_ROOT")
    dotnet = Path(sdk) / ("dotnet.exe" if os.name == "nt" else "dotnet") if sdk else "dotnet"
    with tempfile.TemporaryDirectory() as tmp:
        (Path(tmp) / "NuGet.Config").write_text(
            "<configuration><packageSources><clear/></packageSources></configuration>", encoding="utf-8"
        )
        file = Path(tmp) / "probe.cs"
        file.write_text(program, encoding="utf-8")
        result = subprocess.run(
            [dotnet, "run", "--file", file, "--no-cache", "--disable-build-servers"],
            cwd=tmp, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=90,
        )
        assert result.returncode == 0, result.stdout + result.stderr


if __name__ == "__main__":
    test_hud_segment_rounding()
