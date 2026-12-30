using System;
using System.Text;
using OpenRA.Mods.Pw.AssetInstaller;

// Synthetic .chr row-length guard test (no original assets). The malformed row models the RU
// Wizard.chr group 1 frame 2 row 36 overrun: a declared row length (261) longer than the body.
const int Width = 4;
const int Height = 2;
const int BodySize = 8;
const int DeclaredLength = 261;

static byte[] MakeFrame(bool corrupt, int trailing)
{
	var frame = new byte[32 + BodySize + trailing];
	WriteInt32(frame, 0, Width);
	WriteInt32(frame, 4, Height);
	WriteInt32(frame, 8, -7);
	WriteInt32(frame, 12, 5);
	WriteInt32(frame, 16, 3);
	WriteInt32(frame, 24, BodySize);

	var body = 32;
	frame[body] = 3;
	frame[body + 1] = 0;
	frame[body + 2] = 1;
	frame[body + 3] = 2;
	frame[body + 4] = 3;
	var bad = corrupt ? DeclaredLength : 1;
	frame[body + 5] = (byte)(bad & 0xff);
	frame[body + 6] = (byte)(bad >> 8);
	frame[body + 7] = 4;
	for (var i = 0; i < trailing; i++)
		frame[body + BodySize + i] = (byte)(2 + (i % 3));

	return frame;
}

static void WriteInt32(byte[] data, int offset, int value)
{
	BitConverter.GetBytes(value).CopyTo(data, offset);
}

static byte[] Expected() => [1, 2, 3, 0, 4, 0, 0, 0];

static void Require(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

// 1. Direct frame decode: the corrupt row length must not read the trailing bytes outside the body.
foreach (var corrupt in new[] { false, true })
{
	var data = MakeFrame(corrupt, 300);
	var at = 0;
	var frame = ChrFile.ReadFrame(data, ref at);
	Require(at == 32 + BodySize, $"frame advance was {at}, expected {32 + BodySize}");
	Require(frame.Width == Width && frame.Height == Height, "frame dimensions changed");
	Require(frame.OffsetX == -7 && frame.OffsetY == 5 && frame.MirroredOffsetX == 3, "frame offsets changed");
	Require(frame.Pixels.AsSpan().SequenceEqual(Expected()), $"decoded pixels differ for corrupt={corrupt}");
}

// 2. Full synthetic CHR record (record + palette + one group-1 frame, no trailing bytes).
// Without the clamp the corrupt row reads past the array; with the guard it decodes cleanly.
foreach (var corrupt in new[] { false, true })
{
	var frame = MakeFrame(corrupt, 0);
	var record = new byte[ChrFile.RecordSize + 0x400 + frame.Length];
	WriteInt32(record, 0x2214 + 4 * 1, 1);
	frame.CopyTo(record, ChrFile.RecordSize + 0x400);
	var chr = new ChrFile(record);
	Require(chr.Frames[1].Count == 1, "synthetic CHR group 1 frame missing");
	Require(chr.Frames[1][0].Pixels.AsSpan().SequenceEqual(Expected()), $"CHR decoded pixels differ for corrupt={corrupt}");
	Require(chr.Int(0x2214 + 4 * 1) == 1, "synthetic CHR record header changed");
}

Console.WriteLine("OPW47R_CHR_ROW_GUARD PASS");
