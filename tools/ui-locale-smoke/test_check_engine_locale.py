import pytest
from check_engine_locale import read_pin, stage_engine


@pytest.mark.parametrize("ids", [("a", "a"), ("z", "a"), ()])
def test_pin_rejects_duplicate_unsorted_and_empty_ids(tmp_path, ids):
    pin = tmp_path / "inventory.tsv"
    pin.write_text(
        "id\tdefinition\n" + "".join(f"{key}\tbase.ftl\n" for key in ids),
        encoding="utf-8",
    )

    with pytest.raises(ValueError, match="sorted, unique IDs"):
        read_pin(pin)


def test_engine_staging_rejects_unauthenticated_archive(tmp_path):
    archive = tmp_path / "pilot.zip"
    archive.write_bytes(b"unsigned pilot")
    target = tmp_path / "engine"

    with pytest.raises(ValueError, match="SHA256 mismatch"):
        stage_engine(archive, target)

    assert not target.exists()
