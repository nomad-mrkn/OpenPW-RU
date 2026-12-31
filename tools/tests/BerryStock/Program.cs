using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using OpenRA;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Widgets;

Console.OutputEncoding = Encoding.UTF8;
if (args[0] == "prepare")
{
	Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
	var mod = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "OpenRA.Mods.Pw.dll"));
	Type InstallerType(string name) => mod.GetType("OpenRA.Mods.Pw.AssetInstaller." + name, throwOnError: true);
	var game = Activator.CreateInstance(InstallerType("GameFolder"), args[1]);
	var context = Activator.CreateInstance(InstallerType("InstallContext"), game, args[2], args[3], false, false);
	foreach (var exporter in new[] { "Campaign", "Maps" })
		InstallerType(exporter).GetMethod("Export").Invoke(null, [context]);
	return;
}

var engine = args[1];
var modSearchPaths = args[2];
var support = args[3];
var log = args[4];
var labels = args.Length > 5 ? args[5..] : ["Berries per Bush", "Map Default", "Game Speed", "Slowest", "Fog of War", "Starting Cash", "$2500"];
var stockLabel = labels[0];
var mapDefault = labels[1];
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
foreach (var field in new[] { "systemSupportPath", "modernUserSupportPath", "legacyUserSupportPath" })
	typeof(Platform).GetField(field, PrivateStatic).SetValue(null, support);
var tick = typeof(Game).GetMethod("LogicTick", PrivateStatic);
var orderManager = typeof(Game).GetField("OrderManager", PrivateStatic);
typeof(Game).GetMethod("Initialize", PrivateStatic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", "Game.Platform=Null", "Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		$"Engine.EngineDir={engine}", $"Engine.SupportDir={support}", $"Engine.ModSearchPaths={modSearchPaths}",
		$"Engine.LogDir={log}", $"Engine.ReplayDir={log}",
	])]);

var campaignMap = FindMap("primitive-01");
var skirmishMap = FindMap("4-dino-legend");
var jurassicMap = FindMap("4-jurassic-war");

var browser = OpenCampaign();
CheckChoices(FindDropdown(browser.Get("MISSION_OPTIONS"), stockLabel), ["0", "4000", "8000", "12000", "16000", "20000"], mapDefault);
var world = Launch(browser, "STARTGAME_BUTTON", campaignMap);
CheckStock(world, new CPos(61, 83), 1500);
CheckStock(world, new CPos(78, 96), 3500);
CheckStock(world, new CPos(26, 2), 5000);
Equal("map", Selected(world, "berrybushamount"), "campaign default option");
Equal(true, world.LocalPlayer.Shroud.FogEnabled, "campaign default fog");
Console.WriteLine("CHECK PASS campaign imported default stocks 1500, 3500, 5000");

ReturnToMenu();
browser = OpenCampaign();
var options = browser.Get("MISSION_OPTIONS");
Choose(FindDropdown(options, stockLabel), "0");
Choose(FindDropdown(options, labels[2]), labels[3]);
Click(VisibleWidgets(options).Where(w => w.GetType().Name == "CheckboxWidget").Single(w => Text(w) == labels[4]));
world = Launch(browser, "STARTGAME_BUTTON", campaignMap);
Equal("0", Selected(world, "berrybushamount"), "campaign berry setting");
Equal("slowest", Selected(world, "gamespeed"), "campaign speed setting");
Equal(71, world.Timestep, "campaign world tick duration");
Equal(false, world.LocalPlayer.Shroud.FogEnabled, "campaign world fog");
CheckStock(world, new CPos(61, 83), 0);
CheckStock(world, new CPos(78, 96), 0);
CheckStock(world, new CPos(26, 2), 0);
Equal(true, Bushes(world).All(a => Stock(Trait(a, "BerryBush")) == 0), "zero override on every campaign bush");
Console.WriteLine("CHECK PASS campaign 0 override and independent speed/fog");

ReturnToMenu();
browser = OpenCampaign();
Equal(mapDefault, Text(FindDropdown(browser.Get("MISSION_OPTIONS"), stockLabel)), "next campaign launch defaults");
Click(browser.Get("BACK_BUTTON"));
Equal(true, IsVisible(Ui.Root.Get("MISSION_01")), "back returns to the selected tribe");
Equal(false, Disabled(Ui.Root.Get("MISSION_01")), "first campaign mission remains playable");
Equal(true, Disabled(Ui.Root.Get("MISSION_02")), "next campaign mission remains locked after Back");
Click(Ui.Root.Get("MISSION_01"));
Equal("MISSIONBROWSER_PANEL", Ui.CurrentWindow().Id, "reopen options from the mission grid");
Click(Ui.CurrentWindow().Get("BACK_BUTTON"));
Click(Ui.Root.Get("TRIBE_EXIT"));

var lobby = OpenSkirmish(skirmishMap);
var lobbyOptions = lobby.Get("LOBBY_OPTIONS");
CheckChoices(FindDropdown(lobbyOptions, stockLabel), ["1000", "4000", "8000", "12000", "16000", "20000"], mapDefault);
world = Launch(lobby, "START_GAME_BUTTON", skirmishMap);
Equal("map", Selected(world, "berrybushamount"), "skirmish default option");
var distribution = Bushes(world).GroupBy(a => Stock(Trait(a, "BerryBush")))
	.OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}");
Equal("3000:2,4000:144", string.Join(",", distribution), "Dino Legend starting stock distribution");
Equal(400, Cash(world.LocalPlayer), "skirmish default player cash");
Console.WriteLine("CHECK PASS skirmish imported default stocks and default starting berries");

ReturnToMenu();
lobby = OpenSkirmish(jurassicMap);
world = Launch(lobby, "START_GAME_BUTTON", jurassicMap);
Equal(1000, Cash(world.LocalPlayer), "Jurassic War map default starting berries");
Console.WriteLine("CHECK PASS skirmish (4) Jurassic War starts with its map's 1000 berries");

ReturnToMenu();
lobby = OpenSkirmish(skirmishMap);
lobbyOptions = lobby.Get("LOBBY_OPTIONS");
Choose(FindDropdown(lobbyOptions, stockLabel), "8000");
WaitFor(() => SelectedLobby("berrybushamount") == "8000", "server received bush option");
var cash = FindDropdown(lobbyOptions, labels[5]);
Choose(cash, labels[6]);
WaitFor(() => SelectedLobby("startingcash") == "2500", "server received starting cash option");
Choose(FindDropdown(lobbyOptions, labels[2]), labels[3]);
WaitFor(() => SelectedLobby("gamespeed") == "slowest", "server received speed option");
Click(VisibleWidgets(lobbyOptions).Where(w => w.GetType().Name == "CheckboxWidget").Single(w => Text(w) == labels[4]));
WaitFor(() => SelectedLobby("fog") == "False", "server received fog option");
world = Launch(lobby, "START_GAME_BUTTON", skirmishMap);
Equal(146, Bushes(world).Count(), "skirmish bush population");
Equal(true, Bushes(world).All(a => Stock(Trait(a, "BerryBush")) == 8000), "skirmish fixed stock on every bush");
CheckStock(world, Bushes(world).First().Location, 8000);
Equal("8000", Selected(world, "berrybushamount"), "skirmish berry setting");
Equal(2500, Cash(world.LocalPlayer), "separate player cash setting");
Equal(71, world.Timestep, "skirmish world tick duration");
Equal(false, world.LocalPlayer.Shroud.FogEnabled, "skirmish world fog");
Console.WriteLine("CHECK PASS skirmish 8000 override and independent starting berries/speed/fog");
ReturnToMenu();
var authored = FindMap("berry-count-test");
Game.LoadMap("berry-count-test");
WaitFor(() => Manager().World?.Map.Uid == authored.Uid, "authored berry fixture world");
CheckStock(Manager().World, new CPos(3, 9), 4000);
Console.WriteLine("CHECK PASS authored map fallback");
Game.Disconnect();
Log.Dispose();
Console.WriteLine("MISSION BERRY STOCK TEST PASS");
// The probe drives LogicTick directly and does not run the engine main loop.
Environment.Exit(0);

void ReturnToMenu()
{
	Game.Disconnect();
	Ui.ResetAll();
	Game.LoadShellMap();
	// Returning from a skirmish makes the shell map reopen the saved skirmish lobby. Let that
	// transition finish, close the reopened lobby, and wait for the shell menu before the next launch.
	var clock = Stopwatch.StartNew();
	while (clock.Elapsed < TimeSpan.FromSeconds(15))
	{
		tick.Invoke(null, null);
		var window = Ui.CurrentWindow();
		if (window?.Id == "SERVER_LOBBY")
		{
			if (!string.IsNullOrEmpty(Manager().LobbyInfo.GlobalSettings.Map))
			{
				Click(window.Get("DISCONNECT_BUTTON"));
				WaitFor(() => Ui.CurrentWindow() == null, "stale lobby closed");
			}
		}
		else if (window == null && (IsVisible(Ui.Root.Get("SINGLEPLAYER_BUTTON")) || IsVisible(Ui.Root.Get("SKIRMISH_BUTTON"))))
			return;

		Thread.Sleep(10);
	}

	Equal(true, IsVisible(Ui.Root.Get("SINGLEPLAYER_BUTTON")) || IsVisible(Ui.Root.Get("SKIRMISH_BUTTON")), "shell menu after returning");
}

OrderManager Manager() => (OrderManager)orderManager.GetValue(null);

string SelectedLobby(string option) => Manager().LobbyInfo.GlobalSettings.OptionOrDefault(option, "");

static string Selected(World current, string option) => current.LobbyInfo.GlobalSettings.OptionOrDefault(option, "");

static MapPreview FindMap(string folder) =>
	Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == folder);

Widget OpenCampaign()
{
	Click(Ui.Root.Get("SINGLEPLAYER_BUTTON"));
	Click(Ui.Root.Get("CAMPAIGN_BUTTON"));
	var next = Ui.Root.Get("MISSION_02");
	Click(Ui.Root.Get("TRIBE_PRI"));
	var window = Ui.CurrentWindow();
	Equal("MISSIONBROWSER_PANEL", window?.Id, "fresh tribe opens campaign options directly");
	Equal(true, Disabled(next), "next campaign mission is locked");
	var rows = window.Get("MISSION_LIST").Children.Where(w => w.GetType().Name == "ScrollItemWidget")
		.Where(w => w.GetOrNull("TITLE") != null).ToArray();
	Equal(1, rows.Length, "only selected campaign mission is listed");
	Equal<Action>(null, Field<Action>(rows[0], "OnDoubleClick"), "mission row does not bypass options");
	Click(window.Get("OPTIONS_TAB"));
	return window;
}

Widget OpenSkirmish(MapPreview map)
{
	Game.Settings.Server.Map = map.Uid;
	var singlePlayer = Ui.Root.Get("SINGLEPLAYER_BUTTON");
	var skirmish = Ui.Root.Get("SKIRMISH_BUTTON");
	WaitFor(() => IsVisible(singlePlayer) || IsVisible(skirmish), "shell menu before opening skirmish");
	if (IsVisible(singlePlayer))
		Click(singlePlayer);
	if (IsVisible(skirmish))
		Click(skirmish);
	WaitFor(() => Ui.CurrentWindow()?.Id == "SERVER_LOBBY" && !string.IsNullOrEmpty(Manager().LobbyInfo.GlobalSettings.Map), "skirmish lobby");
	var window = Ui.CurrentWindow();
	if (Manager().LobbyInfo.GlobalSettings.Map != map.Uid)
	{
		// SkirmishLogic restores the saved skirmish map when a client joins; select the requested map explicitly.
		Click(window.Get("CHANGEMAP_BUTTON"));
		WaitFor(() => Ui.CurrentWindow()?.Id == "MAPCHOOSER_PANEL", "map chooser");
		var chooser = Ui.CurrentWindow();
		var item = AllWidgets(chooser)
			.Where(w => w.GetType().Name == "ScrollItemWidget")
			.FirstOrDefault(w => Field<string>(w, "ItemKey") == map.Uid);
		Equal(true, item != null, $"map {map.Title} in chooser");
		Field<Action>(item, "OnClick")();
		Click(chooser.Get("BUTTON_OK"));
		WaitFor(() => Ui.CurrentWindow()?.Id == "SERVER_LOBBY" && Manager().LobbyInfo.GlobalSettings.Map == map.Uid,
			$"skirmish lobby map {map.Title}");
		window = Ui.CurrentWindow();
	}

	Click(window.Get("SKIRMISH_TABS").Get("OPTIONS_TAB"));
	WaitFor(() => VisibleWidgets(window.Get("LOBBY_OPTIONS")).Any(w => w.Id.EndsWith("_DESC", StringComparison.Ordinal)),
		"lobby options received the selected map");
	return window;
}

World Launch(Widget window, string button, MapPreview map)
{
	Click(window.Get(button));
	WaitFor(() => Manager().World?.Map.Uid == map.Uid, $"world for {map.Title}");
	return Manager().World;
}

void WaitFor(Func<bool> ready, string condition)
{
	var clock = Stopwatch.StartNew();
	while (!ready() && clock.Elapsed < TimeSpan.FromSeconds(15))
	{
		tick.Invoke(null, null);
		Thread.Sleep(10);
	}

	Equal(true, ready(), condition);
}

static IEnumerable<Actor> Bushes(World current) => current.Actors.Where(a => a.Info.Name.StartsWith("berry-bush-", StringComparison.Ordinal));

static void CheckStock(World current, CPos cell, int expected)
{
	var stock = Trait(Bushes(current).Single(a => a.Location == cell), "BerryBush");
	Equal(expected, Stock(stock), $"starting stock at {cell}");
	stock.GetType().GetMethod("SetRemaining").Invoke(stock, [expected + 1]);
	Equal(expected, Stock(stock), $"stock cap at {cell}");
}

static Widget FindDropdown(Widget options, string label)
{
	var labels = VisibleWidgets(options).Where(w => w.Id.EndsWith("_DESC", StringComparison.Ordinal) || w.Id.EndsWith("_LABEL", StringComparison.Ordinal)).ToArray();
	var widget = labels.SingleOrDefault(w => Text(w) == label + ":");
	if (widget == null)
		throw new InvalidOperationException($"{label} missing from [{string.Join(", ", labels.Select(Text))}]");
	return widget.Parent.Get(widget.Id[..^5]);
}

static void CheckChoices(Widget dropdown, string[] expected, string defaultValue)
{
	Equal(defaultValue, Text(dropdown), "default dropdown label");
	var items = OpenDropdown(dropdown);
	Equal(string.Join(",", expected.Prepend(defaultValue)), string.Join(",", items.Select(ItemLabel)), "berry dropdown choices");
	Click(items[0]);
}

static void Choose(Widget dropdown, string value)
{
	var items = OpenDropdown(dropdown);
	var choice = items.SingleOrDefault(w => ItemLabel(w) == value);
	if (choice == null)
		throw new InvalidOperationException($"{value} missing from [{string.Join(", ", items.Select(ItemLabel))}]");
	Click(choice);
}

static string ItemLabel(Widget item) => Text(item.Get("LABEL"));

static Widget[] OpenDropdown(Widget dropdown)
{
	Equal(true, IsVisible(dropdown), $"{dropdown.Id} dropdown visible");
	Equal(false, Disabled(dropdown), $"{dropdown.Id} dropdown enabled");
	var before = VisibleWidgets(Ui.Root).ToHashSet();
	var mouse = new MouseInput(MouseInputEvent.Down, MouseButton.Left, dropdown.RenderOrigin, int2.Zero, Modifiers.None, 1);
	dropdown.HandleMouseInput(mouse);
	dropdown.HandleMouseInput(mouse with { Event = MouseInputEvent.Up });
	return VisibleWidgets(Ui.Root).Where(w => w.GetType().Name == "ScrollItemWidget").Where(w => !before.Contains(w)).ToArray();
}

static bool IsVisible(Widget widget) => widget.IsVisible() && (widget.Parent == null || IsVisible(widget.Parent));

static IEnumerable<Widget> VisibleWidgets(Widget widget)
{
	if (!widget.IsVisible())
		yield break;

	yield return widget;
	foreach (var child in widget.Children)
		foreach (var descendant in VisibleWidgets(child))
			yield return descendant;
}

static IEnumerable<Widget> AllWidgets(Widget widget)
{
	yield return widget;
	foreach (var child in widget.Children)
		foreach (var descendant in AllWidgets(child))
			yield return descendant;
}

static void Click(Widget button)
{
	Equal(true, IsVisible(button), $"{button.Id} visible");
	Equal(false, Disabled(button), $"{button.Id} enabled");
	Field<Action>(button, "OnClick")();
}

static object Trait(Actor actor, string name) =>
	actor.TraitsImplementing<object>().Single(t => t.GetType().Name == name);

static int Stock(object trait) => (int)trait.GetType().GetProperty("Remaining").GetValue(trait);

static int Cash(Player player) => Field<int>(Trait(player.PlayerActor, "PlayerResources"), "Cash");

static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name).GetValue(instance);

static string Text(Widget widget) => ((Func<string>)widget.GetType().GetField("GetText")?.GetValue(widget))?.Invoke();

static bool Disabled(Widget widget) => Field<Func<bool>>(widget, "IsDisabled")();

static void Equal<T>(T expected, T actual, string what)
{
	if (!EqualityComparer<T>.Default.Equals(expected, actual))
		throw new InvalidOperationException($"{what}: expected '{expected}', got '{actual}'");
}
