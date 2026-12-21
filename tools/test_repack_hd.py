import hashlib
import json
from io import BytesIO
from zipfile import ZipFile

import pytest
import repack_hd as hd
from PIL import Image


def sha(data):
    return hashlib.sha256(data).hexdigest()


def component(
    tmp_path, monkeypatch, *, size=(4, 8), broken_digest=False, broken_input=False
):
    stream = BytesIO()
    Image.new("RGBA", size).save(stream, format="PNG")
    image = stream.getvalue()
    content = sha(b"standard")
    name = "units/test.png"
    record = {"path": name, "width": 1, "height": 2, "sha256": content}
    asset = {
        "path": name,
        "input_sha256": sha(b"other") if broken_input else content,
        "sha256": sha(b"corrupt") if broken_digest else sha(image),
    }
    inputs = json.dumps({"records": [record]}).encode()
    manifest = json.dumps({"assets": [asset]}).encode()
    path = tmp_path / "component.zip"
    with ZipFile(path, "w") as archive:
        archive.writestr(hd.PREFIX + hd.MANIFEST, manifest)
        archive.writestr(hd.PREFIX + hd.INPUTS, inputs)
        archive.writestr(hd.PREFIX + "hd/" + name, image)
        archive.writestr("OpenPW-HD/OpenPW-HD.exe", b"unrelated")
    monkeypatch.setattr(hd, "COUNT", 1)
    monkeypatch.setattr(hd, "COMPONENT_SHA256", hd.digest(path))
    monkeypatch.setattr(hd, "INPUTS_SHA256", sha(inputs))
    monkeypatch.setattr(hd, "MANIFEST_SHA256", sha(manifest))
    return path


def test_publishes_only_the_pack_and_never_reuses_destination(tmp_path, monkeypatch):
    archive = component(tmp_path, monkeypatch)
    output = tmp_path / "pack"
    result = hd.repack(archive, output)
    image = output / "hd/units/test.png"
    assert result == {"png_count": 1, "png_bytes": image.stat().st_size}
    assert {
        p.relative_to(output).as_posix() for p in output.rglob("*") if p.is_file()
    } == {
        hd.INPUTS,
        hd.MANIFEST,
        "hd/units/test.png",
    }
    with pytest.raises(FileExistsError):
        hd.repack(archive, output)


@pytest.mark.parametrize(
    "pin", ["COMPONENT_SHA256", "INPUTS_SHA256", "MANIFEST_SHA256", "COUNT"]
)
def test_rejects_pin_mismatch(tmp_path, monkeypatch, pin):
    archive = component(tmp_path, monkeypatch)
    monkeypatch.setattr(hd, pin, 2 if pin == "COUNT" else sha(b"wrong"))
    with pytest.raises(ValueError):
        hd.repack(archive, tmp_path / "pack")
    assert list(tmp_path.iterdir()) == [archive]


@pytest.mark.parametrize(
    "options", [{"size": (4, 4)}, {"broken_digest": True}, {"broken_input": True}]
)
def test_rejects_bad_sheets_without_partial_output(tmp_path, monkeypatch, options):
    archive = component(tmp_path, monkeypatch, **options)
    with pytest.raises(ValueError):
        hd.repack(archive, tmp_path / "pack")
    assert list(tmp_path.iterdir()) == [archive]
