"""Offline audio export and routing parity checks (stdlib + pytest).

Static checks always run on tracked mod data and converter sources. Archive-backed
checks run when converted Content/pw directories and original installation folders
are supplied via environment variables:
  OPENPW_AUDIO_CONTENT_EN, OPENPW_AUDIO_CONTENT_RU  (converted Content/pw directories)
  OPW29_EN_SOURCE, OPW29_RU_SOURCE                  (folders holding Jw2_*.trc)

Retail Pw.exe evidence (installed EN Pw.exe sha256 11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5
== EN CD JW2_13 PW.EXE; RU 15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8 == RU CD JW2_13 PW.EXE):
- JW2_05 slots 0..32 are preloaded into sample bank slots 0..32 at 0x462907 (loop bound 0x21 = 33).
  Direct branch sites to 0x462306 / 0x462366 play {0,1,2,4,5,6,7,9..16,18,20..28,29..32}; no site plays {3,8,17,19}.
- .chr sound bank bases live in table 0x7fd720 + 36*type + 4*group (store at 0x4033db). Groups 3 (0x7fd72c) and
  6 (0x7fd738) have zero references in .text, so group 3 and group 6 WAVs are never played.
- .wpn sounds: loader 0x413cf1..0x413cfd stores only WAV #0 handle in 0xe79a40[i] and discards WAV #1+ handles.
  0xe79a40 is read only at 0x477bad in launch helper 0x477b9b, which plays base + record[0x834] (soff is 0 for every
  sounding .wpn record and -1 otherwise). All 50 launch table slots (0x477bc4) reach 0x477b9b. .wpn fields in
  [0x800, 0xadc) referenced in .text are only 0x830 (count, loader), 0x834 (launch soff), 0xabc/0xac0 (non-sound).
  Therefore .wpn WAV #1+ is never played, including on impact.
"""

import hashlib
import json
import os
import re
import struct
import sys
import zlib
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))

from tools.check_campaign_locale import entry_bytes, read_trc

ARCHIVE_PINS = {
    "en": {
        "Jw2_05.trc": "e9fee8edaaea1629cba39b0fd0e887e50a4862470f34c39381549f4485606adf",
        "Jw2_06.trc": "57697f389d99953c30e3f431b72d94cc0f4e7fae0921f5d1e2c62218127e06b3",
        "Jw2_09.trc": "d413b301b1c842ad3c248d038a6ce740a6c12642413cb3f0a5ddd2ad4ba0ee05",
        "Jw2_11.trc": None,
        "Jw2_12.trc": None,
        "Jw2_15.trc": "b4336abbd75af3d496e15cc012458fa420a21b31100fc6769bd6384be4749445",
    },
    "ru": {
        "Jw2_05.trc": "709b62bc931d78ceae6acf9d3be7e1bb3e0d5a3a95499c966061c64f352c6bb3",
        "Jw2_06.trc": "8c102e86e6c8611b4600207ee78b9a686f8302433546e9063799cd73f52d733b",
        "Jw2_09.trc": "0d808f18f620fcc8a17eacc77bb5984e86084cd21af0c1d7ab74d88a6fc5fd90",
        "Jw2_11.trc": None,
        "Jw2_12.trc": None,
        "Jw2_15.trc": "b7bc1f66e7336230c0590e3805099844a9e2ec71addf39c2d0bd5080a979f738",
    },
}

MUSIC_NAMES = [
    "title", "primitive-1", "primitive-2", "victory", "elf-1", "elf-2", "track-06", "tyrano-1", "tyrano-2",
    "track-09", "demon-1", "demon-2", "track-12", "primitive-start", "elf-start", "tyrano-start",
    "demon-start", "defeat", "track-18",
]

SPELL_NAMES = [
    "fall-out", "thunder-bolt", "shield", "mass-temper", "teleport", "jump-portal", "drop-stone", "vanishing",
    "fake", "meteo", "resurrect", "stone-curse", "suicide", "noxious-gas", "quake", "rise-death",
    "berry-fly", "elf-build", "cure", "egg-mine", "mana-fill", "morale", "bline", "level-up",
]

RACE_PREFIX = {"P": "primitive", "E": "elf", "D": "demon", "T": "tyrano"}
MISSION_FOLDERS = [
    (f"{letter}{i:02d}", f"{race}-{i:02d}")
    for letter, race in (("P", "primitive"), ("E", "elf"), ("D", "demon"), ("T", "tyrano"))
    for i in range(1, 13)
]

ORIGINAL_PLAYED_JW205 = frozenset(
    {0, 1, 2, 4, 5, 6, 7} | set(range(9, 17)) | {18} | set(range(20, 33))
)


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def slug(text):
    return re.sub(r"[^a-z0-9]+", "-", text.lower()).strip("-")


def edition_paths(locale):
    content_var = f"OPENPW_AUDIO_CONTENT_{locale.upper()}"
    source_var = f"OPW29_{locale.upper()}_SOURCE"
    if content_var not in os.environ or source_var not in os.environ:
        pytest.skip(f"Set {content_var} and {source_var} for converted/original archive checks")
    return Path(os.environ[content_var]), Path(os.environ[source_var])


def load_members(locale, name):
    source_var = f"OPW29_{locale.upper()}_SOURCE"
    if source_var not in os.environ:
        return None, None
    source = Path(os.environ[source_var])
    path = source / name
    raw = path.read_bytes()
    pin = ARCHIVE_PINS[locale][name]
    if pin is not None:
        assert sha256(raw) == pin, f"{path} sha256 mismatch"
    data, data_offset, entries = read_trc(path)
    return entries, [entry_bytes(data, data_offset, m) for m in entries]


def normalize_narration(data, name):
    # Mirror Campaign.cs NarrationFrameSize / NormalizeNarration exactly.
    br1 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320]
    br2 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160]
    srn = [44100, 48000, 32000]

    def frame_size(buf):
        if len(buf) < 4 or buf[0] != 0xFF or buf[1] not in (0xFB, 0xF3):
            return 0
        br = buf[2] >> 4
        sr = (buf[2] >> 2) & 3
        if br == 0 or br == 15 or sr == 3 or (buf[3] & 3) == 2:
            return 0
        rates = br2 if buf[1] == 0xF3 else br1
        size = 144000 * rates[br] // srn[sr] + ((buf[2] >> 1) & 1)
        return size if size <= len(buf) else 0

    prefix_size = 417
    offset = prefix_size if len(data) >= prefix_size and all(b == 0 for b in data[:prefix_size]) else 0
    mp3 = data[offset:]
    first = frame_size(mp3)
    assert first > 0, f"campaign: {name} has no valid MP3 frame at the expected boundary"
    if offset != 0:
        assert mp3[1] == 0xFB and frame_size(mp3[first:]) > 0, name
    return bytes(mp3)


def read_sound_trim(wav):
    # Mirror ChrFile.ReadSound chunk-boundary zero-fill trim.
    if len(wav) < 12 or wav[8:12] != b"WAVE":
        return bytes(wav)
    at = 12
    has_data = False
    while at < len(wav):
        rem = wav[at:]
        if has_data and all(b == 0 for b in rem):
            out = bytearray(wav[:at])
            struct.pack_into("<I", out, 4, len(out) - 8)
            return bytes(out)
        if len(rem) < 8:
            break
        size = struct.unpack_from("<I", rem, 4)[0]
        if size > len(rem) - 8:
            break
        has_data = has_data or rem[:4] == b"data"
        at += 8 + size + (size & 1)
    return bytes(wav)


def parse_voices_yaml(path):
    sets = {}
    current = None
    in_voices = False
    for raw in path.read_text(encoding="utf-8").splitlines():
        line = raw.rstrip("\r")
        if not line.strip() or line.lstrip("\t ").startswith("#"):
            continue
        if not line.startswith("\t") and line.endswith(":"):
            current = line[:-1]
            sets[current] = {"DefaultVariant": None, "Voices": {}}
            in_voices = False
        elif line.startswith("\t") and not line.startswith("\t\t"):
            key = line.strip()
            if key == "Voices:":
                in_voices = True
            elif current and key.startswith("DefaultVariant:"):
                sets[current]["DefaultVariant"] = key.split(":", 1)[1].strip()
                in_voices = False
        elif line.startswith("\t\t") and in_voices and current:
            k, v = line.strip().split(":", 1)
            sets[current]["Voices"][k] = [x.strip() for x in v.strip().split(",") if x.strip()]
    return sets


# ---------------------------------------------------------------------------
# Static tracked-data routing tests (always run, no external inputs)
# ---------------------------------------------------------------------------

def test_wpn_wav1_never_bound_on_impact():
    offenders = []
    for path in (ROOT / "mods" / "pw").rglob("*.yaml"):
        text = path.read_text(encoding="utf-8")
        for lineno, line in enumerate(text.splitlines(), 1):
            s = line.strip()
            if s.startswith("ImpactSounds:"):
                vals = [v.strip() for v in s.split(":", 1)[1].split(",") if v.strip()]
                for v in vals:
                    # .wpn slot n WAV files are named weapon-<slug>-<index>.wav; index 0 is the only original-played WAV
                    if re.fullmatch(r"weapon-[a-z0-9-]+-[1-9]\d*\.wav", v):
                        offenders.append(f"{path.relative_to(ROOT)}:{lineno}: {s}")
    assert not offenders, f"Never-played .wpn WAV #1+ bound on impact: {offenders}"


def test_chr_voice_groups_and_live_call_sites():
    units_cs = (ROOT / "OpenRA.Mods.Pw/AssetInstaller/Units.cs").read_text(encoding="utf-8")
    block = units_cs.split("static readonly (int Group, string Voice)[] VoiceGroups =", 1)[1].split("};", 1)[0]
    groups = re.findall(r"\((\d+), \"(\w+)\"\)", block)
    assert groups == [
        ("0", "Select"), ("1", "Action"), ("2", "Attack"), ("4", "Die"),
        ("5", "Work"), ("7", "Trained"), ("8", "Built"),
    ], groups

    defaults = (ROOT / "mods/pw/rules/defaults.yaml").read_text(encoding="utf-8")
    assert "DeathSounds:\n\t\tVoice: Die" in defaults
    assert "PwAttackVoice:" in defaults

    checks = [
        ("Activities/GatherBerries.cs", '"Work"'),
        ("Traits/Sound/PwEventAnnouncements.cs", '"Trained"'),
        ("Traits/Sound/PwEventAnnouncements.cs", '"Built"'),
        ("Activities/ConstructBuilding.cs", "Info.ConstructionSound"),
    ]
    for rel, needle in checks:
        assert needle in (ROOT / "OpenRA.Mods.Pw" / rel).read_text(encoding="utf-8"), (rel, needle)

    # PwAttackVoice wired in ^Unit defaults; TrainingCompleted / ConstructionCompleted invoked from game traits.
    assert "TrainingCompleted(other)" in (ROOT / "OpenRA.Mods.Pw/Traits/Population.cs").read_text(encoding="utf-8")
    assert "ConstructionCompleted(worker)" in (ROOT / "OpenRA.Mods.Pw/Traits/Buildings/UnderConstruction.cs").read_text(encoding="utf-8")


def test_music_track_ids_and_playlist_visibility():
    music_cs = (ROOT / "OpenRA.Mods.Pw/AssetInstaller/Music.cs").read_text(encoding="utf-8")
    arr = music_cs.split("static readonly string[] Names =", 1)[1].split("};", 1)[0]
    names = re.findall(r'"([a-z0-9-]+)"', arr)
    assert names == MUSIC_NAMES, names

    music_yaml = (ROOT / "mods/pw/music/pw.yaml").read_text(encoding="utf-8")
    tracks = {}
    current = None
    for line in music_yaml.splitlines():
        if not line.strip() or line.lstrip("\t ").startswith("#"):
            continue
        if not line.startswith("\t"):
            current = line.rstrip(":")
            tracks[current] = {}
        elif current is not None and ":" in line:
            k, v = line.strip().split(":", 1)
            tracks[current][k] = v.strip()
    assert set(tracks) == set(MUSIC_NAMES) and len(tracks) == 19
    for t in tracks.values():
        assert t.get("Extension") == "mp3"
    visible = sorted(k for k, v in tracks.items() if "Hidden" not in v)
    assert visible == sorted([
        "primitive-1", "primitive-2", "elf-1", "elf-2", "tyrano-1", "tyrano-2", "demon-1", "demon-2", "track-18",
    ])

    world = (ROOT / "mods/pw/rules/world.yaml").read_text(encoding="utf-8")
    pw_race = world.split("\tPwRaceMusic:\n", 1)[1].split("\n\tColorPickerManager:", 1)[0]
    def sub_block(label):
        out = {}
        inside = False
        for line in pw_race.splitlines():
            if line == f"\t\t{label}:":
                inside = True
                continue
            if inside:
                if not line.startswith("\t\t\t"):
                    break
                k, v = line.strip().split(":", 1)
                out[k] = [x.strip() for x in v.split(",") if x.strip()]
        return out

    assert sub_block("Start") == {
        "primitive": ["primitive-start"], "elf": ["elf-start"], "tyrano": ["tyrano-start"], "demon": ["demon-start"],
    }
    assert sub_block("Battle") == {
        "primitive": ["primitive-1", "primitive-2"], "elf": ["elf-1", "elf-2"],
        "tyrano": ["tyrano-1", "tyrano-2"], "demon": ["demon-1", "demon-2"],
    }
    # Pw.exe 0x412344 / 0x4123a9: score screen victory plays JW2_15 entry 4*race+3 (3, 7, 11, 15).
    assert sub_block("Victory") == {
        "primitive": ["victory"], "elf": ["tyrano-1"], "tyrano": ["demon-2"], "demon": ["tyrano-start"],
    }
    assert "DefeatMusic: defeat" in world
    shellmap = (ROOT / "mods/pw/maps/shellmap/map.yaml").read_text(encoding="utf-8")
    assert "BackgroundMusic: title" in shellmap


def test_spell_sound_bindings_match_spells():
    # Each sounding JW2_11 spell's sound file is bound on the right trait (verified against exported sounds separately).
    spell_files = set()
    for path in list((ROOT / "mods/pw/rules").rglob("*.yaml")) + [ROOT / "OpenRA.Mods.Pw/Traits/Chief.cs", ROOT / "OpenRA.Mods.Pw/Traits/PwLevels.cs"]:
        spell_files.update(re.findall(r"spell-[a-z-]+-0\.wav", path.read_text(encoding="utf-8")))
    expected = {f"spell-{SPELL_NAMES[i]}-0.wav" for i in (0, 1, 4, 5, 6, 8, 9, 10, 11, 12, 13, 14, 15, 18, 23)}
    assert spell_files == expected, sorted(spell_files ^ expected)


# ---------------------------------------------------------------------------
# Archive + converted-content backed tests
# ---------------------------------------------------------------------------

@pytest.mark.parametrize("locale", ["en", "ru"])
def test_jw205_jw15_jw06_exact_and_decodable(locale):
    content, source = edition_paths(locale)
    entries5, data5 = load_members(locale, "Jw2_05.trc")
    assert len(data5) == 33
    for slot, raw in enumerate(data5):
        assert raw[:4] == b"RIFF"
        exported = content / "sounds" / f"ui-{slot:02d}.wav"
        assert exported.is_file(), exported
        assert exported.read_bytes() == raw, f"{locale} ui-{slot:02d} differs from Jw2_05 slot {slot}"
    for race_idx, race in enumerate(("primitive", "elf", "tyrano", "demon")):
        for n in (1, 2):
            slot = 9 + 2 * race_idx + (n - 1)
            alias = content / "sounds" / f"{race}-under-attack-{n}.wav"
            assert alias.is_file()
            assert alias.read_bytes() == data5[slot]
            assert (content / "sounds" / f"ui-{slot:02d}.wav").read_bytes() == data5[slot]

    # RU localized under-attack WAVs must differ from EN on 9..16 in original data; verify with sibling content if given.
    sibling_var = "OPENPW_AUDIO_CONTENT_RU" if locale == "en" else "OPENPW_AUDIO_CONTENT_EN"
    sibling_source_var = "OPW29_RU_SOURCE" if locale == "en" else "OPW29_EN_SOURCE"
    if sibling_var in os.environ and sibling_source_var in os.environ:
        sib_entries, sib_data5 = load_members("ru" if locale == "en" else "en", "Jw2_05.trc")
        diff_slots = [i for i in range(33) if data5[i] != sib_data5[i]]
        assert diff_slots == [9, 10, 11, 12, 13, 14, 15, 16], diff_slots

    entries15, data15 = load_members(locale, "Jw2_15.trc")
    assert len(data15) == 19
    for idx, name in enumerate(MUSIC_NAMES):
        exported = content / "music" / f"{name}.mp3"
        assert exported.is_file()
        assert exported.read_bytes() == data15[idx], (locale, name)

    entries6, data6 = load_members(locale, "Jw2_06.trc")
    by_upper = {}
    for m, p in zip(entries6, data6):
        by_upper.setdefault(m[1].upper(), []).append((m, p))

    # Scenario grouping like Campaign.Scenarios()
    scenarios = {}
    current = None
    for m in entries6:
        nm = m[1].upper()
        if re.match(r"^[A-Z]\d\d_S\.MP3$", nm):
            current = nm[:3]
            scenarios[current] = []
        if current is not None:
            scenarios[current].append(m)

    act_values_for_active = {}
    for prefix, mfolder in MISSION_FOLDERS:
        group_entries = scenarios[prefix]
        scen_entries = [m for m in group_entries if m[1].upper() == "P_SCENA"]
        assert len(scen_entries) == 1, (prefix, len(scen_entries))
        # Independent fixed-stride cross-check: P_SCENA ordinal is 128*req_act + 32*group + 4.
        group_idx = {"P": 0, "E": 1, "T": 2, "D": 3}[prefix[0]]
        req_act = int(prefix[1:]) - 1
        fixed_scen_ordinal = 128 * req_act + 32 * group_idx + 4
        assert entries6[fixed_scen_ordinal][1].upper() == "P_SCENA", (prefix, fixed_scen_ordinal)
        assert entries6[fixed_scen_ordinal][0] == scen_entries[0][0], (prefix, "P_SCENA ordinal mismatch")
        scen = next(p for m, p in zip(entries6, data6) if m[0] == scen_entries[0][0])
        act = struct.unpack_from("<i", scen, 0)[0]
        assert 0 <= act < 12
        active_prefix = f"{prefix[0]}{act + 1:02d}"
        act_values_for_active.setdefault(prefix[0], set()).add(act)

        for role, suffix in (("intro", "S"), ("outro", "E")):
            mp3_name = f"{active_prefix}_{suffix}.MP3"
            matches = by_upper[mp3_name.upper()]
            assert len(matches) == 1, (mp3_name, len(matches))
            orig_norm = normalize_narration(matches[0][1], mp3_name)
            exported = content / "maps" / mfolder / f"{role}.mp3"
            assert exported.is_file()
            assert exported.read_bytes() == orig_norm, (locale, mfolder, role)
            config = (content / "maps" / mfolder / "map.yaml").read_text(encoding="utf-8")
            assert (
                f"\t{role}:\n\t\tTitle: {'Briefing' if role == 'intro' else 'Ending'}\n"
                "\t\tExtension: mp3\n\t\tHidden: true\n"
            ) in config

    # Elf IX redirects to XII; no scenario has active act 8 for Elf, so E09_S/E09_E are never selected by Pw.exe.
    assert act_values_for_active["E"] == {0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 11}, act_values_for_active["E"]

    # Manifest + engine audio decode gate receipt: every audio file on disk decoded, none failed, hashes match.
    manifest_bytes = (content / "install-manifest.txt").read_bytes()
    manifest_lines = [l for l in manifest_bytes.decode("utf-8").splitlines() if l and not l.startswith("#")]
    audio_manifest = sorted(l for l in manifest_lines if l.lower().endswith((".wav", ".mp3")))
    receipt = json.loads((content / "audio-decode-receipt.json").read_text(encoding="utf-8"))
    assert receipt["manifestSha256"] == sha256(manifest_bytes)
    assert receipt["inventoryFiles"] == len(manifest_lines)
    assert receipt["audioFiles"] == len(audio_manifest)
    assert receipt["failed"] == 0 and receipt["passed"] == len(audio_manifest)
    receipt_by_path = {f["path"]: f for f in receipt["files"]}
    assert set(receipt_by_path) == set(audio_manifest)
    for rel in audio_manifest:
        f = content / rel
        assert f.is_file(), rel
        entry = receipt_by_path[rel]
        assert entry["error"] is None and entry["pcmBytes"] > 0, entry
        assert sha256(f.read_bytes()) == entry["sha256"], rel

    # 115 MP3s: 96 map narrations + 19 music.
    mp3s = [l for l in audio_manifest if l.endswith(".mp3")]
    assert len(mp3s) == 115, len(mp3s)


@pytest.mark.parametrize("locale", ["en", "ru"])
def test_chr_and_effect_wav_export_closed_set(locale):
    content, _ = edition_paths(locale)
    voices = parse_voices_yaml(ROOT / "mods/pw/voices/units.yaml")
    assert len(voices) == 111

    # Parse .chr and align voice-set emitters in exact generator order with voices/units.yaml keys.
    entries9, data9 = load_members(locale, "Jw2_09.trc")
    emitters = []
    voice_groups = (0, 1, 2, 4, 5, 7, 8)
    vnames = {0: "select", 1: "action", 2: "attack", 4: "die", 5: "work", 7: "trained", 8: "built"}
    for m, p in zip(entries9, data9):
        if len(p) < 0x24BC + 0x400:
            continue
        fcounts = [struct.unpack_from("<i", p, 0x2214 + 4 * g)[0] for g in range(14)]
        if all(c == 0 for c in fcounts):
            continue
        at = 0x24BC + 0x400
        for g in range(14):
            for _ in range(max(0, fcounts[g])):
                sz = struct.unpack_from("<i", p, at + 24)[0]
                at += 32 + sz
        sounds = []
        for g in range(9):
            cnt = struct.unpack_from("<i", p, 0x2424 + 4 * g)[0]
            grp = []
            for _ in range(max(0, cnt)):
                wsz = struct.unpack_from("<i", p, at + 4)[0] + 8
                assert p[at:at + 4] == b"RIFF", (m[0], g, at)
                grp.append(p[at:at + wsz])
                at += wsz
            sounds.append(grp)
        assert at == len(p), (m[0], "trailing bytes after 9 sound groups")
        bfields = [struct.unpack_from("<i", p, off)[0] for off in (0x2448, 0x244C, 0x2454, 0x2458)]
        has_vg = any(sounds[g] for g in voice_groups)
        emits = has_vg or any(x >= 0 for x in bfields)
        if emits:
            emitters.append((m[0], sounds, bfields, has_vg))

    assert len(emitters) == len(voices) == 111
    referenced_unit_wavs = set()
    checked_wavs = 0
    voice_pool_count = 0
    for (slot, sounds, bfields, has_vg), image_key in zip(emitters, voices.keys()):
        vset = voices[image_key]
        assert vset["DefaultVariant"] == ".wav"
        if has_vg:
            expected_yaml = {}
            for g in voice_groups:
                if sounds[g]:
                    expected_yaml_name = {"select": "Select", "action": "Action", "attack": "Attack", "die": "Die", "work": "Work", "trained": "Trained", "built": "Built"}[vnames[g]]
                    expected_yaml[expected_yaml_name] = [
                        f"{image_key}-{vnames[g]}-{n}" for n in range(len(sounds[g]))
                    ]
                    for n, raw_wav in enumerate(sounds[g]):
                        fname = f"{image_key}-{vnames[g]}-{n}"
                        referenced_unit_wavs.add(fname)
                        f = content / "sounds" / f"{fname}.wav"
                        assert f.is_file(), f
                        assert f.read_bytes() == read_sound_trim(raw_wav), f"{locale} {fname} PCM/bytes mismatch"
                        checked_wavs += 1
            assert vset["Voices"] == expected_yaml, (locale, image_key, vset["Voices"].keys(), expected_yaml.keys())
        else:
            # Building-only global ui sounds: filenames in Voices must be ui-<nn>.
            for phrase, files in vset["Voices"].items():
                for fn in files:
                    assert fn.startswith("ui-"), (image_key, phrase, fn)
                    referenced_unit_wavs.add(fn)  # shared ui file; checked via ui-XX above
            ui_only_count = sum(len(v) for v in vset["Voices"].values())
            assert ui_only_count >= 1

    assert checked_wavs == 515, checked_wavs

    # Effects .wpn and .maz: Effects.ReadRecord raw slices.
    entries12, data12 = load_members(locale, "Jw2_12.trc")
    wpn_wavs = {}
    for m, p in zip(entries12, data12):
        if len(p) < 0xADC:
            continue
        name = p[0x108:0x108 + 64].split(b"\0")[0].decode("cp949", errors="replace")
        image = "weapon-" + slug(name)
        fc = struct.unpack_from("<i", p, 0x200)[0]
        at = 0xADC + (0x400 if fc > 0 else 0)
        for _ in range(max(0, fc)):
            sz = struct.unpack_from("<i", p, at + 24)[0]
            at += 32 + sz
        scount = struct.unpack_from("<i", p, 0x830)[0]
        for s in range(max(0, scount)):
            sz = struct.unpack_from("<i", p, at + 4)[0] + 8
            fn = f"{image}-{s}"
            assert fn not in wpn_wavs, f"slug collision {fn}"
            wpn_wavs[fn] = p[at:at + sz]
            at += sz
    assert len(wpn_wavs) == 45

    entries11, data11 = load_members(locale, "Jw2_11.trc")
    spell_wavs = {}
    for m, p in zip(entries11, data11):
        if len(p) < 0xADC:
            continue
        sid = struct.unpack_from("<i", p, 0x148)[0]
        fc = struct.unpack_from("<i", p, 0x200)[0]
        at = 0xADC + (0x400 if fc > 0 else 0)
        for _ in range(max(0, fc)):
            sz = struct.unpack_from("<i", p, at + 24)[0]
            at += 32 + sz
        scount = struct.unpack_from("<i", p, 0x830)[0]
        for s in range(max(0, scount)):
            sz = struct.unpack_from("<i", p, at + 4)[0] + 8
            fn = f"spell-{SPELL_NAMES[sid]}-{s}"
            assert fn not in spell_wavs
            spell_wavs[fn] = p[at:at + sz]
            at += sz
    assert len(spell_wavs) == 15

    for fn, raw in wpn_wavs.items():
        assert (content / "sounds" / f"{fn}.wav").read_bytes() == raw, fn
    for fn, raw in spell_wavs.items():
        assert (content / "sounds" / f"{fn}.wav").read_bytes() == raw, fn

    # Closed set of sounds/*.wav in converted content: exactly 33 ui + 8 under-attack aliases + 515 .chr + 45 wpn + 15 maz.
    all_stems = {p.stem for p in (content / "sounds").glob("*.wav")}
    expected_stems = (
        {f"ui-{i:02d}" for i in range(33)}
        | {f"{r}-under-attack-{n}" for r in ("primitive", "elf", "tyrano", "demon") for n in (1, 2)}
        | {fn for fn in referenced_unit_wavs if not fn.startswith("ui-")}
        | set(wpn_wavs)
        | set(spell_wavs)
    )
    assert len(expected_stems) == 616, len(expected_stems)
    assert all_stems == expected_stems, sorted(all_stems ^ expected_stems)
