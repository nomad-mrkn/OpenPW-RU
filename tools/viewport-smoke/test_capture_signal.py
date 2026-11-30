import os
from pathlib import Path

import pytest


@pytest.mark.skipif(os.name != "nt", reason="Windows viewport probe")
def test_capture_marker_is_published_after_the_pending_file_is_closed(tmp_path, monkeypatch):
    from run import request_capture

    trace = tmp_path / "viewport.jsonl"
    marker = tmp_path / "viewport.capture"
    replace = Path.replace
    publications = []

    def publish(source, target):
        assert source.name == "viewport.pending"
        assert source.read_bytes() == b""
        assert target == marker and not target.exists()
        publications.append(replace(source, target))

    monkeypatch.setattr(Path, "replace", publish)
    request_capture(trace)
    assert publications == [marker]
    assert marker.read_bytes() == b""
    assert not trace.with_suffix(".pending").exists()
