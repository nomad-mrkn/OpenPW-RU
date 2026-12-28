using System;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenRA;
using OpenRA.FileFormats;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Primitives;
using OpenRA.Support;
using FS = OpenRA.FileSystem.FileSystem;

var game = Path.GetFullPath(args[0]);
Platform.OverrideEngineDir(game);
Platform.OverrideSupportDir(Path.Combine(game, "Support"));
var mods = new InstalledMods([Path.Combine(game, "mods")], []);
var manifest = mods["pw"];
using var creator = new ObjectCreator(manifest, mods);

try
{
	CheckLocale("ru", "Первобытные", "Эльфы", "Кампания — {0}", "Миссия");
	CheckLocale("en", "Primitive", "Elf", "{0} Campaign", "Mission");
	Console.WriteLine("INC028_CAMPAIGN_FLUENT PASS");
	return 0;
}
catch (Exception error)
{
	Console.Error.WriteLine(error);
	return 1;
}

void CheckLocale(string locale, string primitive, string elf, string title, string mission)
{
	Environment.SetEnvironmentVariable("OPENPW_UI_LOCALE", locale);
	var files = new FS(manifest.Id, mods, []);
	try
	{
		var loader = creator.GetLoader<IFileSystemLoader>(manifest.FileSystem.Value, "filesystem");
		FieldLoader.Load(loader, manifest.FileSystem);
		loader.Mount(manifest, files, creator);
		FluentProvider.Initialize(manifest, files);

		foreach (var (race, expected) in new[] { ("primitive", primitive), ("elf", elf) })
		{
			var localizedRace = FluentProvider.GetMessage("button-campaign-" + race);
			Equal(string.Format(CultureInfo.InvariantCulture, title, expected),
				FluentProvider.GetMessage("label-campaign-missions", "race", localizedRace));
			Equal(expected, localizedRace);
			Equal(mission + " 1", FluentProvider.GetMessage("button-campaign-mission", "number", 1));
			Equal(mission + " 12", FluentProvider.GetMessage("button-campaign-mission", "number", 12));
		}

		if (locale == "ru")
			CheckAtlas(files);
	}
	finally
	{
		files.UnmountAll();
	}
}

static void CheckAtlas(IReadOnlyFileSystem files)
{
	const string config = "pw|chrome/campaign-select.yaml";
	using var yaml = files.Open(config);
	var collection = FieldLoader.Load<ChromeProvider.Collection>(MiniYaml.FromStream(yaml, config).Single().Value);
	using var png = files.Open(collection.Image);
	var atlas = new Png(png);
	var regions = PwCampaignAtlas.ReadRegions(atlas, collection.Regions);
	// Changing the UI locale does not change the installed campaign artwork.
	if (regions["elf"].Width == 65)
	{
		Equal(new Rectangle(1377, 0, 65, 33), regions["elf"]);
		Equal(new Rectangle(156, 601, 155, 39), regions["tyr-disabled"]);
		Equal(new Rectangle(312, 601, 141, 33), regions["demon"]);
		Equal(new Rectangle(880, 601, 85, 35), regions["exit"]);
		Equal(new Rectangle(1224, 601, 459, 385), regions["pic-0"]);
	}
	else
	{
		Equal(new Rectangle(1377, 0, 113, 33), regions["elf"]);
		Equal(new Rectangle(312, 601, 155, 39), regions["tyr-disabled"]);
		Equal(new Rectangle(468, 601, 141, 33), regions["demon"]);
		Equal(new Rectangle(1036, 601, 110, 35), regions["exit"]);
		Equal(new Rectangle(1480, 601, 459, 385), regions["pic-0"]);
	}

	// The checked-in layout describes the narrow English artwork. Reproduce its shelf occupancy.
	var rgba = new byte[atlas.Width * atlas.Height * 4];
	var english = collection.Regions.Where(r => !r.Key.StartsWith("area-", StringComparison.Ordinal)).ToArray();
	foreach (var (_, bounds) in english)
		for (var y = bounds.Top; y < bounds.Bottom; y++)
			for (var x = bounds.Left; x < bounds.Right; x++)
				rgba[4 * (y * atlas.Width + x) + 3] = 255;

	var englishAtlas = new Png(rgba, SpriteFrameType.Rgba32, atlas.Width, atlas.Height);
	var englishRegions = PwCampaignAtlas.ReadRegions(englishAtlas, collection.Regions);
	foreach (var (name, bounds) in english)
		Equal(bounds, englishRegions[name]);

	Console.WriteLine("INC028_CAMPAIGN_ATLAS PASS");
}

static void Equal<T>(T expected, T actual)
{
	if (!Equals(expected, actual))
		throw new InvalidDataException($"Expected '{expected}', got '{actual}'.");
}
