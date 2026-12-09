import os
import struct

import pytest

from tools import test_campaign_text
from tools.check_campaign_locale import entry_bytes, read_trc
from tools.test_campaign_text import (
    MP3,
    RESERVED_PREFIX,
    convert_campaign,
    make_campaign,
    write_trc,
)
from tools.tests.BriefingAudio.audit import (
    MISSIONS,
    SAMPLES,
    paired_pass,
    selector,
    source_track,
)

suppress_windows_crash_dialogs = test_campaign_text.suppress_windows_crash_dialogs


def test_original_selector_uses_the_loaded_act_and_preserves_the_group():
    assert selector(1, 8, struct.pack("<I", 11)) == (11, 1440, 1441)
    assert selector(3, 8, struct.pack("<I", 11)) == (11, 1504, 1505)


def test_archive_span_and_mp3_payload_have_distinct_identities(tmp_path):
    path = tmp_path / "sample.trc"
    write_trc(path, {"P01_S.MP3": RESERVED_PREFIX + MP3})
    track = source_track(read_trc(path), 0)
    assert track["prefix_bytes"] == 417
    assert track["raw"]["bytes"] == 417 + len(MP3)
    assert track["payload"]["bytes"] == len(MP3)
    assert track["raw"]["sha256"] != track["payload"]["sha256"]


def test_pairing_requires_every_mission_and_four_raw_matches():
    rows = {mission: {"candidate_intro_observation": {"Key": "intro"}} for mission in MISSIONS}
    identical = {"raw_identical": True, "payload_identical": True}
    pairs = dict.fromkeys(SAMPLES, identical)
    assert paired_pass(rows, pairs)
    assert not paired_pass({key: rows[key] for key in SAMPLES}, pairs)
    assert not paired_pass(rows | {"elf-09": {"candidate_intro_observation": None}}, pairs)
    assert not paired_pass(rows, {key: pairs[key] for key in SAMPLES[:-1]})
    assert not paired_pass(rows, pairs | {"elf-01": {"raw_identical": False, "payload_identical": True}})


@pytest.mark.skipif("OPENPW_CAMPAIGN_CONVERTER_ROOT" not in os.environ, reason="requires built OpenPW converter")
@pytest.mark.parametrize("selected_outro", [MP3[:-1] + b"\x02", b""], ids=["valid", "malformed"])
def test_converter_selects_both_tracks_of_the_loaded_act(tmp_path, selected_outro):
    source, output = tmp_path / "source", tmp_path / "output"
    make_campaign(source, "cp949", "Title", "Scout", "Sample")
    # The 1x1 fixture previews six ground materials and liquid from tileset 0.
    write_trc(source / "Jw2_03.trc", {"tiles": bytes(1201 * 0x800)})
    path = source / "Jw2_06.trc"
    data, offset, entries = read_trc(path)
    requested = {entry[1]: entry_bytes(data, offset, entry) for entry in entries}
    selected_intro = MP3[:-1] + b"\x01"
    requested["P_SCENA"] = struct.pack("<I", 1) + requested["P_SCENA"][4:]
    selected = {name.lower().replace("p01_", "p02_"): raw for name, raw in requested.items()}
    selected["p02_s.mp3"] = selected_intro
    selected["p02_e.mp3"] = selected_outro
    write_trc(path, requested | selected)
    result = convert_campaign(source, output)
    mission = output / "maps/primitive-01"
    if selected_outro:
        assert result.returncode == 0, result.stdout + result.stderr
        assert (mission / "intro.mp3").read_bytes() == selected_intro
        assert (mission / "outro.mp3").read_bytes() == selected_outro
    else:
        assert result.returncode != 0
        assert "campaign: P02_E.MP3 has no valid MP3 frame" in result.stderr
        assert not (mission / "intro.mp3").exists()
        assert not (mission / "outro.mp3").exists()
