"""Cross-check the converted campaign names and briefings against the source editions.

Converts the campaign of two original installations (the Russian and the English
edition, both read-only) with the built OpenPW utility, re-derives every mission's
title, objective and briefing lines from each edition's JW2_06.TRC P_SCENA the way
OpenRA.Mods.Pw/AssetInstaller/Campaign.cs does, and proves the conversions through
tools/campaign-smoke: the production mod mount, the map folder package, map.yaml and
the map's own Fluent catalog resolve the title and the briefing on the mission list,
the in-game info (objectives) header and every briefing surface.

    python tools/check_campaign_locale.py \
        --dotnet <sdk>/dotnet.exe --built-root <built tree with engine/bin and mods> \
        --ru-source "D:/Primitive Wars" --en-source "D:/PW/game-src" \
        --out .runtime/opw13-14-campaign-locale-763/check

Writes commands, input digests and the PASS markers into <out>/receipt.json. The
original editions are only read; the converted output stays under <out>.
"""

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CHECK13 = "OPW13_RU_MISSION_NAMES"
CHECK14 = "OPW14_RU_BRIEFING"
MISSIONS = [f"primitive-{n:02d}" for n in range(1, 13)]
# The races as the Russian edition's scenario headings name them (Campaign.cs RaceTitles).
RU_RACE_TITLES = {
    "primitive": "Первобытные",
    "elf": "Эльфы",
    "tyrano": "Тиранос",
    "demon": "Демоны",
}


def sha256(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


# --- The TRC container (docs/formats/trc.md), as OpenRA.Mods.Pw/AssetInstaller/TrcArchive.cs reads it. ---


def read_trc(path):
    data = Path(path).read_bytes()
    assert data[:4] == b"TRC\x1a", path
    count = int.from_bytes(data[4:8], "little")
    used = int.from_bytes(data[8:12], "little")
    data_offset = int.from_bytes(data[12:16], "little")
    assert data_offset == 0x20 + 32 * count, path
    entries = []
    for i in range(count):
        at = 0x20 + 32 * i
        raw = data[at : at + 12]
        name = "" if raw[0] == 0xCC else raw.split(b"\0")[0].decode("cp949")
        entries.append(
            (
                i,
                name,
                int.from_bytes(data[at + 12 : at + 16], "little"),
                int.from_bytes(data[at + 16 : at + 20], "little"),
                int.from_bytes(data[at + 20 : at + 24], "little"),
            )
        )
    return data, data_offset, entries[:used]


def entry_bytes(data, data_offset, entry):
    _, _, offset, unpacked, packed = entry
    start = data_offset + offset
    if packed == unpacked:
        return data[start : start + packed]
    return zlib.decompress(data[start : start + packed])[:unpacked]


def scenario(data, data_offset, entries, prefix):
    group, current = [], None
    for entry in entries:
        name = entry[1]
        if (
            len(name) == 9
            and name[0].isalpha()
            and name[1:3].isdigit()
            and name[3:].upper() == "_S.MP3"
        ):
            current = name[:3].upper()
        if current == prefix:
            group.append(entry)
    scenas = [e for e in group if e[1].upper() == "P_SCENA"]
    assert len(scenas) == 1, (prefix, len(scenas))
    return entry_bytes(data, data_offset, scenas[0])


def null_text(raw, offset, max_len, encoding):
    window = raw[offset : offset + max_len]
    end = window.find(b"\0")
    return window[: end if end >= 0 else max_len].decode(encoding)


# --- The P_SCENA header fields, mirroring Campaign.cs (Field, Lines, StoryParagraphs, Clean). ---


def clean(text):
    return re.sub(r"\s+", " ", text.replace("[", "").replace("]", "")).strip()


def field(header, *names):
    lines = [line.strip() for line in header.replace("\r\n", "\n").split("\n")]
    for name in names:
        for i, line in enumerate(lines):
            if line.lower().startswith(name.lower()) and ":" in line:
                parts = [line[line.index(":") + 1 :].strip()]
                for j in range(i + 1, len(lines)):
                    if not lines[j] or re.match(r"^\w+\s*:", lines[j]):
                        break
                    parts.append(lines[j])
                return name, clean(" ".join(parts))
    return None, None


def first_line(header):
    return next(
        (
            line.strip()
            for line in header.replace("\r\n", "\n").split("\n")
            if line.strip()
        ),
        None,
    )


def story_paragraphs(text):
    paragraphs, current = [], []
    for line in [l.strip() for l in text.replace("\r\n", "\n").split("\n")] + [""]:
        if line.startswith("#") or line == "@":
            continue
        if line:
            current.append(line)
        elif current:
            paragraphs.append(clean(" ".join(current)))
            current = []
    return paragraphs


def expectations(source, encoding, title_fields, objective_fields):
    """Every mission's converted title and briefing lines, re-derived from the source."""
    data, data_offset, entries = read_trc(Path(source) / "Jw2_06.trc")
    maps, russian = [], None
    for number in range(1, 13):
        prefix = f"P{number:02d}"
        raw = scenario(data, data_offset, entries, prefix)
        header = null_text(raw, 8, 0x800, encoding)
        intro = null_text(raw, 0x808, 0x1000, encoding)
        title_label, title = field(header, *title_fields)
        assert title, prefix
        objective_label, objective = field(header, *objective_fields)
        objective = objective or title
        russian = title_label == "Название"
        race_title = RU_RACE_TITLES["primitive"] if russian else "Primitive"
        briefing_lines = []
        heading = first_line(header)
        if heading:
            briefing_lines.append(heading)
        briefing_lines.append(f"{title_label}: {title}")
        briefing_lines.append(f"{objective_label or objective_fields[0]}: {objective}")
        paragraphs = story_paragraphs(intro)
        if paragraphs:
            briefing_lines.append("")
            for i, paragraph in enumerate(paragraphs):
                briefing_lines.append(paragraph)
                if i < len(paragraphs) - 1:
                    briefing_lines.append("")
        maps.append(
            {
                "folder": f"primitive-{number:02d}",
                "title": f"{race_title} {number}: {title}",
                "briefingLines": briefing_lines,
            }
        )

    return {
        "check13": CHECK13,
        "check14": CHECK14,
        "missionsGroup": "Кампания Первобытных" if russian else "Primitive Campaign",
        "missionFolders": MISSIONS,
        "maps": maps,
    }


def convert(dotnet, built_root, source, content, log):
    engine = built_root / "engine"
    command = [
        str(dotnet),
        str(engine / "bin/OpenRA.Utility.dll"),
        "pw",
        "--install-assets",
        str(source),
        "--only",
        "campaign",
        "--out",
        str(content),
    ]
    env = dict(os.environ)
    env.update(
        ENGINE_DIR=str(engine),
        MOD_SEARCH_PATHS=f"{built_root / 'mods'},{engine / 'mods'}",
    )
    with log.open("wb") as stream:
        result = subprocess.run(
            command,
            cwd=engine,
            env=env,
            stdout=stream,
            stderr=subprocess.STDOUT,
            timeout=600,
            check=False,
        )
    assert result.returncode == 0, log.read_text(encoding="utf-8", errors="replace")
    return {
        "argv": command,
        "cwd": str(engine),
        "env": {
            key: value
            for key, value in env.items()
            if key in ("ENGINE_DIR", "MOD_SEARCH_PATHS")
        },
    }


def build_smoke(dotnet, built_root, out):
    engine = built_root / "engine"
    build = out / "smoke-bin"
    result = subprocess.run(
        [
            str(dotnet),
            "build",
            str(ROOT / "tools/campaign-smoke/CampaignSmoke.csproj"),
            "-c",
            "Release",
            f"-p:OpenRAEngine={engine}",
            "-o",
            str(build),
            "--nologo",
            "-v",
            "q",
        ],
        capture_output=True,
        text=True,
        encoding="utf-8",
        timeout=300,
        check=False,
    )
    assert result.returncode == 0, result.stdout + result.stderr

    # The mod assemblies ObjectCreator loads from Platform.BinDir.
    for path in engine.joinpath("bin").iterdir():
        if path.name.endswith((".dll", ".deps.json", ".runtimeconfig.json")):
            shutil.copy2(path, build / path.name)

    return build


def run_smoke(dotnet, built_root, smoke_bin, content, expectations_file, log):
    engine = built_root / "engine"
    command = [
        str(dotnet),
        str(smoke_bin / "CampaignSmoke.dll"),
        str(engine),
        str(built_root / "mods"),
        str(content.parent.parent),
        str(content),
        str(expectations_file),
    ]
    with log.open("wb") as stream:
        result = subprocess.run(
            command,
            cwd=str(ROOT),
            stdout=stream,
            stderr=subprocess.STDOUT,
            timeout=300,
            check=False,
        )
    text = log.read_text(encoding="utf-8", errors="replace")
    assert result.returncode == 0, text
    for check in (CHECK13, CHECK14):
        assert f"{check} PASS" in text.splitlines(), text
    return {"argv": command, "cwd": str(ROOT)}


def main():
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--built-root", type=Path, required=True)
    parser.add_argument("--ru-source", type=Path, required=True)
    parser.add_argument("--en-source", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)

    dotnet = args.dotnet.resolve()
    built_root = args.built_root.resolve()
    smoke_bin = build_smoke(dotnet, built_root, args.out)
    engine = built_root / "engine"
    receipt = {
        "checks": [CHECK13, CHECK14],
        "builtRoot": str(built_root),
        "engineVersion": (engine / "VERSION").read_text(encoding="ascii").strip(),
        "dotnet": {"path": str(dotnet), "sha256": sha256(dotnet)},
        "editions": {},
        "commands": [],
    }

    cases = (
        (
            "RU",
            args.ru_source,
            "cp1251",
            ("Title", "Название"),
            ("Objective", "Цель", "Цели"),
        ),
        ("EN", args.en_source, "cp949", ("Title",), ("Objective",)),
    )
    for edition, source, encoding, title_fields, objective_fields in cases:
        source = source.resolve(strict=True)
        content = args.out / edition / "game/Support/Content/pw"
        expected = expectations(source, encoding, title_fields, objective_fields)
        expectations_file = args.out / f"expectations-{edition}.json"
        expectations_file.write_text(
            json.dumps(expected, indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
        )

        command = convert(
            dotnet, built_root, source, content, args.out / f"convert-{edition}.log"
        )
        receipt["commands"].append(command)
        smoke_command = run_smoke(
            dotnet,
            built_root,
            smoke_bin,
            content,
            expectations_file,
            args.out / f"smoke-{edition}.log",
        )
        receipt["commands"].append(smoke_command)

        missions = (content / "missions/pw.yaml").read_text(encoding="utf-8")
        group = expected["missionsGroup"]
        assert missions.splitlines()[2] == f"{group}:", missions
        receipt["editions"][edition] = {
            "source": str(source),
            "sourceJw2_06Sha256": sha256(source / "Jw2_06.trc"),
            "missionsGroup": group,
            "titles": [m["title"] for m in expected["maps"]],
            "expectationsSha256": sha256(expectations_file),
            "missionsYamlSha256": sha256(content / "missions/pw.yaml"),
            "checks": [f"{CHECK13} PASS", f"{CHECK14} PASS"],
        }
        print(f"{edition}: {CHECK13} PASS, {CHECK14} PASS ({group})")

    (args.out / "receipt.json").write_text(
        json.dumps(receipt, indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
    )


if __name__ == "__main__":
    sys.exit(main())
