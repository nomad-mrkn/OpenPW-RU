using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using OpenRA;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Widgets;

Console.OutputEncoding = Encoding.UTF8;
const string Locale = "OPENPW_UI_LOCALE";
var launcher = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "OpenRA.WindowsLauncher.dll"));
var configureLocale = launcher.GetType("OpenRA.WindowsLauncher.WindowsLauncher", throwOnError: true)
	.GetMethod("ConfigureUiLocale", BindingFlags.Static | BindingFlags.NonPublic);
Environment.SetEnvironmentVariable(Locale, "en");
configureLocale.Invoke(null, ["pw"]);
Equal("en", Environment.GetEnvironmentVariable(Locale), "explicit English locale");
Environment.SetEnvironmentVariable(Locale, null);
configureLocale.Invoke(null, ["ra"]);
Equal<string>(null, Environment.GetEnvironmentVariable(Locale), "other mod locale");
configureLocale.Invoke(null, ["pw"]);
Equal("ru", Environment.GetEnvironmentVariable(Locale), "Windows launcher default locale");
Console.WriteLine("Locale defaults to ru for pw and honors explicit en");

var session = args[3];
var settingsPath = Path.Combine(args[2], "settings.yaml");
File.Delete(settingsPath);
typeof(Game).GetMethod("Initialize", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", "Game.Platform=Null", "Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		$"Engine.EngineDir={args[0]}", $"Engine.SupportDir={args[2]}",
		$"Engine.ModSearchPaths={args[1]}", $"Engine.LogDir={session}", $"Engine.ReplayDir={session}",
	])]);
Click(Ui.Root.Get("SETTINGS_BUTTON"));
var settings = Ui.CurrentWindow();
var audio = Tab(settings, "AUDIO_PANEL", "Звук");
Text(audio, "NO_AUDIO_DEVICE", "Звуковое устройство не найдено");
Text(audio, "AUDIO_DEVICE", "Звуковое устройство не найдено");
Click(settings.Get("BACK_BUTTON"));

// Keep Null audio calls and expose the controls ordinarily mounted with an output device.
var dummy = typeof(Sound).GetField("<DummyEngine>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
dummy.SetValue(Game.Sound, false);
// Settings.Save deliberately suppresses writes when Game.Platform is Null.
// Enable writes to the isolated support directory while retaining the Null renderer and sound engine.
Game.Settings.Game.Platform = "Default";
Click(Ui.Root.Get("SETTINGS_BUTTON"));
settings = Ui.CurrentWindow();
var gameplay = Tab(settings, "GAMEPLAY_PANEL", "Игра");
Text(gameplay, "AUTO_SAVE_INTERVAL_DROP_DOWN_LABEL", "Интервал автосохранения:");
Choose(Text(gameplay, "AUTO_SAVE_INTERVAL_DROP_DOWN", "Отключено"), "1 минута");
var saveType = Game.ModData.ObjectCreator.FindType("AutoSaveSettings");
var savedModule = typeof(ModData).GetMethod("GetSettings").MakeGenericMethod(saveType).Invoke(Game.ModData, null);
Equal(60, (int)saveType.GetField("AutoSaveInterval").GetValue(savedModule), "autosave seconds");
CheckRussian(gameplay);

var video = Tab(settings, "DISPLAY_PANEL", "Экран");
Text(video, "STATUS_BARS", "Полосы состояния:");
Choose(Text(video, "STATUS_BAR_DROPDOWN", "Обычные"), "Всегда");
Equal(StatusBarsType.AlwaysShow, Game.Settings.Game.StatusBars, "status bars setting");
Text(video, "VIDEO_MODE", "Режим экрана:");
Text(video, "MODE_DROPDOWN", "Полноэкранный");
Text(video, "GL_PROFILE_DROPDOWN", "Автоматически");
var vsync = Text(video, "VSYNC_CHECKBOX", "Вертикальная синхронизация (VSync)");
var initialVsync = State(vsync, "IsChecked");
Click(vsync);
Equal(!initialVsync, Game.Settings.Graphics.VSync, "VSync setting");
CheckRussian(video);

audio = Tab(settings, "AUDIO_PANEL", "Звук");
Text(audio, "AUDIO_DEVICE_LABEL", "Звуковое устройство:");
Choose(Text(audio, "AUDIO_DEVICE", "Устройство по умолчанию"), "Устройство по умолчанию");
Text(audio, "MUTE_BACKGROUND_MUSIC", "Отключить фоновую музыку");
var mute = Text(audio, "MUTE_SOUND", "Отключить звук");
Equal(false, State(mute, "IsChecked"), "initial mute");
Click(mute);
Equal(true, State(mute, "IsChecked"), "selected mute");
Text(audio, "SOUND_LABEL", "Громкость эффектов:");
var volume = audio.Get("SOUND_VOLUME");
volume.GetType().GetMethod("UpdateValue").Invoke(volume, [0.4f]);
Equal(0.4f, Game.Settings.Sound.SoundVolume, "sound volume setting");
CheckRussian(audio);

var controls = Tab(settings, "INPUT_PANEL", "Управление");
Text(controls, "MOUSE_CONTROL_DROPDOWN", "Современная");
Text(controls, "MOUSE_SCROLL_TYPE_LABEL", "Режим прокрутки:");
Choose(Text(controls, "MOUSE_SCROLL_TYPE_DROPDOWN", "Как джойстиком"), "Обычная");
Choose(Text(controls, "ZOOM_MODIFIER", "Нет"), "Ctrl");
Equal(Modifiers.Ctrl, Game.Settings.Game.ZoomModifier, "zoom modifier setting");
Equal("- Менять масштаб сочетанием Ctrl + колесо мыши",
	ReadText(VisibleWidgets(controls).Single(w => w.Id == "DESC_ZOOM_MODIFIER")), "modified zoom help");
CheckRussian(controls);
Click(settings.Get("BACK_BUTTON"));
Game.Settings.Game.Platform = "Null";
dummy.SetValue(Game.Sound, true);

var saved = new Settings(settingsPath, new Arguments([]));
Equal(StatusBarsType.AlwaysShow, saved.Game.StatusBars, "saved status bars");
Equal(!initialVsync, saved.Graphics.VSync, "saved VSync");
Equal(true, saved.Sound.Mute, "saved mute");
Equal(0.4f, saved.Sound.SoundVolume, "saved sound volume");
Equal(MouseScrollType.Standard, saved.Game.MouseScroll, "saved mouse scroll");
Equal(Modifiers.Ctrl, saved.Game.ZoomModifier, "saved zoom modifier");
var autosave = typeof(Settings).GetMethod("GetOrCreate").MakeGenericMethod(saveType)
	.Invoke(saved, [Game.ModData.ObjectCreator, Game.ModData.Manifest.Id]);
Equal(60, (int)saveType.GetField("AutoSaveInterval").GetValue(autosave), "saved autosave seconds");
Console.WriteLine("Four Russian settings tabs applied and persisted autosave, status bars, audio and mouse controls");

OpenFirstTribe();
var browser = Ui.CurrentWindow();
Equal("MISSIONBROWSER_PANEL", browser?.Id, "fresh tribe opens mission options");
var rows = browser.Get("MISSION_LIST").Children.Where(w => w.GetOrNull("TITLE") != null).ToArray();
Equal(1, rows.Length, "only the selected mission is listed");
Equal("Первобытные 1: Битва в Сельбаросе", ReadText(rows[0].Get("TITLE")), "selected mission");
Equal<Action>(null, Read<Action>(rows[0], "OnDoubleClick"), "mission row double-click disabled");
Click(Text(browser, "BACK_BUTTON", "Назад"));
var first = Ui.Root.Get("MISSION_01");
var next = Ui.Root.Get("MISSION_02");
Equal(true, IsVisible(first), "back returns to the selected tribe");
Equal(false, State(first, "IsDisabled"), "first campaign mission remains playable");
Equal(true, State(next, "IsDisabled"), "back preserves progression");
Click(first);
browser = Ui.CurrentWindow();
Equal(true, State(Text(browser, "OPTIONS_TAB", "Опции"), "IsHighlighted"), "initial mission options tab");
Click(Text(browser, "MISSIONINFO_TAB", "О задании"));
Click(browser.Get("OPTIONS_TAB"));
var optionsPanel = browser.Get("MISSION_OPTIONS");
var missionOptions = VisibleWidgets(optionsPanel).ToArray();
var speedLabel = missionOptions.Single(w => ReadText(w) == "Скорость игры:");
var speed = speedLabel.Parent.Get(speedLabel.Id[..^5]);
Equal("Обычная", ReadText(speed), "initial game speed");
Choose(speed, "Очень медленная");
var cashLabel = missionOptions.Single(w => ReadText(w) == "Стартовый запас ягод:");
var cash = cashLabel.Parent.Get(cashLabel.Id[..^5]);
Equal("По сценарию", ReadText(cash), "initial starting berries");
Choose(cash, "2500");
var fog = missionOptions.Single(w => ReadText(w) == "Туман войны");
var explored = missionOptions.Single(w => ReadText(w) == "Разведанная карта");
var debug = missionOptions.Single(w => ReadText(w) == "Меню отладки");
Equal(true, State(fog, "IsChecked"), "default fog");
Equal(false, State(explored, "IsChecked"), "default explored map");
Click(fog);
Click(explored);
Click(debug);
CheckRussian(optionsPanel);

var map = Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == "primitive-01");
var tick = typeof(Game).GetMethod("LogicTick", BindingFlags.Static | BindingFlags.NonPublic);
var orderManager = typeof(Game).GetField("OrderManager", BindingFlags.Static | BindingFlags.NonPublic);
var world = Launch(browser);
Equal("slowest", world.LobbyInfo.GlobalSettings.OptionOrDefault("gamespeed", ""), "applied game speed");
Equal(71, world.Timestep, "campaign simulation milliseconds per tick");
Equal(3, world.LobbyInfo.GlobalSettings.NetFrameInterval, "campaign network frame interval");
Equal(false, world.LocalPlayer.Shroud.FogEnabled, "applied fog option");
Equal(true, world.LocalPlayer.Shroud.ExploreMapEnabled, "applied explored option");
Equal(true, world.LobbyInfo.GlobalSettings.OptionOrDefault("cheats", false), "applied debug menu option");
Equal(false, world.LobbyInfo.GlobalSettings.OptionOrDefault("shortgame", true), "campaign short game remains disabled");
Equal(2500, Berries(world.LocalPlayer), "applied starting berries");
Equal(500, Berries(world.Players.Single(p => p.InternalName == "Demon")), "scenario opponent berries");
Console.WriteLine($"Campaign {world.Map.Uid} started at 71 ms with 2500 berries, no fog, and an explored map");
Game.Disconnect();
Game.LoadShellMap();
OpenFirstTribe();
world = Launch(Ui.CurrentWindow());
Equal(36, world.Timestep, "default campaign timestep");
Equal(1000, Berries(world.LocalPlayer), "scenario player berries");
Equal(500, Berries(world.Players.Single(p => p.InternalName == "Demon")), "default scenario opponent berries");
Console.WriteLine("The unchanged mission defaults started at 36 ms with scenario berries (1000 player, 500 opponent)");
Game.Disconnect();
Log.Dispose();
Console.WriteLine("Campaign settings harness complete");

static int Berries(Player player)
{
	var resources = player.PlayerActor.TraitsImplementing<object>().Single(t => t.GetType().Name == "PlayerResources");
	return (int)resources.GetType().GetField("Cash").GetValue(resources);
}

World Launch(Widget missionBrowser)
{
	Click(Text(missionBrowser, "STARTGAME_BUTTON", "Играть"));
	World CurrentWorld() => ((OrderManager)orderManager.GetValue(null)).World;
	var deadline = Stopwatch.StartNew();
	while (CurrentWorld()?.Map.Uid != map.Uid && deadline.Elapsed < TimeSpan.FromSeconds(25))
	{
		tick.Invoke(null, null);
		Thread.Sleep(10);
	}

	var launched = CurrentWorld() ?? throw new InvalidOperationException("No world after campaign launch");
	Equal(map.Uid, launched.Map.Uid, "launched selected campaign map");
	return launched;
}

static void OpenFirstTribe()
{
	Click(Ui.Root.Get("SINGLEPLAYER_BUTTON"));
	Click(Ui.Root.Get("CAMPAIGN_BUTTON"));
	var next = Ui.Root.Get("MISSION_02");
	Click(Ui.Root.Get("TRIBE_PRI"));
	Equal(true, State(next, "IsDisabled"), "next campaign mission locked");
}

static void Click(Widget widget)
{
	Equal(true, IsVisible(widget), $"{widget.Id} visible");
	Equal(false, State(widget, "IsDisabled"), $"{widget.Id} enabled");
	Read<Action>(widget, "OnClick")();
}

static bool IsVisible(Widget widget) => widget.IsVisible() && (widget.Parent == null || IsVisible(widget.Parent));

static T Read<T>(Widget widget, string field) => (T)widget.GetType().GetField(field).GetValue(widget);
static string ReadText(Widget widget) => ((Func<string>)widget.GetType().GetField("GetText")?.GetValue(widget))?.Invoke();
static bool State(Widget widget, string field) => Read<Func<bool>>(widget, field)();

static IEnumerable<Widget> VisibleWidgets(Widget root)
{
	if (!root.IsVisible())
		yield break;

	yield return root;
	foreach (var child in root.Children)
		foreach (var descendant in VisibleWidgets(child))
			yield return descendant;
}

static Widget Tab(Widget settings, string id, string label)
{
	var tab = Text(settings.Get("SETTINGS_TAB_CONTAINER"), id, label);
	Click(tab);
	Equal(true, State(tab, "IsHighlighted"), $"{label} tab highlighted");
	var panel = settings.Get("PANEL_CONTAINER").Get(id);
	Equal(true, IsVisible(panel), $"{label} settings visible");
	return panel;
}

static Widget Text(Widget panel, string id, string expected)
{
	var widget = panel.Get(id);
	Equal(true, IsVisible(widget), $"{id} visible");
	Equal(expected, ReadText(widget), $"{id} text");
	return widget;
}

static void Choose(Widget dropdown, string choice)
{
	Equal(true, IsVisible(dropdown), $"{dropdown.Id} dropdown visible");
	Equal(false, State(dropdown, "IsDisabled"), $"{dropdown.Id} dropdown enabled");
	var before = VisibleWidgets(Ui.Root).ToHashSet();
	var mouse = new MouseInput(MouseInputEvent.Down, MouseButton.Left, dropdown.RenderOrigin, int2.Zero, Modifiers.None, 1);
	dropdown.HandleMouseInput(mouse);
	dropdown.HandleMouseInput(mouse with { Event = MouseInputEvent.Up });
	var items = VisibleWidgets(Ui.Root).Where(w => !before.Contains(w) && w.GetType().Name == "ScrollItemWidget").ToArray();
	var labels = items.Select(item => ReadText(item.Get("LABEL"))).ToArray();
	foreach (var label in labels)
		CheckRussianText(label, dropdown.Id);
	var index = Array.IndexOf(labels, choice);
	if (index < 0)
		throw new InvalidOperationException($"{dropdown.Id}: '{choice}' missing from [{string.Join(", ", labels)}]");
	Click(items[index]);
	Equal(choice, ReadText(dropdown), $"{dropdown.Id} selected value");
	Console.WriteLine($"{dropdown.Id}: [{string.Join(", ", labels)}] → {choice}");
}

static void CheckRussian(Widget panel)
{
	var count = 0;
	foreach (var widget in VisibleWidgets(panel))
	{
		var value = ReadText(widget);
		if (string.IsNullOrWhiteSpace(value))
			continue;
		CheckRussianText(value, widget.Id);
		count++;
	}
	if (count < 4)
		throw new InvalidOperationException($"{panel.Id}: too few localized widgets ({count})");
	Console.WriteLine($"{panel.Id}: checked {count} visible labels and values");
}

static void CheckRussianText(string text, string id)
{
	// Hardware/technology names and conventional keycaps stay as supplied.
	var localized = Regex.Replace(text, @"\b(?:OpenRA|OpenGL|VSync|ANGLE|Ctrl|Alt|Shift|Meta|Win)\b|\d+x\d+", "");
	if (Regex.IsMatch(localized, "[A-Za-z]"))
		throw new InvalidOperationException($"{id}: untranslated text '{text}'");
}

static void Equal<T>(T expected, T actual, string what)
{
	if (!EqualityComparer<T>.Default.Equals(expected, actual))
		throw new InvalidOperationException($"{what}: expected '{expected}', got '{actual}'");
}
