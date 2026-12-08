"""Audit every build-palette tooltip of the four races under the real RU/EN
catalog mounts.

The mount order is read from the mod's included manifests (``mod.yaml`` ->
``Include:``), so the check resolves the same base ``pw|fluent`` catalogs and the
``pw-ui`` locale overlay that the engine's ``PwFileSystemLoader`` mounts. A
building tooltip is a fallback when its winning definition still comes from a
base (English) ``pw|`` catalog instead of the ``pw-ui`` Russian overlay.

Run:
    python -B -m pytest -q -s -p no:cacheprovider \
        tools/tests/BuildingTooltips/test_building_tooltips_focused.py
"""

import re
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parents[3]
MOD = ROOT / "mods/pw"
RACES = ("primitive", "tyrano", "demon", "elf")
PASS = "OPW41_RU_BUILDING_TOOLTIPS_FOCUSED PASS"


def included_manifests():
    text = (MOD / "mod.yaml").read_text(encoding="utf-8")
    return re.findall(r"^Include:\s*(\S+)\s*$", text, re.MULTILINE)


def fluent_registrations():
    """The FluentMessages entries of the included manifests, in mount order."""
    registrations = []
    for name in included_manifests():
        lines = (MOD / name).read_text(encoding="utf-8").splitlines()
        inside = False
        for line in lines:
            if re.match(r"^FluentMessages:\s*$", line):
                inside = True
                continue
            if inside:
                entry = re.match(r"^\t(\S+)\s*$", line)
                if entry:
                    registrations.append(entry.group(1))
                    continue
                if line and not line.startswith("\t"):
                    inside = False
    return registrations


def package_path(package, locale):
    if package == "pw":
        return MOD
    if package == "pw-ui":
        return MOD / "fluent" / locale
    return None


def read_catalog(path):
    """Parse the simple messages used here: values and ``.attribute`` fields."""
    messages = {}
    current = None
    for line in path.read_text(encoding="utf-8").splitlines():
        message = re.match(r"^([A-Za-z][\w-]*)\s*=\s*(.*)$", line)
        if message:
            current = message.group(1)
            messages[current] = {"": message.group(2).strip()}
            continue
        attribute = re.match(r"^\s+\.([\w-]+)\s*=\s*(.*)$", line)
        if attribute and current is not None:
            messages[current][attribute.group(1)] = attribute.group(2).strip()
            continue
        if line.startswith((" ", "\t")) and current is not None and line.strip() and not line.strip().startswith("#"):
            # Continuation of a multi-line value; descriptions are single-line.
            continue
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        current = None
    return messages


def mounted_messages(locale):
    resolved = {}
    sources = {}
    for registration in fluent_registrations():
        package, _, relative = registration.partition("|")
        base = package_path(package, locale)
        if base is None:
            continue
        path = base / relative
        if not path.is_file():
            continue
        for message, fields in read_catalog(path).items():
            for field, value in fields.items():
                key = message if field == "" else f"{message}.{field}"
                resolved[key] = value
                sources[key] = package
    return resolved, sources


def buildings():
    found = []
    for race in RACES:
        path = MOD / f"rules/{race}/buildings.yaml"
        actor = None
        for line in path.read_text(encoding="utf-8").splitlines():
            top = re.match(r"^([A-Za-z0-9_-]+):\s*$", line)
            if top:
                actor = top.group(1)
                continue
            described = re.search(r"^\s+Description:\s*(\S+)\s*$", line)
            if described and actor:
                found.append((race, actor, described.group(1)))
                actor = None
    return found


def test_all_building_tooltips_are_russian():
    english, _ = mounted_messages("en")
    russian, sources = mounted_messages("ru")
    rows = buildings()

    assert {race for race, _, _ in rows} == set(RACES)
    assert len(rows) == 39, f"expected 39 building entries, found {len(rows)}"

    fallbacks = []
    for race, actor, description in rows:
        name_key = f"actor-{actor}.name"
        for key in (name_key, description):
            assert key in english, f"{actor}: {key} missing from the English base"
            assert key in russian, f"{actor}: {key} missing from the RU mount"
            if sources[key] != "pw-ui":
                fallbacks.append((race, actor, key, russian[key]))

        assert russian[name_key] != english[name_key], f"{actor}: name still English"
        assert russian[description] != english[description], f"{actor}: description still English"
        print(f"{race:9} {actor:28} name={russian[name_key]} | desc={russian[description]}")

    if fallbacks:
        lines = "\n".join(f"  {race} {actor}: {key} = {value}" for race, actor, key, value in fallbacks)
        pytest.fail("English fallback through a base pw| catalog:\n" + lines)

    print(PASS)
