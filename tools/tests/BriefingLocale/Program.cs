using System;
using System.IO;
using System.Reflection;
using OpenRA;

static class BriefingLocale
{
	static readonly BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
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

	static int Main(string[] args)
	{
		var widget = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "OpenRA.Mods.Pw.dll"))
			.GetType("OpenRA.Mods.Pw.Widgets.PwBriefingWidget", true);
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

		foreach (var locale in new[] { "ru", "en" })
		{
			var path = Path.Combine(args[0], locale);
			Set("modFluentBundle", locale, File.ReadAllText(Path.Combine(path, "briefing.ftl")) + "\n" +
				File.ReadAllText(Path.Combine(path, "ui.ftl")));
			foreach (var tribe in new[] { "primitive", "elf", "demon", "tyrano" })
			{
				var mission = tribe + "-01";
				var key = "pw-briefing-" + mission;
				var uid = Id;
				string title = null;
				if (locale == "ru")
				{
					if (!FluentProvider.TryGetMessage(key + ".map-id", out uid) || uid.Length != 40 ||
						!FluentProvider.TryGetMessage(key, out title) || string.IsNullOrWhiteSpace(title))
						throw new InvalidDataException(key);
				}

				Check($"{locale}-{mission}", title, Labels(mission, uid).Header);
				Check($"{locale}-{mission}-copy", null, Labels(mission, Other).Header);
				Check($"{locale}-{mission}-button", locale == "ru" ? "Продолжить" : null, Labels(mission, uid).Continue);
			}
		}

		return failures == 0 ? 0 : 1;
	}
}
