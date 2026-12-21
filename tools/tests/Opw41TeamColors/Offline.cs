using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenRA;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Pw;
using OpenRA.Mods.Pw.AssetInstaller;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Traits.Render;
using OpenRA.Primitives;
using static OpenRA.Mods.Pw.Traits.PwTeamColors;

static class Offline
{
	const string Fixture = "units/team-color-index-fixture.png";
	const string PaletteName = "playerFixture";
	const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

	static void Main(string[] args)
	{
		// Slow asset imports can emit perf events even without a running game.
		Platform.OverrideLogDir(Path.Combine(args[1], "logs"));
		Log.AddChannel("perf", "perf.log");
		try
		{
			CheckImport(args);
		}
		finally
		{
			Log.Dispose();
		}

		Console.WriteLine("OPW41_TEAM_COLORS_REPAIR_FOCUSED PASS");
	}

	static void CheckImport(string[] args)
	{
		var (inputs, content, game, mod, alternateArchive) = (args[0], args[1], args[2], args[3], args[4]);
		Directory.CreateDirectory(content);
		var profile = new Profile();
		var campaignRgb = ReadCampaign(inputs, profile);
		var radarRgb = ReadRadar(inputs, profile);
		File.WriteAllText(Path.Combine(content, ProfileFile), JsonSerializer.Serialize(profile));

		var loader = new PwPngSheetLoader();
		StartupHook.CheckArchives(loader, [Path.Combine(game, "Jw2_09.trc"), alternateArchive]);
		foreach (var warning in PwContent.Run(game, content, mod, [Stages.All.Single(s => s.Name == "units")], false, false))
			Console.WriteLine(warning);

		var chr = new ChrFile(new TrcArchive(Path.Combine(game, "Jw2_09.trc")).Read(0));
		var basePalette = Units.ConvertPalette(chr.Palette);
		var frame = new ChrFile.Frame { Width = 256, Height = 1, OffsetX = -7, OffsetY = 5, Pixels = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray() };
		var frames = new List<(ChrFile.Frame Frame, bool Mirrored)> { (frame, false), (frame, true) };
		var baseSheet = Units.Sheet(frames, basePalette);
		WriteSheet(content, Fixture, baseSheet);
		foreach (var (owner, ramp) in profile.Campaign)
		{
			var bound = Units.BindTeamPalette(basePalette, ramp);
			var variant = Units.Sheet(frames, bound);
			WriteSheet(content, Profile.VariantPath(Fixture, ramp), variant);
			CheckPixels(loader, Fixture, baseSheet, variant, campaignRgb[owner]);
		}

		CheckSequence(content, mod, profile, campaignRgb);
		CheckRadar(profile, radarRgb);
	}

	static Dictionary<string, uint[]> ReadCampaign(string inputs, Profile profile)
	{
		using var evidence = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(inputs, "campaign-comparison.json")));
		var source = evidence.RootElement.GetProperty("comparisons");
		var slotColors = (string[])typeof(Campaign).GetField("Colors", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
		var expected = new Dictionary<string, uint[]>();
		foreach (var name in new[] { "Primitive", "Demon" })
		{
			var rows = source.GetProperty(name).EnumerateArray().OrderBy(r => r.GetProperty("chr_palette_index").GetInt32()).ToArray();
			var slot = rows[0].GetProperty("stock_owner_slot").GetInt32();
			Check(slot == (name == "Primitive" ? 0 : 2), name + " stock owner slot");
			Check(rows.Length == 10, name + " shade count");
			for (var i = 0; i < rows.Length; i++)
				Check(rows[i].GetProperty("stock_owner_slot").GetInt32() == slot &&
					rows[i].GetProperty("chr_palette_index").GetInt32() == 245 + i &&
					!rows[i].GetProperty("exact_match").GetBoolean(), name + " authenticated shade coverage");

			var owner = "ff" + slotColors[slot].ToLowerInvariant();
			profile.Campaign.Add(owner, rows.Select(row => ReadWord(row.GetProperty("native_word"))).ToArray());
			expected.Add(owner, rows.Select(row => ReadRgb(row.GetProperty("native_rgb"))).ToArray());
		}

		Console.WriteLine("Campaign evidence binds both native owners and all 20 RGB565 words");
		return expected;
	}

	static Dictionary<(bool Viewer, bool Building), uint> ReadRadar(string inputs, Profile profile)
	{
		using var evidence = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(inputs, "radar-comparison.json")));
		var expected = new Dictionary<(bool, bool), uint>();
		foreach (var row in evidence.RootElement.GetProperty("comparisons").EnumerateArray())
		{
			var viewer = row.GetProperty("relationship").GetString() == "viewer";
			var building = row.GetProperty("marker_class").GetString() == "building";
			var stock = row.GetProperty("stock");
			var samples = stock.ValueKind == JsonValueKind.Array ? stock.EnumerateArray().ToArray() : [stock];
			var source = samples[0];
			var word = ReadWord(source.GetProperty("rgb565"));
			var rgb = ReadRgb(source.GetProperty("rgb"));
			Check(samples.All(sample => ReadWord(sample.GetProperty("rgb565")) == word &&
				ReadRgb(sample.GetProperty("rgb")) == rgb), "repeat radar word and RGB");

			if (!viewer)
			{
				var owner = row.GetProperty("candidate").GetProperty("owner").GetString();
				if (!profile.Skirmish.TryGetValue(owner, out var markers))
					profile.Skirmish.Add(owner, markers = new ushort[2]);
				markers[building ? 1 : 0] = word;
			}

			expected.Add((viewer, building), rgb);
		}

		return expected;
	}

	static void CheckPixels(ISpriteLoader loader, string name, byte[] original, byte[] painted, uint[] expected)
	{
		using var originalStream = new MemoryStream(original);
		using var paintedStream = new MemoryStream(painted);
		Check(loader.TryParseSprite(originalStream, name, out var controls, out var standard), "base PNG loads");
		Check(loader.TryParseSprite(paintedStream, "team-colors/" + name, out var variants, out var native), "variant PNG loads");
		var controlFrames = standard.Get<OpenRA.Mods.Common.SpriteLoaders.PngSheetMetadata>().Metadata;
		var variantFrames = native.Get<OpenRA.Mods.Common.SpriteLoaders.PngSheetMetadata>().Metadata;
		Check(controlFrames.SequenceEqual(variantFrames), "frame metadata and anchors preserved");
		for (var f = 0; f < 2; f++)
		{
			for (var index = 0; index < 256; index++)
			{
				var pixel = f == 0 ? index : 255 - index;
				var reference = index is >= 245 and <= 254 ? expected[index - 245] : Pixel(controls[f].Data, pixel);
				Check(Pixel(variants[f].Data, pixel) == reference, $"palette index {index}, mirrored {f == 1}");
			}

			Check((Pixel(variants[f].Data, f == 0 ? 0 : 255) >> 24) == 0, "transparent index");
			Check(Pixel(variants[f].Data, f == 0 ? 1 : 254) == 0x80000000, "shadow index");
		}
	}

	static void CheckSequence(string content, string modPath, Profile profile, Dictionary<string, uint[]> campaignRgb)
	{
		var files = new OpenRA.FileSystem.FileSystem("pw", null, []);
		files.Mount(new Folder(content), "content");
		var mod = (ModData)RuntimeHelpers.GetUninitializedObject(typeof(ModData));
		mod.ModFiles = files;
		using var cache = new SpriteCache(files, [new PwPngSheetLoader()], 512, 512);
		ISpriteSequenceLoader sequenceLoader = new PwTeamSpriteSequenceLoader();
		var fixture = Parse("fixture", Fixture, 2);
		var actual = new[] { ("primitive", "primitive-buildman", "stand"), ("demon", "demon-skeleton", "stand"),
			("primitive", "primitive-sanctuary", "make"), ("demon", "demon-tomb", "make") }
			.Select(item => ReadSequence(item.Item1, item.Item2, item.Item3)).ToArray();
		cache.LoadReservations(mod);
		fixture.ResolveSprites(cache);
		foreach (var sequence in actual)
			sequence.ResolveSprites(cache);

		var hardware = (HardwarePalette)RuntimeHelpers.GetUninitializedObject(typeof(HardwarePalette));
		typeof(HardwarePalette).GetField("indices", Instance).SetValue(hardware, new Dictionary<string, int> { { PaletteName, 0 } });
		typeof(HardwarePalette).GetField("colorShiftBuffer", Instance).SetValue(hardware, new float[8]);
		hardware.SetColorShift(PaletteName, 1, 1, 1, 0.834f, 0.846f);
		var palette = new PaletteReference(PaletteName, 0, null, hardware);
		for (var f = 0; f < 2; f++)
		{
			var sprite = fixture.GetSprite(f);
			var source = new SpriteRenderable(sprite, new WPos(100, 200, 300), new WVec(4, 6, 8),
				17, palette, 1.5f, 0.5f, new Vector3(0.9f, 0.8f, 0.7f), TintModifiers.IgnoreWorldTint, true, new WAngle(32));
			Check(ReferenceEquals(source, PwTeamColorSprites.Bind([source], PaletteName, 0).Single()), "unmapped owner");
			foreach (var owner in profile.Campaign.Keys)
			{
				var bound = (SpriteRenderable)PwTeamColorSprites.Bind([source], PaletteName, Convert.ToUInt32(owner, 16)).Single();
				var rendered = PwTeamColorSprites.GetSprite(bound);
				Check(bound.Palette == null && rendered.Offset == sprite.Offset && rendered.Size == sprite.Size &&
					bound.Pos == source.Pos && bound.Offset == source.Offset && bound.ZOffset == source.ZOffset &&
					bound.Alpha == source.Alpha && bound.Tint == source.Tint && bound.TintModifiers == source.TintModifiers &&
					bound.IsDecoration == source.IsDecoration, "render state preserved and native RGB bypasses color shift");
				for (var index = 245; index <= 254; index++)
				{
					var offset = f == 0 ? index : 255 - index;
					var sheetData = rendered.Sheet.GetData();
					var pixel = rendered.Bounds.Y * rendered.Sheet.Size.Width + rendered.Bounds.X + offset;
					Check(Pixel(sheetData, pixel, true) == campaignRgb[owner][index - 245], $"atlas slot {owner}/{index}/{f}");
				}
			}
		}

		foreach (var sequence in actual)
		{
			foreach (var facing in new[] { WAngle.Zero, new WAngle(640) })
				Check(PwTeamSpriteSequenceLoader.Variants.TryGetValue(sequence.GetSprite(0, facing), out var variants) &&
					variants.Count == 2, "generated unit or building sequence binds both owner variants");
		}
		Console.WriteLine("Importer, sheet loader, both frame directions and actor sprite routing pass");

		ISpriteSequence Parse(string image, string path, int count)
		{
			var yaml = MiniYaml.FromString($"{image}:\n\tprobe:\n\t\tFilename: {path}\n\t\tLength: {count}\n", image);
			return sequenceLoader.ParseSequences(mod, "JUNGLE", cache, yaml.Single())["probe"];
		}

		ISpriteSequence ReadSequence(string race, string image, string name)
		{
			var path = Path.Combine(modPath, "sequences", race + ".yaml");
			var yaml = MiniYaml.FromString(File.ReadAllText(path), path).Single(node => node.Key == image);
			var selected = new MiniYamlNode(image, new MiniYaml(null, yaml.Value.Nodes.Where(node => node.Key == "Defaults" || node.Key == name)));
			return sequenceLoader.ParseSequences(mod, "JUNGLE", cache, selected)[name];
		}
	}

	static void CheckRadar(Profile profile, Dictionary<(bool Viewer, bool Building), uint> expected)
	{
		var lobby = Color.FromArgb(0xff4879da);
		var stance = Color.FromArgb(0xffff0000);
		var opponent = profile.Skirmish.Single().Key;
		foreach (var ((viewer, building), rgb) in expected)
			Check(RadarInk(viewer, false, false, !viewer, opponent, default, lobby, lobby, building, profile) == rgb,
				$"native radar marker viewer {viewer}, building {building}");

		Check(expected[(false, false)] != expected[(false, true)], "opponent mobile and building markers differ");
		foreach (var building in new[] { false, true })
		{
			Check(RadarInk(false, false, false, false, opponent, default, lobby, lobby, building, profile) == lobby.ToArgb(), "ally lobby color");
			Check(RadarInk(false, false, false, true, opponent, default, lobby, stance, building, profile) == stance.ToArgb(), "stance override");
			Check(RadarInk(false, false, false, true, "Multi7", default, lobby, lobby, building, profile) == lobby.ToArgb(), "unmapped slot lobby color");
			Check(RadarInk(false, false, true, true, "Demon", Color.FromArgb(0xff20c020), lobby, lobby, building, profile) ==
				(building ? 0xffef3821u : 0xffef5129u), "existing P01 opponent radar colors");
		}

		Console.WriteLine("Four authenticated radar roles and lobby, stance and campaign fallbacks pass");
	}

	static void WriteSheet(string content, string path, byte[] bytes)
	{
		var output = Path.Combine(content, path);
		Directory.CreateDirectory(Path.GetDirectoryName(output));
		File.WriteAllBytes(output, bytes);
	}

	static ushort ReadWord(JsonElement value) => Convert.ToUInt16(value.GetString()[2..], 16);
	static uint ReadRgb(JsonElement value) => Color.FromArgb(value[0].GetByte(), value[1].GetByte(), value[2].GetByte()).ToArgb();
	static uint Pixel(byte[] data, int pixel, bool bgra = false)
	{
		var i = 4 * pixel;
		return Color.FromArgb(data[i + 3], data[i + (bgra ? 2 : 0)], data[i + 1], data[i + (bgra ? 0 : 2)]).ToArgb();
	}

	static void Check(bool check, string message)
	{
		if (!check)
			throw new InvalidOperationException(message);
	}
}
