using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenRA;
using OpenRA.Mods.Common.AudioLoaders;
using OpenRA.Mods.Pw.AssetInstaller;

ISoundLoader loader = new WavLoader();
if (args.Length != 0)
{
	var failed = false;
	foreach (var file in Directory.GetFiles(args[0], "*.wav", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
	{
		using var source = File.OpenRead(file);
		var decoded = Decode(source);
		Console.WriteLine(JsonSerializer.Serialize(new { file = Path.GetRelativePath(args[0], file), decoded }));
		failed |= decoded == null;
	}

	return failed ? 1 : 0;
}

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var samples = new byte[] { 0x34, 0x12, 0x00, 0x00 };
var clean = Wave(samples, []);
var padded = Wave(samples, new byte[12]);
var partial = Wave(samples, [0x00, 0x00]);
var completeFill = Wave(samples, new byte[8]);
var foreignTrailer = Wave(samples, [0x4a, 0x55, 0x4e, 0x4b]);
Require(Decode(new MemoryStream(padded)) == null, "Pinned loader should reject the original padded RIFF.");
Require(Decode(new MemoryStream(completeFill)) != null, "The loader can walk an eight-byte zero suffix.");

// Two clips in group 0, then more in group 1. Each next RIFF begins at the original slot boundary.
var chrHeader = new byte[ChrFile.RecordSize + 0x400];
BinaryPrimitives.WriteInt32LittleEndian(chrHeader.AsSpan(0x2424), 2);
BinaryPrimitives.WriteInt32LittleEndian(chrHeader.AsSpan(0x2428), 3);
var chr = new ChrFile([.. chrHeader, .. padded, .. clean, .. partial, .. completeFill, .. foreignTrailer]);
foreach (var clip in new[] { chr.Sounds[0][0], chr.Sounds[0][1], chr.Sounds[1][0], chr.Sounds[1][1] })
{
	Require(clip.SequenceEqual(clean), "The complete RIFF chunks and new container size must match the clean WAV.");
	var pcm = Decode(new MemoryStream(clip));
	Require(pcm == new Pcm(1, 16, 11025, samples.Length, Hash(samples)), "The loader must return the original PCM.");
}

Require(chr.Sounds[1][2].SequenceEqual(foreignTrailer), "A nonzero incomplete chunk must be preserved.");
Console.WriteLine("UNIT_VOICE_WAV_REGRESSION PASS");
return 0;

Pcm? Decode(Stream stream)
{
	if (!loader.TryParseSound(stream, out var sound))
		return null;

	using var format = sound;
	using var pcm = format.GetPCMInputStream();
	using var bytes = new MemoryStream();
	pcm.CopyTo(bytes);
	return new Pcm(sound.Channels, sound.SampleBits, sound.SampleRate, (int)bytes.Length, Hash(bytes.ToArray()));
}

static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

static void Require(bool condition, string message)
{
	if (!condition)
		throw new InvalidDataException(message);
}

static byte[] Wave(byte[] samples, byte[] trailer)
{
	using var wave = new MemoryStream();
	using var writer = new BinaryWriter(wave);
	writer.Write("RIFF"u8);
	writer.Write(0);
	writer.Write("WAVEfmt "u8);
	writer.Write(16);
	writer.Write((short)1);
	writer.Write((short)1);
	writer.Write(11025);
	writer.Write(22050);
	writer.Write((short)2);
	writer.Write((short)16);
	writer.Write("data"u8);
	writer.Write(samples.Length);
	writer.Write(samples);
	writer.Write("LIST"u8);
	writer.Write(4);
	writer.Write("INFO"u8);
	writer.Write("JUNK"u8);
	writer.Write(1);
	writer.Write((short)0); // One byte of chunk data and its RIFF alignment byte.
	writer.Write(trailer);
	wave.Position = 4;
	writer.Write((int)wave.Length - 8);
	return wave.ToArray();
}

sealed record Pcm(int Channels, int Bits, int Rate, int Bytes, string Sha256);
