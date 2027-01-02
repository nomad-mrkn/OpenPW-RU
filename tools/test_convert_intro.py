"""Offline checks for play disc conversion."""
import struct
import subprocess
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

import convert_intro


class CampaignResultsTest(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.content = Path(directory.name)
        self.archive = self.content / "disc.trc"
        self.counts = (172, 140, 159, 207, 914, 971, 1424, 2057)
        self.names = [f"{race}-{stage}" for stage in ("06", "12")
                      for race in ("primitive", "elf", "tyrano", "demon")]
        data = bytearray(544)
        struct.pack_into("<4sIII", data, 0, b"TRC\x1a", 16, 16, 544)
        for i, frames in enumerate(self.counts):
            title = f"{'PETD'[i % 4]}_{6 if i < 4 else 12:02}.bik"
            struct.pack_into("<12sIII", data, 32 * (9 + i), title.encode(), i * 56, 56, 56)
            data.extend(struct.pack("<4s11IHHI", b"BIKi", 48, frames, 0, frames, 640,
                                    320, 15, 1, 0, 1, 0, 22050, 0xe000, 0))
        self.archive.write_bytes(data)
        self.destination = self.content / "campaign-movies"

    def convert(self):
        convert_intro.convert(self.archive, self.content, "ffmpeg", campaign_results=True)

    def decode(self, command, check):
        self.assertTrue(check)
        video = command[command.index("rawvideo") + 1]
        video.touch()
        if "s16le" in command:
            self.assertEqual(command[command.index("-ar") + 1], "22050")
            self.assertEqual(command[command.index("-ac") + 1], "2")
            command[-1].touch()

    def sizes(self, video_delta=0, audio_delta=0):
        original = Path.stat

        def stat(path, **kwargs):
            if path.suffix in (".bgra", ".pcm"):
                frames = self.counts[self.names.index(path.stem)]
                height = 480 if path.stem == "arxel" else 320
                size = frames * 640 * height * 4 + video_delta if path.suffix == ".bgra" else frames * 5880 + audio_delta
                return SimpleNamespace(st_size=size)
            return original(path, **kwargs)

        return patch.object(Path, "stat", stat)

    def test_campaign_only(self):
        (self.content / "movies").mkdir()
        with self.sizes(), patch.object(subprocess, "run", side_effect=self.decode) as run:
            self.convert()
            self.assertEqual(run.call_count, 8)
        self.assertEqual({p.name for p in self.destination.iterdir()},
                         {name + ext for name in self.names for ext in (".bgra", ".pcm")})

    def test_refuse_existing_directory(self):
        self.destination.mkdir()
        with self.assertRaises(ValueError):
            self.convert()
        self.assertTrue(self.destination.is_dir())

    def prepare_intros(self):
        data = bytearray(self.archive.read_bytes())
        for index, (frames, height, audio) in enumerate(((60, 320, 0), (143, 480, 1), (1913, 320, 1))):
            struct.pack_into("<III", data, 44 + index * 32, len(data) - 544, 44, 44)
            data.extend(struct.pack("<4s10I", b"BIKi", 36, frames, 0, frames, 640,
                                    height, 15, 1, 0, audio))
        self.archive.write_bytes(data)

        self.names = ["wizard", "arxel", "opening"]
        self.counts = (60, 143, 1913)

    def test_ru_disc_support_profile(self):
        self.prepare_intros()
        data = bytearray(self.archive.read_bytes())
        clips = (("wizard", 60, 640, 320), ("arxel-ru", 438, 640, 480),
                 ("opening", 1913, 640, 320), ("credits", 1050, 800, 600),
                 ("primitive-01", 600, 640, 320), ("elf-01", 184, 640, 320),
                 ("tyrano-01", 244, 640, 320), ("demon-01", 264, 640, 320))
        for i, (_, count, width, height) in enumerate(clips):
            title = f"{'PETD'[i - 4]}_01.bik".encode() if i >= 4 else b""
            struct.pack_into("<12sIII", data, 32 + 32 * i, title, len(data) - 544, 44, 44)
            data.extend(struct.pack("<4s10I", b"BIKi", 36, count, 0, count, width, height,
                                    25 if i == 1 else 15, 1, 0, int(i != 0)))
        self.archive.write_bytes(data)
        profile = self.content / "Support" / "Content" / "pw"
        profile.mkdir(parents=True)
        expected = {}
        for i, (name, count, width, height) in enumerate(clips):
            expected[name + ".bgra"] = count * width * height * 4
            if i:
                expected[name + ".pcm"] = count * 88200 // (25 if i == 1 else 15)
        original = Path.stat

        def stat(path, **kwargs):
            if path.name in expected:
                return SimpleNamespace(st_size=expected[path.name])
            return original(path, **kwargs)

        with patch.object(Path, "stat", stat), patch.object(subprocess, "run", side_effect=self.decode):
            convert_intro.convert(self.archive, profile, "ffmpeg", full=True)
        self.assertEqual({p.name for p in (profile / "movies").iterdir()}, set(expected))

    def test_unaligned_intro_pcm_stops_before_opening(self):
        self.prepare_intros()
        with self.sizes(audio_delta=-2), patch.object(subprocess, "run", side_effect=self.decode) as run:
            with self.assertRaisesRegex(ValueError, "arxel"):
                convert_intro.convert(self.archive, self.content, "ffmpeg")
            self.assertEqual(run.call_count, 2)
        self.assertEqual(list(self.content.iterdir()), [self.archive])

    def test_default_still_imports_only_intros(self):
        self.destination.mkdir()
        self.prepare_intros()
        with self.sizes(), patch.object(subprocess, "run", side_effect=self.decode):
            convert_intro.convert(self.archive, self.content, "ffmpeg")
        self.assertEqual({p.name for p in (self.content / "movies").iterdir()},
                         {"wizard.bgra", "arxel.bgra", "arxel.pcm", "opening.bgra", "opening.pcm"})
        self.assertEqual(list(self.destination.iterdir()), [])

    def test_invalid_name_frame_count_or_audio(self):
        for offset in (32 * 9, 544 + 8, 544 + 40, 544 + 48):
            original = self.archive.read_bytes()
            with self.subTest(offset=offset), patch.object(subprocess, "run") as run:
                data = bytearray(original)
                data[offset] ^= 1
                self.archive.write_bytes(data)
                with self.assertRaises(ValueError):
                    self.convert()
                run.assert_not_called()
                self.assertEqual(list(self.content.iterdir()), [self.archive])
            self.archive.write_bytes(original)

    def test_44100_stereo_resampled_at_duration_limits(self):
        data = bytearray(self.archive.read_bytes())
        struct.pack_into("<H", data, 544 + 48, 44100)
        self.archive.write_bytes(data)
        for delta in (-88200, 88200):
            with self.subTest(delta=delta), tempfile.TemporaryDirectory(dir=self.content) as output:
                with self.sizes(audio_delta=delta), patch.object(subprocess, "run", side_effect=self.decode):
                    convert_intro.convert(self.archive, Path(output), "ffmpeg", campaign_results=True)
                self.assertTrue((Path(output) / "campaign-movies/demon-12.pcm").is_file())

    def test_demon_12_missing_stereo_flag_discards_seven_pairs(self):
        data = bytearray(self.archive.read_bytes())
        struct.pack_into("<H", data, 544 + 7 * 56 + 50, 0xc000)
        self.archive.write_bytes(data)
        with self.sizes(), patch.object(subprocess, "run", side_effect=self.decode) as run:
            with self.assertRaisesRegex(ValueError, "Unsupported Bink audio for demon-12"):
                self.convert()
            self.assertEqual(run.call_count, 7)
        self.assertEqual(list(self.content.iterdir()), [self.archive])

    def test_decoder_failure_cleans_staging(self):
        with patch.object(subprocess, "run", side_effect=subprocess.CalledProcessError(1, "ffmpeg")):
            with self.assertRaises(subprocess.CalledProcessError):
                self.convert()
        self.assertEqual(list(self.content.iterdir()), [self.archive])

    def test_incomplete_outputs(self):
        for deltas in ((-1, 0), (0, -1), (0, -88204), (0, 88204)):
            with self.subTest(deltas=deltas), self.sizes(*deltas), patch.object(subprocess, "run", side_effect=self.decode):
                with self.assertRaises(ValueError):
                    self.convert()
                self.assertEqual(list(self.content.iterdir()), [self.archive])
