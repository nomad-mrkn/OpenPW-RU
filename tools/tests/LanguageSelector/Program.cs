using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using OpenRA;
using OpenRA.GameRules;
using OpenRA.Graphics;
using OpenRA.Platforms.Null;
using OpenRA.Widgets;

const string Locale = "OPENPW_UI_LOCALE";
const string DefaultLocale = "OPENPW_UI_LOCALE_DEFAULT";
const string RestartProbe = "--after-restart";
Console.OutputEncoding = Encoding.UTF8;
var engine = Path.GetFullPath(args[0]);
var afterRestart = args.Contains(RestartProbe);
var support = Path.TrimEndingDirectorySeparator(Directory.CreateDirectory(args[2]).FullName);
if (afterRestart)
	Equal(support, Path.TrimEndingDirectorySeparator(Path.GetFullPath(new Arguments(args[4..]).GetValue("Engine.SupportDir", null))));

Platform.OverrideEngineDir(engine);
Platform.OverrideSupportDir(support);
Platform.OverrideLogDir(afterRestart ? Path.Combine(support, "restart-logs") : support);
Log.AddChannel("debug", "language-selector.log");
Log.AddChannel("perf", "perf.log");
Log.AddChannel("graphics", "graphics.log");

try
{
	var launcher = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "OpenRA.WindowsLauncher.dll"));
	var configureLocale = launcher.GetType("OpenRA.WindowsLauncher.WindowsLauncher", throwOnError: true)
		.GetMethod("ConfigureUiLocale", BindingFlags.Static | BindingFlags.NonPublic);
	var mods = new InstalledMods([Path.GetFullPath(args[1])], []);
	typeof(Game).GetProperty(nameof(Game.ExternalMods)).SetValue(null, new ExternalMods());
	var settingsPath = Path.Combine(support, "settings.yaml");

	void Start(string expected)
	{
		Game.InitializeSettings(new Arguments([]));
		using (var pw = new ModData(mods["pw"], mods))
		{
			var loader = pw.FileSystemLoader;
			Equal(expected, (string)loader.GetType().GetProperty("UiLocale").GetValue(loader));
			Equal(expected == "ru" ? "Язык интерфейса" : "Interface language",
				FluentProvider.GetMessage("label-pw-settings-language"));
			Equal("Русский", FluentProvider.GetMessage("options-pw-settings-language.ru"));
			Equal("English", FluentProvider.GetMessage("options-pw-settings-language.en"));
			Equal(expected == "ru", FluentProvider.TryGetMessage("pw-briefing-continue", out var action));
			if (expected == "ru")
				Equal("Продолжить", action);

			foreach (var tribe in new[] { "primitive", "elf", "tyrano", "demon" })
			{
				Equal(expected == "ru", FluentProvider.TryGetMessage($"pw-briefing-{tribe}-01", out var header));
				if (expected == "ru")
				{
					Equal(FluentProvider.GetMessage($"button-campaign-{tribe}") + ", миссия 1", header.Split('\n')[0]);
					Equal(true, header.Contains("\nЦель: ", StringComparison.Ordinal) && !header.Any(char.IsAsciiLetter));
				}
			}

			pw.ModFiles.UnmountAll();
		}

		using var content = new ModData(mods["pw-content"], mods);
		var logic = content.ObjectCreator.FindType("PwContentLogic");
		logic.GetMethod("LoadUiLocale").Invoke(null, [content.DefaultFileSystem]);
		string Message(string key) => (string)logic.GetMethod("GetMessage").Invoke(null, [key, Array.Empty<object>()]);
		Equal(expected == "ru" ? "Файлы игры Primitive Wars" : "Primitive Wars Game Files",
			Message("label-pw-content-title"));
		Equal("OpenPW Content Installer", Message("mod-title"));
		content.ModFiles.UnmountAll();
	}

	var restarted = Path.Combine(support, "restart-ok.txt");
	if (afterRestart)
	{
		Start("ru");
		File.WriteAllText(restarted + ".tmp", "ru");
		File.Move(restarted + ".tmp", restarted);
		return;
	}

	void SetEnvironment(string requested, bool launch = false)
	{
		Environment.SetEnvironmentVariable(Locale, requested);
		Environment.SetEnvironmentVariable(DefaultLocale, null);
		if (launch)
			configureLocale.Invoke(null, ["pw"]);
	}

	void Case(string name, string saved, string requested, bool launch, string expected)
	{
		File.WriteAllText(settingsPath, saved == null ? "" : $"PwUi:\n\tLocale: {saved}\n");
		SetEnvironment(requested, launch);
		Start(expected);
		Console.WriteLine(name);
	}

	Case("Unset direct launch selects English", null, null, false, "en");
	Case("Unset Windows launcher selects Russian", null, null, true, "ru");
	Equal("ru", Environment.GetEnvironmentVariable(DefaultLocale));
	Case("Saved Russian is case insensitive", "RU", null, false, "ru");
	Case("Saved English overrides the launcher default", "en", null, true, "en");
	Case("Explicit Russian overrides saved English", "en", "ru", true, "ru");
	Equal<string>(null, Environment.GetEnvironmentVariable(DefaultLocale));
	Case("Explicit English overrides saved Russian", "ru", "EN", true, "en");
	Case("Invalid saved value uses the direct fallback", "../invalid", null, false, "en");
	Case("Invalid saved value uses the Windows launcher default", "invalid", null, true, "ru");
	Case("Invalid explicit value retains the English fallback", "ru", "../invalid", true, "en");

	File.WriteAllText(settingsPath, "");
	SetEnvironment(null, true);
	CheckSettingsUi(mods, "Русский", "English", restartExpected: true);
	Equal("en", Saved());
	Start("en");
	Console.WriteLine("Russian settings save English, prompt for restart and apply English on reload");

	CheckSettingsUi(mods, "English", "Русский", restartExpected: true);
	Equal("ru", Saved());
	Start("ru");
	Console.WriteLine("English settings save Russian, prompt for restart and apply Russian on reload");

	SetEnvironment("ru", true);
	CheckSettingsUi(mods, "Русский", "English", restartExpected: false, overridden: true);
	Equal("en", Saved());
	Start("ru");
	SetEnvironment(null, true);
	Start("en");
	Console.WriteLine("Explicit override is shown and stays active while the saved choice survives it");

	// The restart target runs only this fixture and opens neither the desktop game nor the installer window.
	var manifest = mods["pw"];
	var registration = new MiniYaml("", [
		new("Id", manifest.Id),
		new("Version", manifest.Metadata.Version),
		new("LaunchPath", Environment.ProcessPath),
		new("LaunchArgs", string.Join(", ", Assembly.GetExecutingAssembly().Location, engine, Path.GetFullPath(args[1]), support, RestartProbe)),
	]);
	typeof(ExternalMods).GetMethod("LoadMod", BindingFlags.Instance | BindingFlags.NonPublic)
		.Invoke(Game.ExternalMods, [registration, null, true]);
	File.Delete(restarted);
	CheckSettingsUi(mods, "English", "Русский", restartExpected: true, confirmRestart: true);
	Equal("ru", Saved());
	Equal(true, SpinWait.SpinUntil(() => File.Exists(restarted), TimeSpan.FromSeconds(15)));
	Equal("ru", File.ReadAllText(restarted));
	Console.WriteLine("Confirmed restart launches a fresh process using the same support directory and saved language");

	string Saved() => MiniYaml.FromFile(settingsPath).Single(n => n.Key == "PwUi").Value.NodeWithKeyOrDefault("Locale").Value.Value;
}
finally
{
	Log.Dispose();
}

Console.WriteLine("OPW40_LANGUAGE_SELECTOR_FOCUSED PASS");

static void CheckSettingsUi(InstalledMods mods, string selected, string choice,
	bool restartExpected, bool overridden = false, bool confirmRestart = false)
{
	Game.InitializeSettings(new Arguments([]));
	using var pw = new ModData(mods["pw"], mods);
	Game.ModData = pw;
	Ui.Initialize(pw);
	ChromeMetrics.Initialize(pw);
	using var renderer = new Renderer(new NullPlatform(), Game.Settings.Graphics, pw.Manifest.RendererConstants.VertexBatchSize);
	Game.Renderer = renderer;
	renderer.InitializeFonts(pw);
	renderer.BeginUI();

	// The default rules used by widgets for sound playback need no converted assets in this fixture.
	var rules = new Ruleset(new Dictionary<string, ActorInfo>(), new Dictionary<string, WeaponInfo>(), null, null, null, null, null);
	typeof(ModData).GetField("defaultRules", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(pw, new Lazy<Ruleset>(() => rules));

	// Omit panels that require a running world. Keep SettingsLogic, the language tab registration, the
	// production dropdown and the restart dialog, all backed by the real manifest and chrome catalogs.
	var widgets = (Dictionary<string, MiniYamlNode>)typeof(WidgetLoader)
		.GetField("widgets", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pw.WidgetLoader);
	var window = widgets["SETTINGS_PANEL"];
	var logic = window.Value.NodeWithKeyOrDefault("Logic");
	var fixtureLogic = new MiniYamlNode("Logic", logic.Value.Value, logic.Value.Nodes.Select(n =>
		n.Key == "Panels" ? new MiniYamlNode("Panels", "") : n));
	widgets["SETTINGS_PANEL"] = new MiniYamlNode(window.Key, window.Value.Value,
		window.Value.Nodes.Select(n => n == logic ? fixtureLogic : n));

	var closed = false;
	var settings = Ui.OpenWindow("SETTINGS_PANEL", new WidgetArgs
	{
		{ "onExit", (Action)(() => closed = true) },
		{ "worldRenderer", RuntimeHelpers.GetUninitializedObject(typeof(WorldRenderer)) },
	});
	var panel = settings.Get("PANEL_CONTAINER").Get("PW_LANGUAGE_PANEL");
	var dropdown = panel.Get("PW_UI_LOCALE");
	var tab = settings.Get("SETTINGS_TAB_CONTAINER").Get("PW_LANGUAGE_PANEL");
	Equal(FluentProvider.GetMessage("button-pw-settings-language"), Text(tab));
	Equal(overridden, panel.Get("PW_UI_LOCALE_OVERRIDE").IsVisible());
	Equal(selected, Text(dropdown));
	var label = panel.Get("PW_UI_LOCALE_LABEL");
	var currentLabel = Text(label);
	Read<Action<MouseInput>>(dropdown, "OnMouseDown")(default);
	var dropPanel = Ui.Root.Children.Single(w => w.GetType().Name == "ScrollPanelWidget");
	var options = dropPanel.Children.Where(w => w.GetType().Name == "ScrollItemWidget").ToDictionary(item => Text(item.Get("LABEL")));
	Equal(2, options.Count);
	Equal(true, Read<Func<bool>>(options[selected], "IsSelected")());
	Click(options[choice]);
	Equal(choice, Text(dropdown));
	Equal(currentLabel, Text(label));
	dropdown.YieldKeyboardFocus();

	Click(settings.Get("BACK_BUTTON"));
	if (restartExpected)
	{
		var prompt = Ui.CurrentWindow();
		Equal("TWOBUTTON_PROMPT", prompt.Id);
		Equal(FluentProvider.GetMessage(confirmRestart ? "dialog-settings-restart.title" : "dialog-settings-save.title"),
			Text(prompt.Get("PROMPT_TITLE")));
		Click(prompt.Get(confirmRestart ? "CONFIRM_BUTTON" : "CANCEL_BUTTON"));
	}

	Equal(!confirmRestart, closed);
	Ui.ResetAll();
	pw.ModFiles.UnmountAll();
	Game.ModData = null;
}

static T Read<T>(Widget widget, string field) => (T)widget.GetType().GetField(field).GetValue(widget);
static string Text(Widget widget) => Read<Func<string>>(widget, "GetText")();
static void Click(Widget widget) => Read<Action>(widget, "OnClick")();

static void Equal<T>(T expected, T actual)
{
	if (!EqualityComparer<T>.Default.Equals(expected, actual))
		throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
}
