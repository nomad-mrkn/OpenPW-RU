import hashlib
from collections import Counter
from zipfile import ZipFile

import pytest
from opw25c_map_inventory import berry_actors, compare_bushes, compare_mode, inventory


def map_yaml(amount):
    return (
        b"MapFormat: 12\n\nActors:\n\tObject1: berry-bush-2\n"
        b"\t\tOwner: Neutral\n\t\tLocation: 8,29\n" + amount
    )


def package(root, data):
    (root / "maps").mkdir(parents=True)
    path = root / "maps" / "existing.oramap"
    with ZipFile(path, "w") as archive:
        archive.writestr("map.yaml", data)
        archive.writestr("terrain.bin", b"grid")
    (root / "install-manifest.txt").write_text("maps/existing.oramap\n", encoding="utf-8")
    return inventory(root)


def test_archived_payload_deltas_are_independent_of_package_hash(tmp_path):
    before, before_data = package(tmp_path / "old", map_yaml(b""))
    after, after_data = package(tmp_path / "new", map_yaml(b"\t\tPwBerryAmount: 1966\n"))
    path = "maps/existing.oramap!map.yaml"
    assert after["maps"] == {"existing": path}
    assert after["payloads"]["maps/existing.oramap!terrain.bin"]["sha256"] == hashlib.sha256(b"grid").hexdigest()
    delta = compare_mode(before, after, before_data, after_data)
    assert list(delta["paths"]) == ["maps/existing.oramap"]
    assert list(delta["payloads"]) == [path]
    assert delta["payloads"][path]["only_berry_initializers"]
    assert delta["payloads"][path]["initializer_lines"] == 1
    assert delta["maps"] == {}


def test_stock_comparison_reports_exact_cell_even_when_actor_count_matches():
    path = "maps/sample/map.yaml"
    data = map_yaml(b"\t\tPwBerryAmount: 1967\n")
    sources = {"sample": {"source_id": "P01", "cells": [(7, 28, 2, 1966, "007ae108")]}}
    assert berry_actors(data) == Counter({(8, 29, 2, 1967): 1})
    row = compare_bushes({"sample": path}, {path: data}, sources)["sample"]
    assert row["source_id"] == "P01"
    assert row["output"] == path
    assert row["missing"] == [((8, 29, 2, 1966), 1)]
    assert row["extra"] == [((8, 29, 2, 1967), 1)]


@pytest.mark.parametrize(("data", "message"), [
    (map_yaml(b""), "invalid bush Object1"),
    (map_yaml(b"\t\tPwBerryAmount: 42\n\t\tPwBerryAmount: 43\n"), "duplicate PwBerryAmount on Object1"),
    (map_yaml(b"\t\tPwBerryAmount: 42\n").replace(b"berry-bush-2", b"doodad"), "initializer on non-bush actor Object1"),
])
def test_rejects_missing_duplicate_or_misplaced_stock(data, message):
    with pytest.raises(ValueError, match=message):
        berry_actors(data)
