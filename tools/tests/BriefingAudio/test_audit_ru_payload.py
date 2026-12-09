import pytest

from tools.tests.BriefingAudio import audit, audit_ru_payload

PAYLOAD = b"\xff\xfbsynthetic payload"


@pytest.fixture
def evidence(tmp_path, monkeypatch):
    source = tmp_path / "source"
    source.mkdir()
    game = tmp_path / "game"
    game.mkdir()
    (game / "VERSION").write_text(audit.ENGINE_PIN + "-test", encoding="ascii")
    rows = {mission: {} for mission in audit.MISSIONS}
    playback = dict.fromkeys(rows)
    pairs = {}
    monkeypatch.setattr(audit, "mapping", lambda *_: {"missions": rows})
    monkeypatch.setattr(audit, "check_playback", lambda *_: playback)
    monkeypatch.setattr(audit, "stock_playback", lambda *_: pairs)

    def write_samples(first_raw=PAYLOAD):
        archive = bytearray()
        for mission in audit.SAMPLES:
            raw = first_raw if mission == audit.SAMPLES[0] else PAYLOAD
            candidate = tmp_path / f"{mission}.mp3"
            candidate.write_bytes(PAYLOAD)
            rows[mission]["intro"] = {
                "original": {"archive_offset": len(archive), "prefix_bytes": 417},
                "candidate": {"path": candidate.name},
            }
            archive.extend(raw)
            pairs[mission] = {
                "stock_raw": audit.identity(raw),
                "candidate": audit.identity(PAYLOAD),
                "payload_identical": True,
            }
        (source / "Jw2_06.trc").write_bytes(archive)

    def verify():
        return audit_ru_payload.verify(source, tmp_path, game, [], tmp_path)

    return write_samples, verify, rows, playback, pairs


@pytest.mark.parametrize(("prefix", "slot"), [(b"", 0), (bytes(417), 417)], ids=["exact", "zero-slot"])
def test_accepts_exact_or_zero_slot_bytes(evidence, prefix, slot):
    write_samples, verify, *_ = evidence
    write_samples(prefix + PAYLOAD)
    report = verify()
    assert report["result"] == "OPW42_BRIEFING_AUDIO_RU_PAYLOAD_PAIRED PASS"
    assert len(report["missions"]) == len(report["playback"]) == 48
    assert len(report["paired"]) == 4
    assert report["paired"][audit.SAMPLES[0]]["verified_zero_slot_bytes"] == slot


@pytest.mark.parametrize(
    "raw",
    [bytes(416) + PAYLOAD, bytes(418) + PAYLOAD, bytes(416) + b"\x01" + PAYLOAD, bytes(417) + PAYLOAD[:-1] + b"!"],
    ids=["short-slot", "long-slot", "nonzero-slot", "changed-payload"],
)
def test_rejects_inexact_archive_bytes_even_with_matching_payload_claim(evidence, raw):
    write_samples, verify, *_ = evidence
    write_samples(raw)
    with pytest.raises(ValueError, match="archive span differs"):
        verify()


def test_rejects_payload_mismatch_even_with_matching_span(evidence):
    write_samples, verify, _, _, pairs = evidence
    write_samples()
    pairs[audit.SAMPLES[0]]["payload_identical"] = False
    with pytest.raises(ValueError, match="MP3 payload differs"):
        verify()


@pytest.mark.parametrize(
    ("coverage_index", "mission", "message"),
    [(0, "elf-09", "mapping"), (1, "elf-09", "candidate playback"), (2, audit.SAMPLES[0], "stock playback")],
)
def test_rejects_missing_coverage(evidence, coverage_index, mission, message):
    write_samples, verify, *coverage = evidence
    write_samples()
    del coverage[coverage_index][mission]
    with pytest.raises(ValueError, match=message):
        verify()
