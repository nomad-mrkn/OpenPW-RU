using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenRA;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Mods.Pw.Widgets.Logic;
using FS = OpenRA.FileSystem.FileSystem;

static class FirstRunSettingsSmoke
{
	const string DebugLog = "opw16-fluent.log";

	static int Main(string[] args)
	{
		if (args.Length != 4)
		{
			Console.Error.WriteLine("usage: FirstRunSettingsSmoke <mods-dir> <engine-dir> <support-dir> <patched-engine-source>");
			return 2;
		}

		var modsPath = Path.GetFullPath(args[0]);
		var enginePath = Path.GetFullPath(args[1]);
		Platform.OverrideEngineDir(enginePath);
		Platform.OverrideSupportDir(Directory.CreateDirectory(args[2]).FullName);
		Log.AddChannel("debug", DebugLog);
		var logOpen = true;

		try
		{
			CheckFirstRunDialog(modsPath, enginePath);
			CheckSettingsValues(modsPath, enginePath);
			CheckPersistedIdentities(args[2]);
			CheckPatchedWiring(args[3]);

			// The logging thread is a foreground thread: dispose it (which flushes) before reading
			// the log back with a share that tolerates the open channel writer.
			logOpen = false;
			Log.Dispose();
			var logPath = Path.Combine(Platform.LogDir, DebugLog);
			using (var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
			using (var reader = new StreamReader(stream))
			{
				var diagnostics = reader.ReadToEnd();
				if (diagnostics.Length != 0)
					throw new InvalidDataException(diagnostics);
			}

			Console.WriteLine("OPW16_RU_FIRST_RUN_SETTINGS PASS");
			return 0;
		}
		catch (Exception error)
		{
			if (logOpen)
				Log.Dispose();

			Console.Error.WriteLine(error);
			return 1;
		}
	}

	// The pre-conversion "Primitive Wars Game Files" dialog: the English base catalogs through the
	// production provider, then the Russian overlay that PwContentLogic loads for a Russian-first
	// distribution, and the explicit English control.
	static void CheckFirstRunDialog(string modsPath, string enginePath)
	{
		using var package = new OpenRA.FileSystem.Folder(Path.Combine(modsPath, "pw-content"));
		using var common = new OpenRA.FileSystem.Folder(Path.Combine(enginePath, "mods/common"));
		using var content = new OpenRA.FileSystem.Folder(Path.Combine(enginePath, "mods/common-content"));
		var files = new FS("pw-content", null, []);
		files.Mount(common, "common");
		files.Mount(content, "content");
		files.Mount(package, "pwcontent");

		var manifest = new Manifest("pw-content", package);
		FluentProvider.Initialize(manifest, files);
		Equal("en", manifest.FluentCulture);

		Environment.SetEnvironmentVariable("OPENPW_UI_LOCALE", null);
		PwContentLogic.LoadUiLocale(files);
		Equal("Primitive Wars Game Files", PwContentLogic.GetMessage("label-pw-content-title"));
		Equal("Browse...", PwContentLogic.GetMessage("button-pw-content-browse"));
		Equal("Install", PwContentLogic.GetMessage("button-pw-content-install"));
		Equal("Install Again", PwContentLogic.GetMessage("button-pw-content-reinstall"));
		Equal("Play", PwContentLogic.GetMessage("button-pw-content-play"));
		Equal("Quit", PwContentLogic.GetMessage("button-pw-content-quit"));
		Equal("OpenPW needs the art, sounds and maps of the original Primitive Wars (2001). Click Browse and choose the folder of your copy of the game: where it is installed, or a folder you copied the files of the CD into (the one holding the Jw2_*.trc files).",
			PwContentLogic.GetMessage("pw-content-not-found"));
		Equal("Found your copy of Primitive Wars. Click Install to convert its art, sounds, music and maps for OpenPW (it takes a minute or two).",
			PwContentLogic.GetMessage("pw-content-found"));
		Equal("The game files are installed. To convert them again, for example from another copy, choose its folder with Browse and click Install Again.",
			PwContentLogic.GetMessage("pw-content-installed"));
		Equal("Converting the game files...", PwContentLogic.GetMessage("pw-content-installing"));
		Equal("The conversion did not succeed.", PwContentLogic.GetMessage("pw-content-failed"));
		Equal("Converting the game files", PwContentLogic.GetMessage("pw-content-converting", "stage", "Converting the game files"));
		Equal("D:\\Games is not a Primitive Wars folder (missing: Jw2_11.TRC).",
			PwContentLogic.GetMessage("pw-content-not-game-folder", "folder", "D:\\Games", "missing", "Jw2_11.TRC"));
		Equal("Choose your Primitive Wars folder (the one holding the Jw2_*.trc files)",
			PwContentLogic.GetMessage("pw-content-browse-title"));

		// The launcher sets OPENPW_UI_LOCALE=ru when the caller leaves it unset: the dialog is then Russian.
		Environment.SetEnvironmentVariable("OPENPW_UI_LOCALE", "ru");
		PwContentLogic.LoadUiLocale(files);
		Equal("Файлы игры Primitive Wars", PwContentLogic.GetMessage("label-pw-content-title"));
		Equal("Выбрать папку…", PwContentLogic.GetMessage("button-pw-content-browse"));
		Equal("Установить", PwContentLogic.GetMessage("button-pw-content-install"));
		Equal("Установить снова", PwContentLogic.GetMessage("button-pw-content-reinstall"));
		Equal("Играть", PwContentLogic.GetMessage("button-pw-content-play"));
		Equal("Выход", PwContentLogic.GetMessage("button-pw-content-quit"));
		Equal("OpenPW нужны ресурсы, звуки и карты оригинальной Primitive Wars (2001). Нажмите «Выбрать папку» и укажите папку вашей копии игры: место, где она установлена, или папку, в которую вы скопировали файлы с диска (ту, где лежат файлы Jw2_*.trc).",
			PwContentLogic.GetMessage("pw-content-not-found"));
		Equal("Копия Primitive Wars найдена. Нажмите «Установить», чтобы преобразовать её ресурсы, звуки, музыку и карты для OpenPW (это займёт одну-две минуты).",
			PwContentLogic.GetMessage("pw-content-found"));
		Equal("Файлы игры установлены. Чтобы преобразовать их снова, например из другой копии, выберите её папку кнопкой «Выбрать папку» и нажмите «Установить снова».",
			PwContentLogic.GetMessage("pw-content-installed"));
		Equal("Преобразование файлов игры…", PwContentLogic.GetMessage("pw-content-installing"));
		Equal("Преобразование не удалось.", PwContentLogic.GetMessage("pw-content-failed"));
		Equal("Карты и объекты", PwContentLogic.GetMessage("pw-content-converting", "stage", "Карты и объекты"));
		Equal("D:\\Games — не папка Primitive Wars (отсутствуют: Jw2_11.TRC).",
			PwContentLogic.GetMessage("pw-content-not-game-folder", "folder", "D:\\Games", "missing", "Jw2_11.TRC"));
		Equal("Выберите папку Primitive Wars (ту, где лежат файлы Jw2_*.trc)",
			PwContentLogic.GetMessage("pw-content-browse-title"));

		// Keys the overlay leaves out stay English, and unknown keys stay raw.
		Equal("OpenPW Content Installer", PwContentLogic.GetMessage("mod-title"));
		Equal("opw16-smoke-missing", PwContentLogic.GetMessage("opw16-smoke-missing"));

		// An explicit English selection keeps the dialog English.
		Environment.SetEnvironmentVariable("OPENPW_UI_LOCALE", "en");
		PwContentLogic.LoadUiLocale(files);
		Equal("Primitive Wars Game Files", PwContentLogic.GetMessage("label-pw-content-title"));
		Equal("Browse...", PwContentLogic.GetMessage("button-pw-content-browse"));
		Equal("Converting the game files...", PwContentLogic.GetMessage("pw-content-installing"));

		files.UnmountAll();
	}

	// The three raw settings values through the production loader and the patched settings code:
	// None (zoom modifier), Joystick (scroll mode) and Modern (OpenGL profile).
	static void CheckSettingsValues(string modsPath, string enginePath)
	{
		var mods = new InstalledMods([Path.Combine(enginePath, "mods"), modsPath], []);
		var manifest = mods["pw"];
		using var creator = new ObjectCreator(manifest, mods);

		// The dedicated settings catalog is registered before the shared overlay, which stays last
		// as the pinned locale smoke requires.
		Equal("pw-ui|ui.ftl", manifest.FluentMessages.Last());
		if (manifest.FluentMessages.IndexOf("pw-ui|settings.ftl") < 0 ||
			manifest.FluentMessages.IndexOf("pw-ui|settings.ftl") > manifest.FluentMessages.IndexOf("pw-ui|ui.ftl"))
			throw new InvalidDataException("pw-ui|settings.ftl is not registered before pw-ui|ui.ftl.");

		CheckSettingsLocale(mods, manifest, creator, null, false);
		CheckSettingsLocale(mods, manifest, creator, "en", false);
		CheckSettingsLocale(mods, manifest, creator, "fr", false);
		CheckSettingsLocale(mods, manifest, creator, "ru", true);
	}

	static void CheckSettingsLocale(IReadOnlyDictionary<string, Manifest> mods, Manifest manifest, ObjectCreator creator, string locale, bool russian)
	{
		Environment.SetEnvironmentVariable("OPENPW_UI_LOCALE", locale);
		var files = new FS(manifest.Id, mods, []);
		try
		{
			var loader = creator.GetLoader<IFileSystemLoader>(manifest.FileSystem.Value, "filesystem");
			FieldLoader.Load(loader, manifest.FileSystem);
			loader.Mount(manifest, files, creator);
			FluentProvider.Initialize(manifest, files);

			// The unset locale keeps the game-side English default; the distribution launcher selects Russian.
			Equal(russian ? "Вступление" : "Intro", FluentProvider.GetMessage("button-main-menu-intro"));

			// Zoom modifier "None": the patched closed-dropdown label calls the production modifier display.
			Equal(russian ? "Нет" : "None", ModifiersExts.DisplayString(Modifiers.None));
			foreach (var (modifier, expected) in new[]
			{
				(Modifiers.Alt, russian ? "Alt" : "Alt"),
				(Modifiers.Ctrl, russian ? "Ctrl" : "Ctrl"),
				(Modifiers.Shift, russian ? "Shift" : "Shift"),
			})
				Equal(expected, ModifiersExts.DisplayString(modifier));

			// Scroll mode "Joystick": the patched label looks the value up in the production mapping.
			foreach (var (value, expected) in new[]
			{
				(MouseScrollType.Disabled, russian ? "Отключена" : "Disabled"),
				(MouseScrollType.Standard, russian ? "Обычная" : "Standard"),
				(MouseScrollType.Inverted, russian ? "Обратная" : "Inverted"),
				(MouseScrollType.Joystick, russian ? "Как джойстиком" : "Joystick"),
			})
				Equal(expected, FluentProvider.GetMessage(InputSettingsLogic.MouseScrollFluentKeys[value]));

			// OpenGL profile "Modern": the patched label and dropdown items use the new engine dictionary.
			foreach (var (value, expected) in new[]
			{
				(GLProfile.Automatic, russian ? "Автоматически" : "Automatic"),
				(GLProfile.ANGLE, "ANGLE"),
				(GLProfile.Modern, russian ? "Современный" : "Modern"),
				(GLProfile.Embedded, russian ? "Встроенный" : "Embedded"),
			})
				Equal(expected, FluentProvider.GetMessage(DisplaySettingsLogic.GLProfileFluentKeys[value]));

			if (russian)
			{
				// The named values resolve through the dedicated ru settings catalog as well.
				Equal("Современный", FluentProvider.GetMessage("options-gl-profile.modern"));
				Equal("Как джойстиком", FluentProvider.GetMessage("options-mouse-scroll-type.joystick"));
				Equal("Нет", FluentProvider.GetMessage("keycode-modifier.none"));
			}
		}
		finally
		{
			files.UnmountAll();
		}
	}

	// The display localization must not change what settings.yaml persists: raw enum names, both ways.
	static void CheckPersistedIdentities(string supportDir)
	{
		var defaults = new GameSettings();
		Equal(MouseScrollType.Joystick, defaults.MouseScroll);
		Equal(Modifiers.None, defaults.ZoomModifier);
		Equal(GLProfile.Automatic, new GraphicSettings().GLProfile);

		var file = Path.Combine(supportDir, "settings.yaml");
		File.WriteAllText(file,
			"Game:\n\tMouseScroll: Joystick\n\tZoomModifier: None\nGraphics:\n\tGLProfile: Modern\n");
		var settings = new Settings(file, new Arguments());
		Equal(MouseScrollType.Joystick, settings.Game.MouseScroll);
		Equal(Modifiers.None, settings.Game.ZoomModifier);
		Equal(GLProfile.Modern, settings.Graphics.GLProfile);

		settings.Game.MouseScroll = MouseScrollType.Inverted;
		settings.Game.ZoomModifier = Modifiers.Ctrl;
		settings.Graphics.GLProfile = GLProfile.Modern;
		settings.Save();
		var roundTrip = File.ReadAllText(file);
		Contains("MouseScroll: Inverted", roundTrip);
		Contains("ZoomModifier: Ctrl", roundTrip);
		Contains("GLProfile: Modern", roundTrip);
		if (roundTrip.Any(c => c > 0x7F))
			throw new InvalidDataException("settings.yaml contains non-ASCII text.");
	}

	// The built dropdown labels are wired to the production mappings by the engine patch.
	static void CheckPatchedWiring(string patchedEngine)
	{
		var input = File.ReadAllText(Path.Combine(patchedEngine,
			"OpenRA.Mods.Common/Widgets/Logic/Settings/InputSettingsLogic.cs"));
		Contains("mouseScrollDropdown.GetText = () => FluentProvider.GetMessage(MouseScrollFluentKeys[gameSettings.MouseScroll]);", input);
		Contains("zoomModifierDropdown.GetText = () => ModifiersExts.DisplayString(gameSettings.ZoomModifier);", input);

		var display = File.ReadAllText(Path.Combine(patchedEngine,
			"OpenRA.Mods.Common/Widgets/Logic/Settings/DisplaySettingsLogic.cs"));
		Contains("var glProfileLabel = new CachedTransform<GLProfile, string>(p => FluentProvider.GetMessage(GLProfileFluentKeys[p]));", display);
		Contains("var label = FluentProvider.GetMessage(GLProfileFluentKeys[o]);", display);

		var common = File.ReadAllText(Path.Combine(patchedEngine, "mods/common/fluent/common.ftl"));
		Contains("options-gl-profile =", common);
		Contains(".modern = Modern", common);
	}

	static void Equal<T>(T expected, T actual)
	{
		if (!EqualityComparer<T>.Default.Equals(expected, actual))
			throw new InvalidDataException($"Expected '{expected}', got '{actual}'.");
	}

	static void Contains(string expected, string text)
	{
		if (!text.Contains(expected, StringComparison.Ordinal))
			throw new InvalidDataException($"Missing '{expected}'.");
	}
}
