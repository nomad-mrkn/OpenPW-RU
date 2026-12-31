"""Compare generated campaign audio with the original selector and observed playback."""

import argparse
import hashlib
import json
import re
import struct
from collections import Counter
from pathlib import Path

from tools.check_campaign_locale import entry_bytes, read_trc
from tools.tests.BriefingAudio.run_candidate import RACES, SAMPLES

ENGINE_PIN = "c544bb8307000ad8d9c5e4ae5647cba2297ab933"
ARCHIVE_SHA256 = {
    "ru": "8c102e86e6c8611b4600207ee78b9a686f8302433546e9063799cd73f52d733b",
    "en": "57697f389d99953c30e3f431b72d94cc0f4e7fae0921f5d1e2c62218127e06b3",
}
STOCK_EXE_SHA256 = {
    "ru": "2541adf6e952a6c2a1c7397c856c7e7cff18e59e5ecfce07af8461bac17306cd",
    "en": "4c7fb83f7ca1ff7c90e8cf0b00e4034a47c59148d3d75febbf81d56e089162cc",
}
RACE_ARCHIVE_SHA256 = {
    "ru": "b7bc1f66e7336230c0590e3805099844a9e2ec71addf39c2d0bd5080a979f738",
    "en": "b4336abbd75af3d496e15cc012458fa420a21b31100fc6769bd6384be4749445",
}
ROLES = ("intro", "outro")
MISSIONS = {f"{race}-{act + 1:02}": (group, act) for group, race in enumerate(RACES) for act in range(12)}
ZERO_SLOT = bytes(417)


def identity(data):
    return {"bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}


def file_identity(path):
    with path.open("rb") as stream:
        return {"bytes": path.stat().st_size, "sha256": hashlib.file_digest(stream, "sha256").hexdigest()}


def selector(group, requested_act, scenario):
    active_act = struct.unpack_from("<i", scenario)[0]
    assert 0 <= active_act < 12, (group, requested_act, active_act)
    intro = 128 * active_act + 32 * group
    return active_act, intro, intro + 1


def source_track(archive, ordinal):
    data, offset, entries = archive
    member = entries[ordinal]
    assert member[3] == member[4], member
    raw = entry_bytes(data, offset, member)
    assert len(raw) == member[4], member
    prefix = 417 if raw.startswith(ZERO_SLOT) else 0
    return {
        "ordinal": ordinal,
        "name": member[1],
        "archive_offset": offset + member[2],
        "raw": identity(raw),
        "prefix_bytes": prefix,
        "payload": identity(raw[prefix:]),
    }


def mapping(edition, source, content, published):
    trc, music = (source / name for name in ("Jw2_06.trc", "Jw2_15.trc"))
    inventory = {"archive": file_identity(trc), "race_archive": file_identity(music)}
    assert inventory["archive"]["sha256"] == ARCHIVE_SHA256[edition]
    assert inventory["race_archive"]["sha256"] == RACE_ARCHIVE_SHA256[edition]
    archive = read_trc(trc)
    race_archive = read_trc(music)
    names = Counter(entry[1].upper() for entry in archive[2])
    rows = {}
    for mission, (group, act) in MISSIONS.items():
        race = RACES[group]
        scenario = archive[2][128 * act + 32 * group + 4]
        assert scenario[1] == "P_SCENA", scenario
        active, intro, outro = selector(group, act, entry_bytes(archive[0], archive[1], scenario))
        row = rows[mission] = {
            "race": race, "group": group, "requested_act": act, "active_act": active,
            "scenario_member": scenario[0],
            "race_music": source_track(race_archive, 13 + group),
            "candidate_intro_observation": None,
            "original_intro_observation": None,
        }
        config = (content / "maps" / mission / "map.yaml").read_text(encoding="utf-8")
        for role, ordinal, suffix in zip(ROLES, (intro, outro), ("S", "E"), strict=True):
            generated = Path("maps", mission, f"{role}.mp3")
            assert (
                f"\t{role}:\n\t\tTitle: {'Briefing' if role == 'intro' else 'Ending'}\n"
                "\t\tExtension: mp3\n\t\tHidden: true\n"
            ) in config, (mission, role)
            original = source_track(archive, ordinal)
            assert original["name"] == f"{race[0].upper()}{active + 1:02}_{suffix}.MP3", original
            assert names[original["name"]] == 1, original
            actual = file_identity(content / generated)
            assert actual == original["payload"], (mission, role, original, actual)
            row[role] = {"original": original, "candidate": {"path": generated.as_posix(), **actual}}
            if published is not None:
                before = file_identity(published / generated)
                named_ordinal = 128 * act + 32 * group + int(role == "outro")
                assert before == source_track(archive, named_ordinal)["payload"], (mission, role, before)
                row[role]["published"] = {"path": generated.as_posix(), **before}
    return {"edition": edition, **inventory, "missions": rows}


def check_playback(rows, playback_roots, game, expect_ending=False):
    binaries = {name: file_identity(game / name)["sha256"] for name in ("OpenRA.Mods.Pw.dll", "OpenRA.Game.dll")}
    laps = {}
    for root in playback_roots:
        for path in root.glob("*/playback.jsonl"):
            mission = path.parent.name
            assert mission in rows and mission not in laps, path
            command = json.loads(path.with_name("command.json").read_text(encoding="utf-8"))
            assert command["exit"] == 0 and command["inputs"]
            samples = [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines()]
            phases = ["briefing", "race", "ending"] if expect_ending else ["briefing", "race"]
            assert [sample["Phase"] for sample in samples] == phases, path
            briefing, race = samples[:2]
            row = rows[mission]
            for sample in samples:
                assert sample["Map"] == mission and sample["Faction"] == row["race"], sample
                assert sample["MusicSeekPosition"] > 0 and sample["PlaylistMatches"], sample
                assert sample["IntroKey"] == "intro"
                assert sample["RaceStartKey"] == f"{row['race']}-start"
                assert sample["ModSha256"] == binaries["OpenRA.Mods.Pw.dll"]
                assert sample["EngineSha256"] == binaries["OpenRA.Game.dll"]
            if "MusicKey" in briefing:
                assert briefing["MusicKey"] == briefing["RaceStartKey"] and briefing["VoiceSeekPosition"] > 0
                assert race["VoiceSeekPosition"] is None and race["MusicKey"] == race["Key"]
                if expect_ending:
                    assert samples[2]["VoiceSeekPosition"] > 0 and samples[2]["MusicKey"] != "outro"
            assert briefing["BriefingVisible"] and briefing["Hidden"] and briefing["Key"] == "intro"
            assert briefing["Filename"] == "intro.mp3"
            assert not race["BriefingVisible"] and race["Key"] == race["RaceStartKey"]
            assert race["Filename"] == f"{race['Key']}.mp3"
            assert track_identity(briefing) == generated_identity(row, "intro")
            assert track_identity(race) == row["race_music"]["raw"]
            laps[mission] = {"path": str(path), "report": file_identity(path), "race": race}
            if expect_ending:
                ending = samples[2]
                assert not ending["BriefingVisible"] and ending["Hidden"] and ending["Key"] == "outro"
                assert ending["Filename"] == "outro.mp3"
                assert track_identity(ending) == generated_identity(row, "outro")
                laps[mission]["ending"] = ending
            else:
                row["candidate_intro_observation"] = briefing
    return laps


def track_identity(sample):
    return {"sha256": sample["Sha256"], "bytes": sample["Bytes"]}


def generated_identity(row, role):
    return {key: row[role]["candidate"][key] for key in ("sha256", "bytes")}


def stock_playback(edition, root, rows, source, content):
    pairs = {}
    for mission in SAMPLES:
        row = rows[mission]
        path = root / f"stock-{row['race']}-{edition}.json"
        trace = json.loads(path.read_text(encoding="utf-8"))
        assert trace["race"] == row["race"] and trace["group"] == row["group"]
        assert trace["executable"]["sha256"] == STOCK_EXE_SHA256[edition]
        assert trace["archive"]["sha256"] == ARCHIVE_SHA256[edition]
        assert trace["race_music_archive"]["sha256"] == RACE_ARCHIVE_SHA256[edition]
        assert trace["stop"]["exit"] == 0 and not any(e["type"] == "error" for e in trace["events"])
        assert trace["inputs"] and all(item["method"] == "PostMessageW" for item in trace["inputs"])
        events = [e["payload"] for e in trace["events"] if e["type"] == "send"]
        opened = next(i for i, e in enumerate(events) if e["event"] == "briefing-open")
        closed = next(i for i, e in enumerate(events) if e["event"] == "briefing-close")
        assert events[opened]["group"] == row["group"] and events[opened]["act"] == row["active_act"]
        assert events[opened]["tick"] == 0 and opened < closed
        original = row["intro"]["original"]
        ordinary = row["race_music"]

        def stream(event, archive, member):
            return (event["archive"].upper() == archive and event["member"] == member["ordinal"]
                    and int(re.search(r",(\d+)\.mp3$", event["milesPath"])[1]) == member["raw"]["bytes"])

        start = next(i for i, e in enumerate(events[:opened])
                     if e["event"] == "stream-start" and stream(e, "JW2_06.TRC", original))
        assert any(e["event"] == "stream-close" and stream(e, "JW2_06.TRC", original)
                   and e["stream"] == events[start]["stream"] for e in events[opened:closed])
        music = next(i for i, e in enumerate(events[:start])
                     if e["event"] == "stream-start" and stream(e, "JW2_15.TRC", ordinary))
        assert not any(e["event"] == "stream-close" and e["stream"] == events[music]["stream"]
                       for e in events[music + 1:closed])
        row["original_intro_observation"] = events[start]
        generated = track_identity(row["candidate_intro_observation"])
        with (source / "Jw2_06.trc").open("rb") as archive:
            archive.seek(original["archive_offset"])
            raw = archive.read(original["raw"]["bytes"])
        payload = raw[original["prefix_bytes"]:]
        candidate = (content / row["intro"]["candidate"]["path"]).read_bytes()
        assert identity(raw) == original["raw"] and identity(payload) == original["payload"]
        assert identity(candidate) == generated
        pairs[mission] = {
            "stock_report": {"path": str(path), **file_identity(path)},
            "candidate": generated,
            "stock_raw": original["raw"],
            "stock_payload": original["payload"],
            "raw_identical": candidate == raw,
            "payload_identical": candidate == payload,
        }
    return pairs


def paired_pass(rows, pairs):
    return (set(rows) == set(MISSIONS) and set(pairs) == set(SAMPLES)
            and all(row["candidate_intro_observation"] is not None for row in rows.values())
            and all(pair["raw_identical"] and pair["payload_identical"] for pair in pairs.values()))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--edition", choices=ARCHIVE_SHA256, required=True)
    for name in ("source", "content", "game", "output"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    parser.add_argument("--playback", type=Path, action="append", required=True)
    parser.add_argument("--published", type=Path)
    parser.add_argument("--stock", type=Path)
    parser.add_argument("--ending-playback", type=Path)
    args = parser.parse_args()
    version = (args.game / "VERSION").read_text(encoding="ascii").strip()
    assert version.startswith(ENGINE_PIN + "-"), version
    audit = mapping(args.edition, args.source, args.content, args.published)
    rows = audit["missions"]
    audit["engine_version"] = version
    audit["playback"] = check_playback(rows, args.playback, args.game)
    assert set(SAMPLES + ("elf-09",)) <= audit["playback"].keys()
    if args.ending_playback:
        audit["ending_fixture"] = check_playback(rows, [args.ending_playback], args.game, expect_ending=True)
        assert "elf-09" in audit["ending_fixture"]
    audit["paired"] = stock_playback(args.edition, args.stock, rows, args.source, args.content) if args.stock else {}
    audit["paired_pass"] = paired_pass(rows, audit["paired"])
    args.output.write_text(json.dumps(audit, indent=2) + "\n", encoding="utf-8")
    print(f"OPW42_BRIEFING_AUDIO_CANDIDATE PASS ({args.edition}, {len(rows)} audited, {len(audit['playback'])} played)")
    if audit["paired_pass"]:
        print(f"Pairing edition = {args.edition}, original archive spans identical")
        print("OPW42_BRIEFING_AUDIO_PAIRED PASS")
    elif args.stock:
        if set(audit["playback"]) != set(MISSIONS):
            raise SystemExit("OPW42_BRIEFING_AUDIO_PAIRED BLOCKED: candidate playback coverage is incomplete")
        raise SystemExit("OPW42_BRIEFING_AUDIO_PAIRED BLOCKED: original archive spans differ")


if __name__ == "__main__":
    main()
