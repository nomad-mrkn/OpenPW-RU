using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using OpenRA;
using OpenRA.FileSystem;
using OpenRA.Traits;
using FS = OpenRA.FileSystem.FileSystem;

// Proves the converted campaign maps localize through the production loading path, offline:
//
//   <engine-path> <mods-path> <support-dir> <content-root> <expectations.json>
//
// The expectations file names the mission browser group and, per map folder, the map title and the
// briefing's rendered lines. The support dir is the game Support folder whose Content/pw is the
// converted <content-root>. The harness mounts the pw mod exactly as the game does
// (PwFileSystemLoader, OPENPW_UI_LOCALE defaults to English), then for each map opens the folder
// package the way MapCache does, reads map.yaml the way MapPreview does, and resolves
// MissionData.Briefing the way every briefing surface does: the mod bundle first (which must not
// shadow it), then the map's own bundle built from map.yaml's FluentMessages, where an indented
// line is one line and a blank line a paragraph break. WidgetUtils.WrapText splits the resolved
// message on '\n', so the expected lines are the lines the briefing renders.

sealed class Expectations
{
	public string Check13 { get; set; }
	public string Check14 { get; set; }
	public string MissionsGroup { get; set; }
	public List<string> MissionFolders { get; set; }
	public List<MapExpectation> Maps { get; set; }
}

sealed class MapExpectation
{
	public string Folder { get; set; }
	public string Title { get; set; }
	public List<string> BriefingLines { get; set; }
}

static class CampaignSmoke
{
	const string BriefingKey = "pw-campaign-briefing";

	static int Main(string[] args)
	{
		if (args.Length != 5)
		{
			Console.Error.WriteLine("usage: CampaignSmoke <engine-path> <mods-path> <support-dir> <content-root> <expectations.json>");
			return 1;
		}

		// The messages under check are Cyrillic; pipes get UTF-8 whatever the console codepage is.
		Console.OutputEncoding = System.Text.Encoding.UTF8;

		var enginePath = Path.GetFullPath(args[0]);
		Platform.OverrideEngineDir(enginePath);
		Platform.OverrideSupportDir(Directory.CreateDirectory(args[2]).FullName);
		var content = Path.GetFullPath(args[3]);
		var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
		var expectations = JsonSerializer.Deserialize<Expectations>(File.ReadAllText(args[4]), options);

		// The mod's own catalogs, as the game mounts them.
		var mods = new InstalledMods([Path.Combine(enginePath, "mods"), Path.GetFullPath(args[1])], []);
		var manifest = mods["pw"];
		using var creator = new ObjectCreator(manifest, mods);
		var files = new FS(manifest.Id, mods, []);
		var loader = creator.GetLoader<IFileSystemLoader>(manifest.FileSystem.Value, "filesystem");
		FieldLoader.Load(loader, manifest.FileSystem);
		loader.Mount(manifest, files, creator);
		FluentProvider.Initialize(manifest, files);

		// The mission browser's group (mods/pw/mod.content.yaml, Missions: content|missions/pw.yaml).
		List<MiniYamlNode> missions;
		using (var stream = files.Open("content|missions/pw.yaml"))
			missions = MiniYaml.FromStream(stream, "missions/pw.yaml").ToList();

		Check("campaign group order", $"{expectations.MissionsGroup},Elf Campaign,Demon Campaign,Tyrano Campaign",
			string.Join(",", missions.Select(group => group.Key)));
		var group = missions[0];
		Check("mission folders", string.Join(",", expectations.MissionFolders),
			string.Join(",", group.Value.Nodes.Select(n => n.Key)));
		var races = new[] { "elf", "demon", "tyrano" };
		for (var i = 0; i < races.Length; i++)
			Check($"{races[i]} mission folders", string.Join(",", Enumerable.Range(1, 12).Select(n => $"{races[i]}-{n:00}")),
				string.Join(",", missions[i + 1].Value.Nodes.Select(n => n.Key)));

		foreach (var expected in expectations.Maps)
		{
			using var package = new Folder(Path.Combine(content, "maps", expected.Folder));
			var mapFiles = new MapFiles(package);
			Dictionary<string, MiniYaml> yaml;
			using (var stream = package.GetStream("map.yaml"))
				yaml = new MiniYaml(null, MiniYaml.FromStream(stream, $"{expected.Folder}:map.yaml")).ToDictionary();

			// The browser list and the in-game info (objectives) window header.
			Check($"{expected.Folder} title", expected.Title, yaml["Title"].Value);
			var categories = FieldLoader.GetValue<ImmutableArray<string>>("Categories", yaml["Categories"].Value);
			Check($"{expected.Folder} categories", "Campaign", string.Join(",", categories));
			Check($"{expected.Folder} objectives header", "Campaign: " + expected.Title,
				categories.FirstOrDefault() + ": " + yaml["Title"].Value);

			// MissionData.Briefing references the map's own message, listed in map.yaml's FluentMessages.
			var world = yaml["Rules"].ToDictionary()["world"].ToDictionary();
			var missionData = world["MissionData"].ToDictionary();
			Check($"{expected.Folder} briefing reference", BriefingKey, missionData["Briefing"].Value);
			var fluentFiles = FieldLoader.GetValue<ImmutableArray<string>>("value", yaml["FluentMessages"].Value);
			Check($"{expected.Folder} fluent catalog", "map.ftl", string.Join(",", fluentFiles));

			// MapPreview.SetCustomRules builds the map's bundle from the listed files.
			var errors = new List<string>();
			var bundle = new FluentBundle(manifest.FluentCulture, fluentFiles, mapFiles, null, e => errors.Add(e.Message));
			Check($"{expected.Folder} fluent parse errors", "", string.Join("; ", errors));

			// MapPreview.TryGetMessage: the mod bundle first (a shadowing message would win over the map's) ...
			if (FluentProvider.TryGetMessage(BriefingKey, out var shadowed))
				throw new InvalidOperationException($"{expected.Folder}: the mod catalog shadows {BriefingKey}: {shadowed}");

			// ... then the map's own.
			if (!bundle.TryGetMessage(BriefingKey, out var briefing))
				throw new InvalidOperationException($"{expected.Folder}: {BriefingKey} did not resolve");

			Check($"{expected.Folder} briefing", string.Join("\n", expected.BriefingLines), briefing);
			if (briefing.Contains("\\n"))
				throw new InvalidOperationException($"{expected.Folder}: the briefing renders a literal \\n");
		}

		Console.WriteLine($"{expectations.Check13} PASS");
		Console.WriteLine($"{expectations.Check14} PASS");
		return 0;
	}

	static void Check(string what, string expected, string actual)
	{
		if (!string.Equals(expected, actual, StringComparison.Ordinal))
			throw new InvalidOperationException($"{what}:\n  expected: {expected}\n  actual:   {actual}");
	}

	// The map's files as MapPreview exposes them (IReadOnlyFileSystem): the package's own contents;
	// the map's catalog never reaches outside it.
	sealed class MapFiles : IReadOnlyFileSystem
	{
		readonly IReadOnlyPackage package;

		public MapFiles(IReadOnlyPackage package)
		{
			this.package = package;
		}

		public Stream Open(string filename)
		{
			var stream = TryOpenOrNull(filename);
			if (stream == null)
				throw new FileNotFoundException($"`{filename}` was not found in this map");

			return stream;
		}

		public bool TryGetPackageContaining(string path, out IReadOnlyPackage containingPackage, out string filename)
		{
			containingPackage = null;
			filename = null;
			return false;
		}

		public bool TryOpen(string filename, out Stream stream)
		{
			stream = TryOpenOrNull(filename);
			return stream != null;
		}

		public bool Exists(string filename) => package.Contains(filename);

		public bool IsExternalFile(string filename) => false;

		Stream TryOpenOrNull(string filename) => package.Contains(filename) ? package.GetStream(filename) : null;
	}
}
