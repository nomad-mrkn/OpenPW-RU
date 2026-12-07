using System;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.FileFormats;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.AssetInstaller;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

partial class Program
{
	static void CheckP01Terrain(string gamePath, string mods, ModData mod)
	{
		const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

		var game = new GameFolder(gamePath);
		var archive = game.Archive("Jw2_06.trc");
		var entries = archive.Entries.SkipWhile(e => !e.Name.Equals("P01_S.MP3", StringComparison.OrdinalIgnoreCase))
			.Skip(1).TakeWhile(e => !e.Name.EndsWith("_S.MP3", StringComparison.OrdinalIgnoreCase)).ToArray();
		var source = Maps.Read(name => archive.Read(entries.Single(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Index));

		var modPath = Path.Combine(mods, "minimap");
		const string MapFolder = "maps/primitive-01";
		Directory.CreateDirectory(Path.Combine(modPath, MapFolder));
		var install = new InstallContext(game, modPath, modPath, false, false);
		using var folder = new Folder(Path.Combine(modPath, MapFolder));
		using (var template = new Map(mod, mod.DefaultTerrainInfo["TEST"], new Size(source.Width + 2, source.Height + 2)))
		{
			template.SetBounds(new PPos(1, 1), new PPos(source.Width, source.Height));
			template.Categories = ["Campaign"];
			template.Save(folder);
		}

		Maps.WriteTerrain(install, MapFolder, source);
		using var map = new Map(mod, folder);
		using var pngStream = folder.GetStream("map.png");
		var png = new Png(pngStream);
		if (png.Width != 96 || png.Height != 96 || png.Type != SpriteFrameType.Rgba32)
			throw new InvalidOperationException("Expected a 96 x 96 RGBA preview for P01");

		map.Sequences.LoadSprites();
		mod.MapCache.LoadMaps(mod);
		using var manager = new OrderManager(new EchoConnection());
		var world = (World)Activator.CreateInstance(typeof(World), PrivateInstance, null, [map, mod, manager, WorldType.Regular], null);
		var viewer = new Player(world, null, new PlayerReference { Name = "Local", Faction = "primitive", Color = Color.White }, world.SharedRandom);
		world.SetPlayers([viewer], viewer);
		var renderer = (WorldRenderer)Activator.CreateInstance(typeof(WorldRenderer), PrivateInstance, null, [mod, world], null);
		world.LoadComplete(renderer);
		world.Tick();

		var ui = mod.WidgetLoader.LoadWidget(new WidgetArgs
		{
			{ "modData", mod }, { "world", world }, { "worldRenderer", renderer },
		}, Ui.Root, "MINIMAP_FIXTURE");
		var radar = ui.Get<RadarWidget>("RADAR");
		viewer.Shroud.AddSource("p01-recon", Shroud.SourceType.Visibility, map.ProjectedCells.ToArray());
		world.Tick();
		for (var i = 0; i <= radar.AnimationLength; i++)
			radar.TickOuter();

		var sheet = (Sheet)typeof(RadarWidget).GetField("radarSheet", PrivateInstance).GetValue(radar);
		var raster = sheet.GetData();
		var samples = new[] { ("Ground", 12, 20, 74, 81, 16), ("Upland", 66, 70, 49, 52, 8), ("Water", 86, 56, 66, 85, 66) };
		var matches = true;
		foreach (var (label, x, y, red, green, blue) in samples)
		{
			var uv = new MPos(map.Bounds.Left + x, map.Bounds.Top + y);
			if (!viewer.Shroud.IsVisible(uv))
				throw new InvalidOperationException($"{label} is outside fully visible terrain");

			var offset = (y * png.Width + x) * png.PixelStride;
			var previewRgb = (png.Data[offset], png.Data[offset + 1], png.Data[offset + 2]);
			var ink = BitConverter.ToUInt32(raster, 4 * ((uv.V + map.MapSize.Height) * sheet.Size.Width + uv.U));
			var radarRgb = ((byte)(ink >> 16), (byte)(ink >> 8), (byte)ink);
			var expected = ((byte)red, (byte)green, (byte)blue);
			matches &= previewRgb == expected && radarRgb == expected && ink >> 24 == 255;
			Console.WriteLine($"{label} ({x},{y}) expected {expected} preview {previewRgb} radar {radarRgb}");
		}

		if (!matches)
			throw new InvalidOperationException("P01 preview and radar must both match stock RGB");

		Console.WriteLine("OPW40_P01_TERRAIN_COLOR_REPAIR_FOCUSED PASS");
	}
}
