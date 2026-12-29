"""Stage owner-supplied 0.7.3 campaign content for main without editing the installation."""
import argparse
from pathlib import Path
import shutil

from w6000 import ENGINE, MISSIONS, ROOT


def stage(ru, en):
    # OpenRA also uses engine/Support when running make test.
    ru_copy = ENGINE / "Support/Content"
    en_copy = ROOT / "test-results/en/Content"
    if ru_copy.exists() or en_copy.exists():
        raise FileExistsError("Use a fresh worktree. Existing Content directories must be preserved.")

    for mission in MISSIONS:
        for source in (ru, en):
            if not (source / "pw/maps" / mission / "map.ftl").is_file():
                raise FileNotFoundError(f"Missing {mission}/map.ftl in {source}")

    shutil.copytree(ru / "pw", ru_copy / "pw")
    for mission in MISSIONS:
        path = ru_copy / "pw/maps" / mission / "map.yaml"
        # main's PwBriefing has no bitmap renderer. Preserve the other bytes, including line endings.
        lines = path.read_bytes().splitlines(keepends=True)
        path.write_bytes(b"".join(line for line in lines if line.strip() != b"UseBitmapFont: True"))

    # Keep actors, map geometry and event timing identical. Only the Fluent catalogs change.
    shutil.copytree(ru_copy, en_copy)
    for mission in MISSIONS:
        relative = Path("pw/maps") / mission / "map.ftl"
        shutil.copyfile(en / relative, en_copy / relative)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ru", type=Path, required=True, help="0.7.3 OpenRA Content directory")
    parser.add_argument("--en", type=Path, required=True, help="English OpenRA Content directory")
    args = parser.parse_args()
    stage(args.ru.resolve(), args.en.resolve())
