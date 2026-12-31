using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using OpenRA;

static class BriefingLocale
{
	const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
	static int failures;

	static void Set(string field, string locale, string source)
	{
		var bundle = (FluentBundle)Activator.CreateInstance(typeof(FluentBundle), locale, source,
			new Action<object>(error => throw new InvalidDataException(error.ToString())));
		typeof(FluentProvider).GetField(field, PrivateStatic).SetValue(null, bundle);
	}

	static void Check(string label, string expected, string actual)
	{
		var ok = string.Equals(expected, actual, StringComparison.Ordinal);
		if (!ok)
			failures++;
		Console.WriteLine($"{(ok ? "PASS" : "FAIL")}\t{label}\t{(actual == null ? "fallback" : string.IsNullOrWhiteSpace(actual) ? "blank" : "localized")}");
	}

	sealed record Package(string Name) : OpenRA.FileSystem.IReadOnlyPackage
	{
		public IEnumerable<string> Contents => throw new NotSupportedException();
		public Stream GetStream(string filename) => throw new NotSupportedException();
		public bool Contains(string filename) => throw new NotSupportedException();
		public OpenRA.FileSystem.IReadOnlyPackage OpenPackage(string filename, OpenRA.FileSystem.FileSystem context) =>
			throw new NotSupportedException();
		public void Dispose() { }
	}

	static void CheckMenu(string catalogRoot)
	{
		const string Header = "Stage\nTitle: Synthetic\nObjective: Hold";
		const string Source = "#0\r\nFirst [word]\r\nsecond line\r\n\r\nLast line";
		const string Intro = "briefing-0.png|";
		var converter = typeof(OpenRA.Mods.Pw.AssetInstaller.Campaign);
		var pages = (List<(int Picture, string Text)>)converter.GetMethod("Pages", PrivateStatic).Invoke(null, [Source]);
		var page = pages.Single().Text;
		var paragraphs = converter.GetMethod("StoryParagraphs", PrivateStatic).Invoke(null, [Source]);
		var messages = converter.GetMethod("BriefingFtl", PrivateStatic).Invoke(null, ["P01", Header, paragraphs]).ToString();
		Set("mapFluentBundle", "en", messages + "objective = Hold\n");
		var briefing = FluentProvider.GetMessage("pw-campaign-briefing");
		Check("menu-converter", Header + "\n\nFirst word second line\n\nLast line", briefing);
		var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(page))).ToLowerInvariant();
		var method = Assembly.Load("OpenRA.Mods.Common").GetType("OpenRA.Mods.Common.Widgets.Logic.GameInfoLogic", true)
			.GetMethod("CampaignText", PrivateStatic);

		var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
		map.RequiresMod = "pw";
		map.Categories = ["Campaign"];
		map.Visibility = MapVisibility.MissionSelector;
		void Rules(string body, string header = Header, bool extra = false, string index = "0")
		{
			var items = new List<MiniYamlNode> { new(index, body.Replace("\n", "\\n")) };
			if (extra)
				items.Add(new MiniYamlNode("1", "briefing-1.png|Extra"));
			var trait = new MiniYamlNode("PwBriefing", null, [
				new MiniYamlNode("Header", header.Replace("\n", "\\n")),
				new MiniYamlNode("Pages", null, items)]);
			map.RuleDefinitions = new MiniYaml(null, [new MiniYamlNode("world", null, [trait])]);
		}

		string Menu() => (((string, string, string))method.Invoke(null, [map])).Item3;
		string Catalog(string locale) => File.ReadAllText(Path.Combine(catalogRoot, locale, "briefing.ftl")) + "\n" +
			File.ReadAllText(Path.Combine(catalogRoot, locale, "ui.ftl"));
		var russian = Catalog("ru");
		var english = Catalog("en");
		foreach (var tribe in new[] { "primitive", "elf", "demon", "tyrano" })
		{
			var mission = tribe + "-01";
			var key = "pw-briefing-" + mission;
			Set("modFluentBundle", "ru", russian);
			var mod = OpenRA.MapCache.UnknownMap;
			if (!mod.TryGetMessage(key + ".map-id", out var uid) || !mod.TryGetMessage(key + ".story-sha256", out var pin) ||
				!mod.TryGetMessage(key + ".story", out var story) || string.IsNullOrWhiteSpace(story) ||
				!mod.TryGetMessage(key, out var title) || pin.Length != 64 || uid.Length != 40)
				throw new InvalidDataException(key);

			void Identify(string name, string id)
			{
				typeof(Map).GetProperty("Package").SetValue(map, name == null ? null : new Package(name));
				typeof(Map).GetProperty("Uid").SetValue(map, id);
			}

			Identify(mission, uid);
			Rules(Intro + page);
			var original = title + briefing[Header.Length..];
			var expected = title + "\n\n" + story;
			Check(mission + "-real-pin-rejects-synthetic", original, Menu());

			// Bind only this test bundle to the synthetic page. Never edit the tracked catalog.
			var fixture = russian.Replace(pin, digest);
			Set("modFluentBundle", "ru", fixture);
			Check(mission + "-paired-body", expected, Menu());
			Set("modFluentBundle", "en", english);
			Check(mission + "-english", null, Menu());
			Set("modFluentBundle", "ru", fixture);
			Identify(mission, new string('0', 40));
			Check(mission + "-wrong-id", null, Menu());
			Identify(mission + "-copy", uid);
			Check(mission + "-renamed", null, Menu());
			Identify(mission, uid);
			Rules(Intro + page.Replace("word\nsecond", "word second"));
			Check(mission + "-reflowed-page", original, Menu());
			Rules(Intro + page, extra: true);
			Check(mission + "-extra-page", original, Menu());
			Rules(Intro + page, index: "1");
			Check(mission + "-wrong-index", original, Menu());
			Rules("briefing-1.png|" + page);
			Check(mission + "-wrong-image", original, Menu());
			Rules(Intro + page);
			if (tribe != "tyrano")
				continue;

			foreach (var (label, suffix) in new[] { ("changed", "First word second line\n\nLast edit"),
				("rewrapped", "First word\nsecond line\n\nLast line"), ("space", "First  word second line\n\nLast line"),
				("paragraphs", "First word second line Last line") })
			{
				Set("mapFluentBundle", "en", "objective = Hold\npw-campaign-briefing =\n    " +
					(Header + "\n\n" + suffix).Replace("\n", "\n    ") + "\n");
				Check("menu-" + label, title + "\n\n" + suffix, Menu());
			}

			Set("mapFluentBundle", "en", "objective = Hold\npw-campaign-briefing =\n    " + Header.Replace("\n", "\n    ") + "\n");
			Check("menu-header-only", title, Menu());
			Rules(Intro + page, Header.Replace("Title:", "Caption:"));
			Set("mapFluentBundle", "en", messages.Replace("Title:", "Caption:") + "objective = Hold\n");
			Check("menu-changed-title-key", original, Menu());
			var other = Header.Replace("Title:", "\u041d\u0430\u0437\u0432\u0430\u043d\u0438\u0435:")
				.Replace("Objective:", "\u0426\u0435\u043b\u044c:");
			Rules(Intro + page, other);
			Set("mapFluentBundle", "ru", messages.Replace("Title:", "\u041d\u0430\u0437\u0432\u0430\u043d\u0438\u0435:")
				.Replace("Objective:", "\u0426\u0435\u043b\u044c:") + "objective = Hold\n");
			Check("menu-russian-source", null, Menu());
			Rules(Intro + page);
			Set("mapFluentBundle", "en", messages + "objective = Edited\n");
			Check("menu-edited-objective", null, Menu());
			Set("mapFluentBundle", "en", messages + "objective = Hold\n" + key + " = Spoof\n    .story-sha256 = " + digest + "\n    .story = Spoof\n");
			Set("modFluentBundle", "ru", russian.Replace(".story-sha256", ".unused-digest"));
			Check("menu-map-cannot-pin", original, Menu());
			Set("modFluentBundle", "ru", fixture.Replace(".story =", ".unused-story ="));
			Check("menu-map-cannot-translate", original, Menu());
			Set("modFluentBundle", "ru", fixture);
			map.Visibility = MapVisibility.Lobby;
			Check("menu-lobby", null, Menu());
			map.Visibility = MapVisibility.MissionSelector;
			map.Categories = ["Campaign", "Custom"];
			Check("menu-custom-category", null, Menu());
			map.Categories = ["Campaign"];
			map.RequiresMod = "other";
			Check("menu-other-mod", null, Menu());
			map.RequiresMod = "pw";
			Identify(null, uid);
			Check("menu-no-package", null, Menu());
		}
	}

	static void CheckPictures(Type widget)
	{
		var method = widget.GetMethod("UseIllustration", PrivateStatic);
		var directory = Directory.CreateTempSubdirectory();
		try
		{
			using var package = new OpenRA.FileSystem.Folder(directory.FullName);
			var path = Path.Combine(directory.FullName, "briefing-pictures.txt");
			void Expect(string label, bool expected)
			{
				var actual = (bool)method.Invoke(null, [package]);
				if (actual != expected)
					failures++;
				Console.WriteLine($"{(actual == expected ? "PASS" : "FAIL")}\t{label}\t{actual}");
			}

			Expect("pictures-missing", true);
			File.WriteAllText(path, "0\n");
			Expect("pictures-map", false);
			using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
				Expect("pictures-locked", true);
			Expect("pictures-unlocked", false);
			File.WriteAllText(path, "0\n1\n");
			Expect("pictures-both", true);
			File.WriteAllText(path, "1\n");
			Expect("pictures-initial-one", true);
		}
		finally
		{
			directory.Delete(true);
		}
	}

	static int Main(string[] args)
	{
		var widget = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "OpenRA.Mods.Pw.dll"))
			.GetType("OpenRA.Mods.Pw.Widgets.PwBriefingWidget", true);
		Log.AddChannel("debug", null);
		try
		{
			CheckPictures(widget);
		}
		finally
		{
			Log.Dispose();
		}

		var method = widget.GetMethod("LocalizeLabels", PrivateStatic);
		(string Header, string Continue) Labels(string mission, string uid, string header = "Title: Custom") =>
			((string, string))method.Invoke(null, [mission, uid, header]);

		const string Name = "sample-01";
		const string Id = "0123456789abcdef0123456789abcdef01234567";
		const string Other = "1123456789abcdef0123456789abcdef01234567";
		const string Fixture = "pw-briefing-sample-01 = Mod title\n    .map-id = " + Id + "\npw-briefing-continue = Continue\n";
		const string MapMessages = "pw-briefing-sample-01 = Stale title\n    .map-id = " + Other + "\npw-briefing-continue = Stale label\n";
		Set("mapFluentBundle", "en", MapMessages);
		Set("modFluentBundle", "en", Fixture);
		Check("known", "Mod title", Labels(Name, Id).Header);
		Check("other-uid", null, Labels(Name, Other).Header);
		Check("missing-uid", null, Labels(Name, null).Header);
		Check("empty-uid", null, Labels(Name, "").Header);
		Check("no-package", null, Labels(null, Id).Header);
		Check("no-marker", null, Labels(Name, Id, "Custom text").Header);
		Check("caption", "Continue", Labels(Name, Other).Continue);
		Set("modFluentBundle", "en", "pw-briefing-sample-01 = Unpinned\n");
		Check("map-cannot-pin-mod", null, Labels(Name, Other).Header);
		Check("no-mod-caption", null, Labels(Name, Other).Continue);
		Set("modFluentBundle", "en", "unrelated = unrelated\n");
		Check("stale-map", null, Labels(Name, Other).Header);
		Check("stale-caption", null, Labels(Name, Other).Continue);
		Set("modFluentBundle", "en", Fixture.Replace("Mod title", "{ \"   \" }").Replace("Continue", "{ \"   \" }"));
		Check("blank-header", null, Labels(Name, Id).Header);
		Check("blank-caption", null, Labels(Name, Id).Continue);

		var localize = widget.GetMethod("LocalizeStory", PrivateStatic);
		string Story(string mission, string uid, string text) =>
			(string)localize.Invoke(null, [mission, uid, text]);

		const string Legacy = "2123456789abcdef0123456789abcdef01234567";
		const string FlatId = "3123456789abcdef0123456789abcdef01234567";
		const string Page = "First\nline";
		const string Flat = "First line";
		static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
		var catalog = Fixture.Replace("\npw-briefing-continue",
			$"\n    .legacy-map-id = {Legacy}\n    .flat-map-id = {FlatId}\n    .flat-story-sha256 = {Digest(Flat)}" +
			$"\n    .story-sha256 = {Digest(Page)}\n    .story = Первая строка\npw-briefing-continue");
		Set("modFluentBundle", "ru", catalog);
		foreach (var (version, id, page) in new[] { ("current", Id, Page), ("legacy", Legacy, Page), ("flat", FlatId, Flat) })
		{
			Check(version + "-header", "Mod title", Labels(Name, id).Header);
			Check(version + "-crawl", "Первая строка", Story(Name, id, page));
			Check(version + "-edited", page + "!", Story(Name, id, page + "!"));
		}

		Check("unknown-crawl", Page, Story(Name, Other, Page));
		Check("flat-wrong-page", Page, Story(Name, FlatId, Page));
		Check("legacy-wrong-page", Flat, Story(Name, Legacy, Flat));
		Check("current-wrong-page", Flat, Story(Name, Id, Flat));

		foreach (var id in new[] { Id, Legacy })
		{
			Set("modFluentBundle", "ru", catalog.Replace(FlatId, id));
			Check($"ambiguous-header-{id}", null, Labels(Name, id).Header);
			Check($"ambiguous-story-{id}", Page, Story(Name, id, Page));
			Check($"ambiguous-flat-{id}", Flat, Story(Name, id, Flat));
		}

		Set("mapFluentBundle", "ru", catalog);
		Set("modFluentBundle", "ru", catalog.Replace(".flat-story-sha256", ".unused"));
		Check("map-cannot-supply-flat-digest", Flat, Story(Name, FlatId, Flat));
		Set("modFluentBundle", "ru", catalog.Replace(".story-sha256", ".unused"));
		Check("map-cannot-supply-legacy-digest", Page, Story(Name, Legacy, Page));
		Set("modFluentBundle", "ru", catalog.Replace(".story =", ".unused ="));
		Check("map-cannot-supply-story", Flat, Story(Name, FlatId, Flat));

		foreach (var locale in new[] { "ru", "en" })
		{
			var path = Path.Combine(args[0], locale);
			Set("modFluentBundle", locale, File.ReadAllText(Path.Combine(path, "briefing.ftl")) + "\n" +
				File.ReadAllText(Path.Combine(path, "ui.ftl")));
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var tribe in new[] { "primitive", "elf", "demon", "tyrano" })
			{
				for (var number = 1; number <= 12; number++)
				{
					var mission = FormattableString.Invariant($"{tribe}-{number:00}");
					var key = "pw-briefing-" + mission;
					var uid = Id;
					string title = null;
					if (locale == "ru")
					{
						if (!FluentProvider.TryGetMessage(key + ".map-id", out uid) || uid.Length != 40 ||
							!uid.All(char.IsAsciiHexDigitLower) || !seen.Add(uid) ||
							!FluentProvider.TryGetMessage(key + ".story-sha256", out var hash) || hash.Length != 64 ||
							!hash.All(char.IsAsciiHexDigitLower) ||
							!FluentProvider.TryGetMessage(key, out title) || string.IsNullOrWhiteSpace(title))
							throw new InvalidDataException(key);

						foreach (var suffix in new[] { "-title", "-objective", ".menu-title", ".story" })
							if (!FluentProvider.TryGetMessage(key + suffix, out var value) ||
								!value.Any(c => c >= '\u0400' && c <= '\u04ff') || value.Any(char.IsAsciiLetter))
								throw new InvalidDataException(key + suffix);

						foreach (var suffix in new[] { ".legacy-map-id", ".flat-map-id" })
						{
							if (!FluentProvider.TryGetMessage(key + suffix, out var previous) || previous.Length != 40 ||
								!previous.All(char.IsAsciiHexDigitLower) || !seen.Add(previous))
								throw new InvalidDataException(key + suffix);

							Check(mission + suffix, title, Labels(mission, previous).Header);
						}

						if (!FluentProvider.TryGetMessage(key + ".flat-story-sha256", out var flatHash) ||
							flatHash.Length != 64 || !flatHash.All(char.IsAsciiHexDigitLower))
							throw new InvalidDataException(key + ".flat-story-sha256");
					}
					else if (FluentProvider.TryGetMessage(key + ".map-id", out _) ||
						FluentProvider.TryGetMessage(key + ".story", out _))
						throw new InvalidDataException(key);

					Check($"{locale}-{mission}", title, Labels(mission, uid).Header);
					Check($"{locale}-{mission}-copy", null, Labels(mission, Other).Header);
					foreach (var root in args.Skip(1))
					{
						var folder = Path.Combine(root, mission);
						if (!Directory.Exists(folder))
							throw new DirectoryNotFoundException(folder);

						using var package = new OpenRA.FileSystem.Folder(folder);
						var mapId = Map.ComputeUID(package);
						var line = File.ReadLines(Path.Combine(folder, "map.yaml"))
							.Single(l => l.TrimStart().StartsWith("0: briefing-0.png|", StringComparison.Ordinal));
						var source = OpenRA.Mods.Pw.Traits.PwBriefingInfo.Unescape(line.Split('|', 2)[1]);
						var expected = source;
						if (locale == "ru" && !FluentProvider.TryGetMessage(key + ".story", out expected))
							throw new InvalidDataException(key);

						Check($"{locale}-{mission}-{mapId}", expected, Story(mission, mapId, source));
					}
					Check($"{locale}-{mission}-button", locale == "ru" ? "Продолжить" : null, Labels(mission, uid).Continue);
				}
			}
		}

		CheckMenu(args[0]);
		return failures == 0 ? 0 : 1;
	}
}
