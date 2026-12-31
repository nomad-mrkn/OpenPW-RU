using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Platforms.Default;

// Run from repository root after make.cmd all. Never start the SDL window.
Log.AddChannel("perf", null);
try
{
	if (args is ["--scores"])
		CheckScoreFonts();
	else
		MeasureFonts();
}
finally
{
	Log.Dispose();
}

static void CheckScoreFonts()
{
	var labels = File.ReadLines("mods/pw/fluent/ru/ui.ftl").Where(line => line.StartsWith("pw-score-", StringComparison.Ordinal))
		.Select(line => line.Split(" = ", 2)).ToDictionary(parts => parts[0], parts => parts[1]);
	var headings = new[] { "product", "kill", "lost", "build", "ruin", "razing", "berry" }
		.Select(key => labels["pw-score-" + key]).ToArray();
	var next = labels["pw-score-continue"];
	var roles = MiniYaml.FromFile("mods/pw/mod.chrome.yaml").Single(n => n.Key == "Fonts").Value.ToDictionary();
	var platform = new DefaultPlatform();
	var fonts = new Dictionary<string, SpriteFont>();
	using var sheet = new SheetBuilder(SheetType.BGRA, 512);
	try
	{
		foreach (var name in new[] { "Regular", "Small", "Tiny", "MediumBold", "Bold", "TinyBold" })
		{
			var fields = roles[name].ToDictionary(v => v.Value);
			var data = File.ReadAllBytes(Path.Combine("engine/mods/common", fields["Font"].Split('|')[1]));
			fonts.Add(name, new SpriteFont(platform, name, data, int.Parse(fields["Size"], CultureInfo.InvariantCulture),
				int.Parse(fields["Ascender"], CultureInfo.InvariantCulture), 1f, sheet));
		}

		foreach (var (w, h, dpi) in new[] { (800, 600, 1f), (960, 540, 2f), (1024, 720, 1f), (1024, 720, 1.5f), (1920, 1080, 1f) })
		{
			foreach (var font in fonts.Values)
				font.SetScale(dpi);
			var scale = Math.Min(w / 800f, h / 600f);
			var heading = PwScoreFonts.Heading(fonts, headings, scale);
			var button = PwScoreFonts.Button(fonts, next, scale);
			var widest = headings.Max(text => heading.Measure(text).X);
			var caption = button.Measure(next).X;
			if (widest > (int)(49 * scale) || caption + 4 > (int)(126 * scale))
				throw new InvalidDataException($"Clipped score text at {w}x{h} @{dpi}: heading {widest}, button {caption}.");
			if (h >= 720 && (heading != fonts["Regular"] || button != fonts["MediumBold"]))
				throw new InvalidDataException($"Unnecessary font reduction at {w}x{h} @{dpi}.");
			Console.WriteLine($"PASS {w}x{h} @{dpi}: heading {widest}, button {caption}.");
		}
	}
	finally
	{
		foreach (var font in fonts.Values)
			font.Dispose();
	}
}

static void MeasureFonts()
{
	var roles = MiniYaml.FromFile("mods/pw/mod.chrome.yaml").Single(n => n.Key == "Fonts").Value.ToDictionary();
	var platform = new DefaultPlatform();
	Console.WriteLine("role,size,codepoint,width,height,left,top,advance,ink_width,ink_height,ink_count,alpha_sha256,ink_sha256");
	Console.Error.WriteLine("role,pair,left,right,width,delta");
	foreach (var role in new[] { "ResourceDigits", "OptionsAction", "BriefingBody", "Bold", "Small", "Tiny", "Regular" })
	{
		var fields = roles[role].ToDictionary(v => v.Value);
		var file = fields["Font"].Split('|');
		if (file.Length != 2 || file[0] != "common" || file[1] is not ("FreeSans.ttf" or "FreeSansBold.ttf"))
			throw new InvalidDataException($"Unexpected face for {role}.");

		var bytes = File.ReadAllBytes(Path.Combine("engine/mods/common", file[1]));
		var size = int.Parse(fields["Size"], CultureInfo.InvariantCulture);
		var ascender = int.Parse(fields["Ascender"], CultureInfo.InvariantCulture);
		using var face = platform.CreateFont(bytes);
		using var sheet = new SheetBuilder(SheetType.BGRA, 512);
		using var sprite = new SpriteFont(platform, role, bytes, size, ascender, 1f, sheet);
		foreach (var ch in "0123456789/ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyzАБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя")
		{
			var glyph = face.CreateGlyph(ch, size, 1f);
			var w = glyph.Size.Width;
			var h = glyph.Size.Height;
			if (w <= 0 || h <= 0 || glyph.Data?.Length != w * h || sprite.Measure(ch.ToString()).X != glyph.Advance)
				throw new InvalidDataException($"Invalid raster or advance for {role} U+{(int)ch:X4}.");

			var ink = Enumerable.Range(0, w * h).Where(i => glyph.Data[i] > 155).ToArray();
			var inkWidth = ink.Length == 0 ? 0 : ink.Max(i => i % w) - ink.Min(i => i % w) + 1;
			var inkHeight = ink.Length == 0 ? 0 : ink.Max() / w - ink.Min() / w + 1;
			var hash = Convert.ToHexString(SHA256.HashData(glyph.Data));
			// Binary row-major mask cropped to tight ink bounds for comparison with screenshot digits.
			var mask = new byte[inkWidth * inkHeight];
			if (ink.Length > 0)
			{
				var left = ink.Min(i => i % w);
				var top = ink.Min() / w;
				foreach (var p in ink)
					mask[(p / w - top) * inkWidth + p % w - left] = 1;
			}

			var inkHash = Convert.ToHexString(SHA256.HashData(mask));
			Console.WriteLine($"{role},{size},U+{(int)ch:X4},{w},{h},{glyph.Offset.X},{glyph.Offset.Y},{glyph.Advance},{inkWidth},{inkHeight},{ink.Length},{hash},{inkHash}");
		}

		foreach (var pair in new[] { "00", "10", "AV", "ОК", "Дэ" })
		{
			var left = sprite.Measure(pair[..1]).X;
			var right = sprite.Measure(pair[1..]).X;
			var width = sprite.Measure(pair).X;
			Console.Error.WriteLine($"{role},{pair},{left},{right},{width},{width - left - right}");
		}
	}
}
