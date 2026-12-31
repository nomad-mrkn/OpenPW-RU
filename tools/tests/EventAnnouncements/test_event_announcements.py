import hashlib
import json
import os
import re
import struct
import zlib
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parents[3]
RACES = ("primitive", "elf", "tyrano", "demon")
BUILDERS = {
    0: (
        "primitive-buildman",
        "c95731296e7eea4e5d1aa1458937d48c3abe5899befe891c9c61b6b0452ec166",
    ),
    16: (
        "elf-wizard",
        "098df8e1a1a41bd151808c65b4b92579fe1b1b2403fb88e85f1f079ac4aeb13d",
    ),
    23: (
        "elf-manaspread",
        "882dd74a02b470a7d64fcff774ead07577fa8ad59cd24760c953324e47d1e227",
    ),
    27: (
        "elf-angelelf",
        "250a40a7e4471bdb21338ce138e496daf793c96a157b67acee5f349d8bb843a6",
    ),
    32: (
        "tyrano-dinos",
        "719ca1db85b44e0a7e372381bf8343d270f6cf45cfc1b6de42222280888dbb51",
    ),
    48: (
        "demon-insect",
        "d946a9079efd90e61068c4ac4b4227acbdec27d42ad7005a459a55e17d871f8e",
    ),
}
PINS = {
    "OPW29_RU_SOURCE": {
        "Jw2_05.trc": "709b62bc931d78ceae6acf9d3be7e1bb3e0d5a3a95499c966061c64f352c6bb3",
        "Jw2_09.trc": "0d808f18f620fcc8a17eacc77bb5984e86084cd21af0c1d7ab74d88a6fc5fd90",
    },
    "OPW29_EN_SOURCE": {
        "Jw2_05.trc": "e9fee8edaaea1629cba39b0fd0e887e50a4862470f34c39381549f4485606adf",
        "Jw2_09.trc": "d413b301b1c842ad3c248d038a6ce740a6c12642413cb3f0a5ddd2ad4ba0ee05",
    },
}


def local_path(variable):
    if variable not in os.environ:
        pytest.skip(f"Set {variable} to the local reference input")
    return Path(os.environ[variable])


def archive(variable, name):
    data = (local_path(variable) / name).read_bytes()
    assert digest(data) == PINS[variable][name]
    return data


def digest(data):
    return hashlib.sha256(data).hexdigest()


def u32(data, offset):
    return struct.unpack_from("<I", data, offset)[0]


def member(data, index):
    base = u32(data, 12)
    name, offset, raw_size, packed_size = struct.unpack_from(
        "<12sIII", data, 32 + 32 * index
    )
    entry = data[base + offset : base + offset + packed_size]
    payload = entry if raw_size == packed_size else zlib.decompress(entry)
    assert len(payload) == raw_size
    return name.rstrip(b"\0"), payload


def pcm(wav):
    assert wav[:4] == b"RIFF" and wav[8:12] == b"WAVE"
    offset = 12
    while offset + 8 <= len(wav):
        size = u32(wav, offset + 4)
        if wav[offset : offset + 4] == b"data":
            samples = wav[offset + 8 : offset + 8 + size]
            assert len(samples) == size and any(samples)
            return samples
        offset += 8 + size + size % 2
    pytest.fail("No PCM chunk")


def chr_clip(chr_data, group):
    frames = sum(struct.unpack_from("<14I", chr_data, 0x2214))
    counts = struct.unpack_from("<9I", chr_data, 0x2424)
    assert counts[group] == 1
    offset = 0x28BC
    for _ in range(frames):
        offset += 32 + u32(chr_data, offset + 0x18)
    for _ in range(sum(counts[:group])):
        assert chr_data[offset : offset + 4] == b"RIFF"
        offset += 8 + u32(chr_data, offset + 4)
    return chr_data[offset : offset + 8 + u32(chr_data, offset + 4)]


def test_research_dispatch_mapping():
    code = (ROOT / "OpenRA.Mods.Pw/Traits/Sound/PwEventAnnouncements.cs").read_text()
    bindings = dict(re.findall(r'"([a-z]+)" => "(ui-\d+\.wav)"', code))
    assert bindings == {race: f"ui-{i}.wav" for i, race in enumerate(RACES, start=29)}


def test_campaign_and_wizard_sound_routes():
    notifications = (ROOT / "mods/pw/notifications/pw.yaml").read_text()
    script = (ROOT / "mods/pw/scripts/campaign.lua").read_text()
    assert "DisablePrefixes: Win, Lose" in notifications
    assert "Win: ui-06" in notifications and "Lose: ui-07" in notifications
    assert script.index('Media.PlaySpeechNotification(Human, "Win")') < script.index(
        "PwCampaign.BeginOutro(Human, Objective)"
    )
    assert script.index('Media.PlaySpeechNotification(Human, "Lose")') < script.index(
        "Human.MarkFailedObjective(Objective)"
    )
    campaign = (ROOT / "OpenRA.Mods.Pw/Scripting/PwCampaignGlobal.cs").read_text()
    assert "TraitOrDefault<PwRaceMusic>()?.EndBattle()" in campaign
    assert script.index("PwCampaign.Won()") < script.index(
        'Media.PlaySpeechNotification(Human, "Win")'
    )

    elf = (ROOT / "mods/pw/rules/elf/units.yaml").read_text()
    wizard = elf.split("elf-wizard:\n")[1].split("\n\n")[0]
    assert "\t\tConstructionSound: ui-21.wav" in wizard
    ru = archive("OPW29_RU_SOURCE", "Jw2_05.trc")
    en = archive("OPW29_EN_SOURCE", "Jw2_05.trc")
    for index in (6, 7, 21):
        assert pcm(member(ru, index)[1]) == pcm(member(en, index)[1])


def test_victory_suppresses_combat_and_attack_alerts_during_narration():
    music = (ROOT / "OpenRA.Mods.Pw/Traits/World/PwRaceMusic.cs").read_text()
    end_battle = music.split("internal void EndBattle()", 1)[1].split("\n\t\t}", 1)[0]
    assert "battle = [];" in end_battle
    assert "Game.Sound.DisableWorldSounds = true;" in end_battle
    assert "DisableAllSounds" not in end_battle
    alerts = (ROOT / "OpenRA.Mods.Pw/Traits/Sound/PwEventAnnouncements.cs").read_text()
    damaged = alerts.split("void INotifyDamage.Damaged", 1)[1]
    assert damaged.index("Game.Sound.DisableWorldSounds") < damaged.index(
        'Game.Sound.PlayNotification(world.Map.Rules, owner, "Speech", "BaseAttack"'
    )


def test_reference_global_clips():
    ru = archive("OPW29_RU_SOURCE", "Jw2_05.trc")
    en = archive("OPW29_EN_SOURCE", "Jw2_05.trc")
    for index in range(29, 33):
        ru_wav = member(ru, index)[1]
        assert ru_wav == member(en, index)[1]
        pcm(ru_wav)

    notifications = (ROOT / "mods/pw/notifications/pw.yaml").read_text()
    assert "BaseAttack: under-attack-1, under-attack-2" in notifications
    for number, race in enumerate(RACES):
        assert f"{race}: {race}-" in notifications
        for variant in range(2):
            index = 9 + 2 * number + variant
            name, ru_wav = member(ru, index)
            assert name == f"{index:02}ua{race[0]}0{variant + 1}.wav".encode()
            assert pcm(ru_wav) != pcm(member(en, index)[1])


@pytest.mark.parametrize("variable", PINS)
def test_building_global_sounds(variable):
    data = archive(variable, "Jw2_09.trc")
    voices = (ROOT / "mods/pw/voices/units.yaml").read_text()
    buildings = {}
    for block in voices.split("\n\n"):
        clips = dict(re.findall(r"^\t\t(\w+): ui-(\d+)$", block, re.MULTILINE))
        if clips:
            buildings[block.split(":")[0]] = clips

    fields = {"Select": 0x2448, "SelectConstruction": 0x244C, "SelectDamaged": 0x2454, "Die": 0x2458}
    count = 0
    for index in range(96, 160):
        name, record = member(data, index)
        if name.lower() == b"null.chr":
            assert len(record) == 1
            continue
        prefix = RACES[(index - 96) // 16] + "-" + name.decode().split(".")[0].lower()
        (actor,) = [actor for actor in buildings if actor.startswith(prefix)]
        expected = {}
        for phrase, offset in fields.items():
            slot = struct.unpack_from("<i", record, offset)[0]
            if slot != -1:
                expected[phrase] = f"{slot:02}"
        assert buildings.pop(actor) == expected, actor
        count += 1

    assert count == 39 and not buildings


def test_construction_uses_builder_group_eight():
    ru = archive("OPW29_RU_SOURCE", "Jw2_09.trc")
    en = archive("OPW29_EN_SOURCE", "Jw2_09.trc")
    voices = (ROOT / "mods/pw/voices/units.yaml").read_text()
    bindings = re.findall(
        r"^([a-z-]+):\n(?:\t[^\n]*\n)*?\t\tBuilt: ([^\n]+)$", voices, re.MULTILINE
    )
    assert dict(bindings) == {
        actor: f"{actor}-built-0" for actor, _ in BUILDERS.values()
    }
    for index, (_, expected) in BUILDERS.items():
        assert digest(pcm(chr_clip(member(ru, index)[1], 8))) == expected
        assert digest(pcm(chr_clip(member(en, index)[1], 8))) == expected


def test_reference_trained_buildman_group_seven():
    trace = local_path("OPW29_TRAINING_TRACE")
    rows = [json.loads(line) for line in trace.read_text().splitlines()]
    (ready,) = [row for row in rows if row.get("kind") == "trained"]
    assert ready["actorType"] == ready["owner"] == ready["local"] == 0
    assert ready["caller"] == "0x45737a" and ready["soundEnabled"] == 1
    tick_rows = [
        row for row in rows if row.get("tick") == ready["tick"] and "kind" in row
    ]
    assert [row["kind"] for row in tick_rows] == [
        "notification",
        "trained",
        "globalQueue",
    ]
    assert tick_rows[0]["marker"] == 2 and tick_rows[0]["caller"] == "0x457370"
    assert tick_rows[2]["eax"] == ready["soundBase"] == 43

    ru = archive("OPW29_RU_SOURCE", "Jw2_09.trc")
    en = archive("OPW29_EN_SOURCE", "Jw2_09.trc")
    ru_pcm = pcm(chr_clip(member(ru, 0)[1], 7))
    assert (
        digest(ru_pcm)
        == "4c157be453ceb13b87b3e9108549eebea563a3049b7ad73a8140ac52daf4c59e"
    )
    assert ru_pcm == pcm(chr_clip(member(en, 0)[1], 7))


def test_primitive_reference_completion_and_attack_sequence():
    rows = [
        json.loads(line)
        for line in local_path("OPW29_EVENT_TRACE").read_text().splitlines()
    ]

    def event(kind, **fields):
        (row,) = [
            row
            for row in rows
            if row.get("kind") == kind
            and all(row.get(key) == value for key, value in fields.items())
        ]
        return row

    attack = event("attack", local=0, caller="0x458275")
    marker = event("notification", tick=attack["tick"], marker=0, caller="0x458252")
    dispatch = event("globalQueue", tick=attack["tick"], eax=10)
    assert rows.index(marker) < rows.index(attack) < rows.index(dispatch)

    built = event(
        "built", actorType=0, owner=0, local=0, caller="0x45e43b", soundEnabled=1
    )
    dispatch = event("globalQueue", tick=built["tick"], eax=built["soundBase"])
    marker = event("notification", tick=built["tick"], marker=2, caller="0x45e469")
    assert rows.index(built) < rows.index(dispatch) < rows.index(marker)

    research = event("upgrade", actorType=96, owner=0, local=0, caller="0x457138")
    marker = event("notification", tick=research["tick"], marker=1, caller="0x45712e")
    dispatch = event(
        "globalImmediate", tick=research["tick"], eax=29, caller="0x46286c"
    )
    assert rows.index(marker) < rows.index(research) < rows.index(dispatch)
