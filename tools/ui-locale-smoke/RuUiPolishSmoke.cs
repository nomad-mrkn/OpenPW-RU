using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Linguini.Syntax.Ast;
using Linguini.Syntax.Parser;
using OpenRA;
using OpenRA.FileSystem;
using FS = OpenRA.FileSystem.FileSystem;

static class RuUiPolishSmoke
{
	public static void CheckGame(FS files, bool russian)
	{
		const string rulesPath = "pw|fluent/rules.ftl";
		using var reader = new StreamReader(files.Open(rulesPath));
		var rules = new LinguiniParser(reader).Parse();
		var stock = new FluentBundle("en", ImmutableArray.Create(rulesPath), files);
		var names = rules.Entries.OfType<AstMessage>()
			.Where(message => message.Id.Name.ToString().StartsWith("actor-", StringComparison.Ordinal))
			.Where(message => message.Attributes.Any(attribute => attribute.Id.Name.ToString() == "name"))
			.Select(message => message.Id.Name + ".name")
			.ToArray();
		if (names.Length == 0)
			throw new InvalidDataException("No actor names found in the rules catalog.");

		foreach (var key in names)
		{
			var name = FluentProvider.GetMessage(key);
			if (russian)
			{
				if (name == stock.GetMessage(key) || !name.Any(c => c >= 'А' && c <= 'я'))
					throw new InvalidDataException($"Missing Russian actor name for {key}: {name}.");
			}
			else
				Equal(stock.GetMessage(key), name);
		}

		Check("actor-primitive-buildman.name", "BuildMan", "Строитель");
		Check("actor-tyrano-twinrhamphos.name", "TwinRhamphos", "Дино-разведчик");
		Check("actor-elf-redelf.name", "RedElf", "Алый эльф");
		Check("actor-demon-imp.name", "Imp", "Бес");
		Check("actor-wild-dilophosaurus.name", "Dilophosaurus", "Дилофозавр");
		Check("pw-default-player-name", "Commander", "Командир");
		Check("pw-map-category-campaign", "Campaign", "Кампания");
		Check("pw-mission-objective-primary", "Primary", "Главная");
		Check("pw-mission-objective-speaker", "Objective", "Задание");
		Check("pw-system-message-label", "Battlefield Control", "Командование");
		Console.WriteLine($"Checked {names.Length} actor names (locale: {Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE") ?? "unset"}).");

		void Check(string key, string en, string ru) => Equal(russian ? ru : en, FluentProvider.GetMessage(key));
	}

	public static void CheckContent(string modsPath, string enginePath)
	{
		using var package = new Folder(Path.Combine(modsPath, "pw-content"));
		using var common = new Folder(Path.Combine(enginePath, "mods/common"));
		using var content = new Folder(Path.Combine(enginePath, "mods/common-content"));
		var files = new FS("pw-content", null, []);
		files.Mount(common, "common");
		files.Mount(content, "content");
		files.Mount(package, "pwcontent");
		var manifest = new Manifest("pw-content", package);
		FluentProvider.Initialize(manifest, files);
		var russian = new FluentBundle("en", ImmutableArray.Create("pwcontent|fluent/ru/content.ftl"), files);
		foreach (var (id, description) in new[]
		{
			("tilesets", "Копирование наборов ландшафта"),
			("objects", "Преобразование объектов карт"),
			("maps", "Преобразование карт для сражений"),
			("campaign", "Преобразование миссий кампаний"),
			("units", "Преобразование отрядов и зданий"),
			("chrome", "Подготовка графики интерфейса"),
			("audio", "Подготовка звуков интерфейса"),
			("effects", "Подготовка эффектов и звуков оружия"),
			("music", "Подготовка музыки"),
		})
		{
			var stage = russian.GetMessage("pw-content-stage-" + id);
			Equal(description, russian.GetMessage("pw-content-converting", ["stage", stage]));
		}
	}

	static void Equal(string expected, string actual)
	{
		if (expected != actual)
			throw new InvalidDataException($"Expected '{expected}', got '{actual}'.");
	}
}
