"""Import opening clips or campaign victory movies from the owner's play disc."""
import argparse
from pathlib import Path
import struct
import subprocess
import tempfile


CLIPS = (("wizard", 60, 320, 0), ("arxel", 143, 480, 1), ("opening", 1913, 320, 1))
RESULTS = (
    ("primitive-06", 172, 320, 1), ("elf-06", 140, 320, 1),
    ("tyrano-06", 159, 320, 1), ("demon-06", 207, 320, 1),
    ("primitive-12", 914, 320, 1), ("elf-12", 971, 320, 1),
    ("tyrano-12", 1424, 320, 1), ("demon-12", 2057, 320, 1),
)


def convert(archive, content, ffmpeg, *, campaign_results=False):
    destination = content / ("campaign-movies" if campaign_results else "movies")
    if not content.is_dir() or destination.exists() or destination.is_symlink():
        raise ValueError(f"Select an installed content/pw folder without a {destination.name} folder")
    with archive.open("rb") as source, tempfile.TemporaryDirectory(dir=content) as temp:
        header = struct.unpack("<4sIII", source.read(16))
        if header != (b"TRC\x1a", 16, 16, 544):
            raise ValueError("Unsupported play disc directory")
        output = Path(temp) / destination.name
        output.mkdir()
        clips, first = (RESULTS, 8) if campaign_results else (CLIPS, 0)
        for index, (name, frames, height, audio) in enumerate(clips, first):
            source.seek(32 + 32 * index)
            title = source.read(12)
            if campaign_results and title.rstrip(b"\0") != f"{name[0].upper()}_{name[-2:]}.bik".encode():
                raise ValueError(f"Unexpected disc entry {index} for {name}")
            offset, length, stored = struct.unpack("<III", source.read(12))
            if length != stored or not 44 <= length <= 100_000_000:
                raise ValueError(f"Unsupported entry size for {name}")
            source.seek(header[3] + offset)
            data = source.read(length)
            if len(data) != length:
                raise ValueError(f"Incomplete disc entry for {name}")
            magic, size, count, _, _, w, h, fps, divisor, _, tracks = struct.unpack_from("<4s10I", data)
            if (magic, size, count, w, h, fps, divisor, tracks) != (b"BIKi", length - 8, frames, 640, height, 15, 1, audio):
                raise ValueError(f"Unsupported Bink format for {name}")
            if campaign_results:
                if length < 56:
                    raise ValueError(f"Incomplete Bink audio header for {name}")
                rate, flags = struct.unpack_from("<HH", data, 48)
                if rate not in (22050, 44100) or not flags & 0x2000:
                    raise ValueError(f"Unsupported Bink audio for {name}")
            video = output / (name + ".bgra")
            pcm = output / (name + ".pcm")
            clip = Path(temp) / (name + ".bik")
            clip.write_bytes(data)
            command = [ffmpeg, "-nostdin", "-v", "error", "-xerror", "-f", "bink", "-i", clip,
                       "-map", "0:v:0", "-pix_fmt", "bgra", "-f", "rawvideo", video]
            if audio:
                command.extend(["-map", "0:a:0", "-ar", "22050", "-ac", "2", "-f", "s16le", pcm])
            subprocess.run(command, check=True)
            if video.stat().st_size != frames * 640 * height * 4:
                raise ValueError(f"Incomplete frames for {name}")
            audio_bytes = pcm.stat().st_size if audio else 0
            if audio and (audio_bytes % 4 or abs(audio_bytes - frames * 5880) > 88200):
                raise ValueError(f"Unexpected audio duration for {name}")
            print(f"{name}: {frames} frames, 640x{height}, {audio_bytes} audio bytes")
        output.rename(destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path, help="Play disc Jw2_08.trc")
    parser.add_argument("content", type=Path, help="Installed Support/Content/pw directory")
    parser.add_argument("--ffmpeg", type=Path, required=True, help="Path to FFmpeg with Bink decoding")
    parser.add_argument("--campaign-results", action="store_true",
                        help="Import only the eight campaign victory clips into campaign-movies")
    args = parser.parse_args()
    convert(args.archive, args.content, args.ffmpeg.resolve(strict=True), campaign_results=args.campaign_results)
