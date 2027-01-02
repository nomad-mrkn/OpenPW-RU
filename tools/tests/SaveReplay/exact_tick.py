"""Strict request-to-handoff check on the traces produced by run.py."""
import struct

from run import compare_save, require, timeline, work


def main():
    failures = []
    for tick in (37, 46, 100):
        compare_save(tick)
        saved = timeline(f"save{tick}")[tick - 1]
        handoff = next(r for r in timeline(f"load{tick}") if not r["loading"])
        path = work / "Saves/pw/{DEV_VERSION}" / f"combat-{tick}.orasav"
        data = path.read_bytes()
        offset, = struct.unpack_from("<i", data, len(data) - 12)
        orders, sync = struct.unpack_from("<ii", data, offset + 4)
        require(orders == handoff["last"], "Save metadata differs from the load")
        different = [k for k in ("tick", "hash", "actors", "effects") if saved[k] != handoff[k]]
        print(f"{tick} -> {handoff['tick']} orders={orders} sync={sync} differences={different}")
        if different:
            failures.append(tick)
    require(not failures, f"Save request and first playable state differ at {failures}")


if __name__ == "__main__":
    main()
