"""Import the three opening clips from the owner's English play disc for local use."""
import argparse
from pathlib import Path
import struct
import subprocess
import tempfile


CLIPS = (("wizard", 60, 320, 0), ("arxel", 143, 480, 1), ("opening", 1913, 320, 1))


def convert(archive, content, ffmpeg):
    destination = content / "movies"
    if not content.is_dir() or destination.exists():
        raise ValueError("Select an installed content/pw folder without a movies folder")
    with archive.open("rb") as source, tempfile.TemporaryDirectory(dir=content) as temp:
        header = struct.unpack("<4sIII", source.read(16))
        if header != (b"TRC\x1a", 16, 16, 544):
            raise ValueError("Unsupported play disc directory")
        output = Path(temp) / "movies"
        output.mkdir()
        for index, (name, frames, height, audio) in enumerate(CLIPS):
            source.seek(32 + 32 * index + 12)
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
            if audio and abs(pcm.stat().st_size - frames * 5880) > 88200:
                raise ValueError(f"Unexpected audio duration for {name}")
            print(f"{name}: {frames} frames, 640x{height}, {pcm.stat().st_size if audio else 0} audio bytes")
        output.rename(destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path, help="Play disc Jw2_08.trc")
    parser.add_argument("content", type=Path, help="Installed Support/Content/pw directory")
    parser.add_argument("--ffmpeg", type=Path, required=True, help="Path to FFmpeg with Bink decoding")
    args = parser.parse_args()
    convert(args.archive, args.content, args.ffmpeg.resolve(strict=True))
