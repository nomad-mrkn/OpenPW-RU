using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA;
using OpenRA.FileFormats;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Graphics;
using OpenRA.Mods.Common.SpriteLoaders;
using OpenRA.Mods.Pw;
using OpenRA.Primitives;

const string Sheet = "units/authored.png";
const string Oversized = "units/oversized.png";
const string Ui = "chrome/authored.png";
Log.AddChannel("debug", null);
Log.AddChannel("perf", null);
var root = Path.GetFullPath(args.Single());
var content = Path.Combine(root, "Support", "Content", "pw");
var hd = Path.Combine(root, "hd");
var manifest = Path.Combine(hd, "manifest.json");
var inputPin = Path.Combine(root, "player-opw24-png-inputs.json");
var standardBytes = MakePng(9, 6, new() { ["Frame[0]"] = "2,1,3,3;1,-2", ["Frame[1]"] = "6,2,2,3;-2,1" });
var hdBytes = MakePng(36, 24, phase: 32);
foreach (var path in new[] { Sheet, Oversized, Ui })
{
	Write(Path.Combine(content, path), standardBytes);
	Write(Path.Combine(hd, path), hdBytes);
}

Write(manifest, JsonSerializer.SerializeToUtf8Bytes(new
{
	assets = new[] { Sheet, Oversized, Ui }.Select(path => new { path, input_sha256 = Hash(standardBytes), sha256 = Hash(hdBytes) })
}));
Write(inputPin, JsonSerializer.SerializeToUtf8Bytes(new
{
	records = new[] { Sheet, Oversized, Ui }.Select(path => new
	{
		path, sha256 = Hash(standardBytes), png_layout = "indexed-frames", width = path == Oversized ? 8192 : 9, height = path == Oversized ? 8192 : 6
	})
}));
var manifestHash = Hash(File.ReadAllBytes(manifest));
var inputHash = Hash(File.ReadAllBytes(inputPin));

Environment.SetEnvironmentVariable("OPENPW_HD_PACK", null);
var standard = new PwPngSheetLoader();
var stock = new PngSheetLoader();
var expected = Frames(stock, Sheet);
var unchanged = Frames(standard, Sheet);
Require(unchanged.Zip(expected).All(p => p.First.Size == p.Second.Size && p.First.Offset == p.Second.Offset && p.First.Data.SequenceEqual(p.Second.Data)),
	"The standard loader differs from stock PngSheet.");

var loader = new PwPngSheetLoader(root, manifestHash, inputHash);
var selected = Frames(loader, "content|" + Sheet);
Require(selected.Length == 2 && selected[0].Size == new Size(6, 6) && selected[1].Size == new Size(4, 6), "HD frame bounds differ.");
Require(selected[0].Data[0] == 40 && selected[0].Data[4] == 42 && selected[1].Data[0] == 56, "HD selection did not sample the pinned producer texels.");
var repeated = Frames(loader, Sheet);
Require(repeated != selected && repeated[0] == selected[0], "A second map did not reuse the verified HD frames.");
var tagged = Frames(stock, Sheet, MakePng(4, 1))[0];
byte[] tag = [173, 0, 171, 255];
tag.CopyTo(tagged.Data, 0);
var sample = new byte[8 * 2 * 4];
byte[] spill = [151, 21, 132, 255];
spill.CopyTo(sample, 8);
spill.CopyTo(sample, 16);
spill.CopyTo(sample, 24);
selected[0].Data.AsSpan(12, 4).CopyTo(sample.AsSpan(12, 4));
PwPngSheetLoader.RestoreTeamColors(tagged, sample);
Require(new[] { 0, 1, 8, 9 }.All(i => sample.AsSpan(i * 4, 4).SequenceEqual(tag)), "The HD owner tag differs from the standard color-shift input.");
Require(sample.AsSpan(8, 4).SequenceEqual(tagged.Data.AsSpan(4, 4)) && sample.AsSpan(16, 4).SequenceEqual(tagged.Data.AsSpan(8, 4)) &&
	sample.AsSpan(24, 4).SequenceEqual(spill),
	"Only the nearby color bleed should change.");
Require(sample.AsSpan(12, 4).SequenceEqual(selected[0].Data.AsSpan(12, 4)), "Adjacent non-team detail changed.");
Console.WriteLine("HD owner tags, adjacent bleed, unrelated details and verified frame reuse");
Require(Frames(loader, Oversized)[0].Size == expected[0].Size && Frames(loader, Ui)[0].Size == expected[0].Size,
	"An oversized or chrome sheet used the HD route.");

Reject(new PwPngSheetLoader(root, inputHash, inputHash), "manifest.json");
Reject(new PwPngSheetLoader(root, manifestHash, manifestHash), "player-opw24-png-inputs.json");
Require(Frames(loader, Sheet, MakePng(9, 6))[0].TextureScale == 1f, "Unpinned converted bytes used the HD route.");
Write(Path.Combine(hd, Sheet), standardBytes);
Require(Frames(loader, Sheet)[0].TextureScale == 1f, "Unpinned HD output used the HD route.");
Write(Path.Combine(hd, Sheet), hdBytes);

var filesystem = new FileSystem("pw", new Dictionary<string, Manifest>(), []);
filesystem.Mount(new Folder(content), "content");
using var sdCache = new SpriteCache(filesystem, [standard], 32, 32);
using var hdCache = new SpriteCache(filesystem, [loader], 32, 32);
var sdSequence = LoadSequence(sdCache);
var hdSequence = LoadSequence(hdCache);
Require(hdSequence.Bounds == sdSequence.Bounds && hdSequence.Scale == sdSequence.Scale, "HD sequence changed logical bounds or authored scale.");
for (var i = 0; i < 2; i++)
{
	var sdSprite = sdSequence.GetSprite(i);
	var hdSprite = hdSequence.GetSprite(i);
	Require(hdSprite.Size == sdSprite.Size && hdSprite.Offset == sdSprite.Offset && hdSprite.TextureScale == 0.5f,
		"HD sequence changed its logical size or anchor.");
	Require(hdSprite.Bounds.Size == new Size(2 * sdSprite.Bounds.Width, 2 * sdSprite.Bounds.Height), "HD atlas bounds failed to scale.");
}

Log.Dispose();
Console.WriteLine("OPW24_HD_RELEASE_PACK_INTEGRATION_FOCUSED PASS");

ISpriteFrame[] Frames(ISpriteLoader pngLoader, string path, byte[] data = null)
{
	using var stream = new MemoryStream(data ?? standardBytes);
	Require(pngLoader.TryParseSprite(stream, path, out var frames, out _), "Authored PNG did not load.");
	return frames;
}

void Reject(PwPngSheetLoader pngLoader, string pinName)
{
	try { Frames(pngLoader, Sheet); }
	catch (InvalidDataException ex) when (ex.Message.Contains(pinName, StringComparison.Ordinal)) { return; }
	throw new InvalidOperationException($"Incorrect {pinName} was accepted.");
}

static ISpriteSequence LoadSequence(SpriteCache cache)
{
	const string Yaml = "fixture:\n\tstand:\n\t\tFilename: units/authored.png\n\t\tLength: 2\n\t\tOffset: 2,-3,0\n\t\tFlipX: true\n\t\tScale: 0.5";
	// Only ModData.LoadScreen is used here. Leave it unset to exercise the CPU-only atlas path.
	var mod = (ModData)RuntimeHelpers.GetUninitializedObject(typeof(ModData));
	ISpriteSequenceLoader sequenceLoader = new DefaultSpriteSequenceLoader();
	var sequence = sequenceLoader.ParseSequences(mod, "fixture", cache, MiniYaml.FromString(Yaml, "fixture").Single())["stand"];
	cache.LoadReservations(mod);
	sequence.ResolveSprites(cache);
	return sequence;
}

static void Require(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}

static byte[] MakePng(int width, int height, Dictionary<string, string> metadata = null, int phase = 0)
{
	var pixels = new byte[width * height * 4];
	for (var y = 0; y < height; y++)
		for (var x = 0; x < width; x++)
		{
			var i = (y * width + x) * 4;
			pixels[i] = (byte)(phase + x);
			pixels[i + 1] = (byte)y;
			pixels[i + 3] = 255;
		}

	return new Png(pixels, SpriteFrameType.Rgba32, width, height, embeddedData: metadata).Save();
}

static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

static void Write(string path, byte[] bytes)
{
	Directory.CreateDirectory(Path.GetDirectoryName(path));
	File.WriteAllBytes(path, bytes);
}
