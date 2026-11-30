using System;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenRA;
using OpenRA.FileSystem;

static class ContentFallback
{
	// Replay the OPW-2 upstream Fluent check with a disposable content-mod fixture.
	public static void Check(string modPath, string enginePath)
	{
		const string key = "button-pw-content-browse";
		const string russian = "Выбрать папку…";
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");
		using var package = new Folder(modPath);
		using var common = new Folder(Path.Combine(enginePath, "mods/common"));
		using var content = new Folder(Path.Combine(enginePath, "mods/common-content"));
		var fs = new FileSystem("pw-content", null, []);
		fs.Mount(common, "common");
		fs.Mount(content, "content");
		fs.Mount(package, "pwcontent");

		var browse = MiniYaml.FromFile(Path.Combine(modPath, "content.yaml")).Single().Value
			.NodeWithKey("Children").Value.NodeWithKey("Background@PANEL").Value
			.NodeWithKey("Children").Value.NodeWithKey("Button@BROWSE_BUTTON").Value
			.NodeWithKey("Text").Value.Value;
		Equal(key, browse);
		var baseline = new Manifest("pw-content", package);
		FluentProvider.Initialize(baseline, fs);
		Equal("en", baseline.FluentCulture);
		Equal("Browse...", FluentProvider.GetMessage(key));

		var manifestPath = Path.Combine(modPath, "mod.yaml");
		var manifest = File.ReadAllText(manifestPath).ReplaceLineEndings("\n");
		const string english = "\tpwcontent|fluent/content.ftl\n";
		if (!manifest.Contains(english, StringComparison.Ordinal))
			throw new InvalidDataException("English catalog registration missing.");

		Directory.CreateDirectory(Path.Combine(modPath, "fluent/ru"));
		File.WriteAllText(Path.Combine(modPath, "fluent/ru/smoke.ftl"), $"{key} = {russian}\n");
		File.WriteAllText(manifestPath, manifest.Replace(english, english + "\tpwcontent|fluent/ru/smoke.ftl\n"));
		var registered = new Manifest("pw-content", package);
		FluentProvider.Initialize(registered, fs);
		Equal("en", registered.FluentCulture);
		Equal(russian, FluentProvider.GetMessage(key));
		Equal("Play", FluentProvider.GetMessage("button-pw-content-play"));
		Equal("opw2-smoke-missing", FluentProvider.GetMessage("opw2-smoke-missing"));
		Equal(russian, new OpenRA.FluentBundle("ru", registered.FluentMessages, fs).GetMessage(key));

		File.AppendAllText(manifestPath, "\nFluentCulture: ru\n");
		var attempted = new Manifest("pw-content", package);
		Equal("en", attempted.FluentCulture);
		if (!attempted.GlobalModData.ContainsKey("FluentCulture"))
			throw new InvalidDataException("Expected FluentCulture to remain unrecognized by Manifest.");

		Console.WriteLine("OPW-2 LOCALIZATION SMOKE PASS");
	}

	static void Equal(string expected, string actual)
	{
		if (expected != actual)
			throw new InvalidDataException($"Expected '{expected}', got '{actual}'.");
	}
}
