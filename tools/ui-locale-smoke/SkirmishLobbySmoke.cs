using System;
using System.Collections.Generic;
using System.IO;
using OpenRA;
using OpenRA.Support;
using OpenRA.Mods.Common.Widgets;
using FS = OpenRA.FileSystem.FileSystem;

// The OPW-15 skirmish lobby check: resolves the lobby title, the Random faction, the bot slot
// values and the converted map display names through the production loader (PwFileSystemLoader
// mounts pw|fluent/<locale>), and exercises the patched engine's map display-name resolution
// (OpenRA.Game/Game.cs label-skirmish-game and OpenRA.Mods.Common/Widgets/MapDisplayNames.cs,
// both applied by tools/patches/openra-skirmish-lobby-locale.patch). Map metadata itself is
// never modified: a title or category without a catalog entry keeps its raw value, so map
// identities and the English control are preserved.
static class SkirmishLobbySmoke
{
	// The 18 skirmish maps a fresh conversion places in the lobby (AssetInstaller/Maps.cs reads
	// these titles from the map binaries; Categories: Conquest, Visibility: Lobby).
	static readonly (string Title, string Russian)[] LobbyMaps =
	[
		("(2) East-West", "(2) Восток-Запад"),
		("(2) Last War", "(2) Последняя война"),
		("(2) One VS One", "(2) Один на один"),
		("(2) Three Bridge", "(2) Три моста"),
		("(3) Dangerous Land", "(3) Опасная земля"),
		("(4) Clover", "(4) Клевер"),
		("(4) Dino Legend", "(4) Легенда динозавров"),
		("(4) Four Ways", "(4) Четыре пути"),
		("(4) Go over", "(4) Переправа"),
		("(4) Green Hill", "(4) Зелёный холм"),
		("(4) Jurassic Legend v2.0", "(4) Юрасская легенда v2.0"),
		("(4) Jurassic War", "(4) Юрасская война"),
		("(4) The X Cross", "(4) X-перекрёсток"),
		("(6) Diamond", "(6) Алмаз"),
		("(6) Dino Hunting", "(6) Охота на динозавров"),
		("(6) Dino Hunting Fixed", "(6) Охота на динозавров (исправленная)"),
		("(6) Hexa War", "(6) Шестиугольная война"),
		("(8) Jurassic World", "(8) Юрасский мир"),
	];

	public static void Check(string modPath, string enginePath, string supportDir)
	{
		modPath = Path.GetFullPath(modPath);
		enginePath = Path.GetFullPath(enginePath);
		Platform.OverrideEngineDir(enginePath);
		Platform.OverrideSupportDir(Directory.CreateDirectory(supportDir).FullName);

		var mods = new InstalledMods([Path.Combine(enginePath, "mods"), modPath], []);
		var manifest = mods["pw"];
		using var creator = new ObjectCreator(manifest, mods);

		CheckLocale(mods, manifest, creator, null, false);
		CheckLocale(mods, manifest, creator, "en", false);
		CheckLocale(mods, manifest, creator, "ru", true);

		Console.WriteLine("OPW15_RU_SKIRMISH_LOBBY PASS");
	}

	static void CheckLocale(InstalledMods mods, Manifest manifest, ObjectCreator creator, string locale, bool russian)
	{
		Environment.SetEnvironmentVariable("OPENPW_UI_LOCALE", locale);
		var files = new FS(manifest.Id, mods, []);
		try
		{
			var loader = creator.GetLoader<IFileSystemLoader>(manifest.FileSystem.Value, "filesystem");
			FieldLoader.Load(loader, manifest.FileSystem);
			loader.Mount(manifest, files, creator);
			FluentProvider.Initialize(manifest, files);

			// The lobby title (SERVER_NAME label): the patched Game.CreateLocalServer resolves
			// label-skirmish-game; the stock literal remains the fallback for mods without it.
			Equal(russian ? "Схватка" : "Skirmish Game", FluentProvider.GetMessage("label-skirmish-game"));

			// The Random faction and the bot slot values of the players tab (LobbyUtils resolves
			// these Fluent messages for the faction dropdown and the slot names).
			Equal(russian ? "Случайная" : "Random", FluentProvider.GetMessage("faction-random.name"));
			Equal(russian
				? "Случайная сторона\nПри начале игры будет выбрана случайная сторона."
				: "Random Faction\nA random faction will be chosen when the game starts.",
				FluentProvider.GetMessage("faction-random.description"));
			Equal(russian ? "Лёгкий бот" : "Easy AI", FluentProvider.GetMessage("bot-easy.name"));
			Equal(russian ? "Средний бот" : "Medium AI", FluentProvider.GetMessage("bot-medium.name"));
			Equal(russian ? "Бот кампании" : "Campaign AI", FluentProvider.GetMessage("bot-campaign.name"));

			// The named display cases of the lobby map panel and the map chooser (MAP_TITLE and
			// MAP_TYPE labels, the chooser's titles, filter and details).
			Equal(russian ? "(4) Юрасская легенда v2.0" : "(4) Jurassic Legend v2.0",
				MapDisplayNames.Title("(4) Jurassic Legend v2.0"));
			Equal(russian ? "Завоевание" : "Conquest", MapDisplayNames.Category("Conquest"));

			foreach (var (title, display) in LobbyMaps)
				Equal(russian ? display : title, MapDisplayNames.Title(title));

			// Untranslated metadata falls back to the raw value, so unmodified maps keep their names.
			Equal("Test: Unmapped", MapDisplayNames.Title("Test: Unmapped"));
			Equal("Unknown", MapDisplayNames.Category("Unknown"));
		}
		finally
		{
			files.UnmountAll();
		}
	}

	static void Equal(string expected, string actual)
	{
		if (expected != actual)
			throw new InvalidDataException($"Expected '{expected}', got '{actual}'.");
	}
}
