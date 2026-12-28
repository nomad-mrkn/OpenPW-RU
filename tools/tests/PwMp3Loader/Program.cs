using System;
using System.IO;
using OpenRA;
using OpenRA.Mods.Pw.AudioLoaders;

ISoundLoader loader = new PwMp3Loader();

// Silent Layer III frames. MPEG-1 has 1152 samples per channel, MPEG-2 has 576.
Check("FFFB90C4", 417, 44100, 1, 1152);
Check("FFFB9004", 417, 44100, 2, 1152);
Check("FFF338C0", 108, 16000, 1, 576);

void Check(string header, int frameBytes, int rate, int channels, int samplesPerFrame)
{
	const int FrameCount = 5;
	var data = new byte[FrameCount * frameBytes];
	for (var i = 0; i < FrameCount; i++)
		Convert.FromHexString(header).CopyTo(data, i * frameBytes);

	using var input = new MemoryStream(data);
	if (!loader.TryParseSound(input, out var sound))
		throw new InvalidDataException($"Rejected MP3 header {header}");

	using var format = sound;
	using var pcm = format.GetPCMInputStream();
	using var output = new MemoryStream();
	pcm.CopyTo(output);
	var frames = output.Length / (format.Channels * sizeof(short));
	Console.WriteLine($"{header}: {format.Channels} ch, {format.SampleRate} Hz, {output.Length} bytes, {frames} frames");
	if (format.SampleBits != 16 || format.SampleRate != rate || format.Channels != channels
		|| output.Length != FrameCount * samplesPerFrame * channels * sizeof(short))
		throw new InvalidDataException($"Expected {channels} channel(s) and {FrameCount * samplesPerFrame} frames for {header}");
}
