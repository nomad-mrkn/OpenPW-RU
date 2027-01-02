"""Check combat-test Hold both as live input and as a saved order."""
from run import framed_inputs, out, prepare, require, run, timeline, work


def check(tick):
    save, load = f"save-ui-{tick}", f"load-ui-{tick}"
    path = work / "Saves/pw/{DEV_VERSION}" / f"combat-{tick}.orasav"
    path.unlink(missing_ok=True)
    run(save, tick, map_name="combat-test")
    hold = bytes.fromhex("FF065077486F6C64800090000000")  # PwHold, actor 144
    require(path.read_bytes().count(hold) == int(tick == 61), "Wrong saved Hold count")
    run(load, tick, map_name="combat-test")
    before, after = timeline(save, 75), timeline(load, 75)
    for a, b in zip(before, after):
        for key in ("hash", "actors", "effects"):
            require(a[key] == b[key], f"{load}: {key} differs at tick {a['tick']}")

    expected = [b""] * 25
    expected[18] = hold
    require(framed_inputs(save) == expected, "Expected only Hold in frame 19")
    last = before[tick - 1]["frame"]
    require(all(row["last"] == last for row in after), "Unexpected save boundary")
    # Two network frames elapse while paused. Later live inputs shift by two.
    unpause = bytes.fromhex("FF09506175736547616D65040007556E5061757365")
    pause = bytes.fromhex("FF09506175736547616D650400055061757365")
    expected[last + 1:last + 1] = [unpause + pause, b""]
    expected[last + 3] = unpause
    require(framed_inputs(load) == expected, f"{load}: wrong framed inputs")
    log = (out / load / "run.log").read_text(errors="replace")
    require("ok - Combat: H puts the selected Powerman on hold" in log, "Hold failed")
    if tick == 7:
        require("ok - Combat: H is handled" in log, "Hotkey failed after resume")
    print(load, "75 ticks matched", after[59]["hash"], flush=True)


if __name__ == "__main__":
    prepare()
    for tick in (7, 61):
        check(tick)
