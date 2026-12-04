using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Linguini.Syntax.Ast;
using Linguini.Syntax.Parser;
using OpenRA;
using OpenRA.Support;
using FS = OpenRA.FileSystem.FileSystem;

if (args[0] == "--source-checksums")
{
	SourceChecksums.Print(args[1]);
	return 0;
}

if (args[0] == "--skirmish-lobby")
{
	SkirmishLobbySmoke.Check(args[1], args[2], args[3]);
	return 0;
}

if (args[0] == "--content-fallback")
{
	ContentFallback.Check(args[1], args[2]);
	return 0;
}

var modPath = Path.GetFullPath(args[0]);
var enginePath = Path.GetFullPath(args[1]);
Platform.OverrideEngineDir(enginePath);
Platform.OverrideSupportDir(Directory.CreateDirectory(args[2]).FullName);

var mods = new InstalledMods([Path.Combine(enginePath, "mods"), modPath], []);
var manifest = mods["pw"];
using var creator = new ObjectCreator(manifest, mods);
var extended = args.Length == 6;
var polish = args.Length == 4 && args[3] == "--ru-ui-polish";
var debugLog = Path.Combine(Platform.LogDir, "fluent-check.log");
var logOpen = extended;
if (logOpen)
	Log.AddChannel("debug", "fluent-check.log");

try
{
	Equal("pw-ui|ui.ftl", manifest.FluentMessages.Last());
	CheckLocale(null, false);
	CheckLocale("en", false);
	CheckLocale("fr", false);
	CheckLocale("ru", true);
	if (polish)
		RuUiPolishSmoke.CheckContent(modPath, enginePath);
	if (extended)
	{
		logOpen = false;
		Log.Dispose();
		using var stream = new FileStream(debugLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using var reader = new StreamReader(stream);
		var errors = reader.ReadToEnd();
		if (errors.Length != 0)
			throw new InvalidDataException(errors);
	}

	Console.WriteLine("OPW2_FORK_RU_UI_SMOKE PASS");
	if (polish)
	{
		Console.WriteLine("OPW25D_RU_UI_LOCALE_FOCUSED PASS");
		Console.WriteLine("OPW25D_RELEASE_NAMES_FOCUSED PASS");
	}
	return 0;
}
catch (Exception error)
{
	if (logOpen)
		Log.Dispose();

	Console.Error.WriteLine(error);
	return 1;
}

void CheckLocale(string locale, bool russian)
{
	Environment.SetEnvironmentVariable("OPENPW_UI_LOCALE", locale);
	var files = new FS(manifest.Id, mods, []);
	try
	{
		var loader = creator.GetLoader<IFileSystemLoader>(manifest.FileSystem.Value, "filesystem");
		FieldLoader.Load(loader, manifest.FileSystem);
		loader.Mount(manifest, files, creator);
		FluentProvider.Initialize(manifest, files);

		Equal(russian ? "Вступление" : "Intro", FluentProvider.GetMessage("button-main-menu-intro"));
		Equal(russian ? "Настройки" : "Settings", FluentProvider.GetMessage("button-settings-title"));
		Equal(russian ? "Туман войны" : "Fog of War", FluentProvider.GetMessage("checkbox-fog-of-war.label"));
		Equal(russian ? "Казармы (ягоды: 20)" : "Казармы (20 berries)",
			FluentProvider.GetMessage("tooltip-slot", "name", "Казармы", "cost", 20));
		Equal("Manage Content", FluentProvider.GetMessage("button-main-menu-content"));
		Equal("OpenPW", FluentProvider.GetMessage("mod-title"));
		Equal("opw2-smoke-unknown", FluentProvider.GetMessage("opw2-smoke-unknown"));

	if (polish)
		RuUiPolishSmoke.CheckGame(files, russian);
	if (!russian)
			return;

		var english = new Dictionary<string, AstMessage>();
		foreach (var path in manifest.FluentMessages.SkipLast(1))
			foreach (var message in ReadCatalog(files, path))
				english[message.Id.Name.ToString()] = message;

		var translated = new HashSet<string>();
		foreach (var message in ReadCatalog(files, manifest.FluentMessages.Last()))
		{
			var id = message.Id.Name.ToString();
			if (!translated.Add(id) || !english.TryGetValue(id, out var original))
				throw new InvalidDataException($"Unexpected Russian Fluent key {id}.");

			Equal(Signature(original), Signature(message));
		}

		Console.WriteLine($"Checked {translated.Count} Russian messages against their English definitions.");
		if (extended)
			EngineCoverage.Check(manifest, files, args[3], args[4], args[5]);
	}
	finally
	{
		files.UnmountAll();
	}
}

static AstMessage[] ReadCatalog(FS files, string path)
{
	using var reader = new StreamReader(files.Open(path));
	var resource = new LinguiniParser(reader).Parse();
	if (resource.Errors.Count != 0)
		throw new InvalidDataException($"Fluent parse error in {path}: {resource.Errors[0].Message}");

	return resource.Entries.OfType<AstMessage>().ToArray();
}

static string Signature(AstMessage message)
{
	return $"{message.Id.Name}:{Variables(message.Value)}|" + string.Join("|", message.Attributes
		.Select(attribute => $"{attribute.Id.Name}:{Variables(attribute.Value)}").Order(StringComparer.Ordinal));
}

static string Variables(Pattern pattern)
{
	if (pattern == null)
		return "(no value)";

	return string.Join(",", pattern.Elements.OfType<Placeable>()
		.Select(element => element.Expression).OfType<VariableReference>()
		.Select(variable => variable.Id.Name.ToString()).Distinct().Order(StringComparer.Ordinal));
}

static void Equal(string expected, string actual)
{
	if (expected != actual)
		throw new InvalidDataException($"Expected '{expected}', got '{actual}'.");
}
