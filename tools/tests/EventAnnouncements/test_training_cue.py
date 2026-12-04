import subprocess

from test_event_announcements import (
    ROOT,
    archive,
    chr_clip,
    digest,
    local_path,
    member,
    pcm,
)


def test_training_cue_focused():
    source = local_path("OPW29_RU_SOURCE")
    sdk = local_path("OPW29_DOTNET")
    probe = local_path("OPW29_TRAINING_PROBE")
    output = local_path("OPW29_TRAINING_OUTPUT")
    units = archive("OPW29_RU_SOURCE", "Jw2_09.trc")
    expected_pcm = pcm(chr_clip(member(units, 0)[1], 7))
    voices = ROOT / "mods/pw/voices/units.yaml"

    result = subprocess.run(
        [sdk, probe, source, output, voices, digest(expected_pcm)],
        cwd=output.parent,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        timeout=90,
        check=False,
    )
    assert result.returncode == 0, result.stdout + result.stderr
    assert "Training cue playback checks passed" in result.stdout

    emitted = output / "sounds"
    trained = sorted(emitted.glob("*-trained-*.wav"))
    assert len(trained) == 51
    mapping = [
        name
        for line in (output / "mod/voices/units.yaml").read_text().splitlines()
        if line.startswith("\t\tTrained: ")
        for name in line.removeprefix("\t\tTrained: ").split(", ")
    ]
    assert sorted(mapping) == [path.stem for path in trained]
    assert (
        pcm((emitted / "primitive-buildman-trained-0.wav").read_bytes()) == expected_pcm
    )
    print("OPW29_TRAINING_CUE_FOCUSED PASS")
