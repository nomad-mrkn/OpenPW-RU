using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Commands;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Network;
using OpenRA.Server;
using OpenRA.Widgets;

public static class StartupHook
{
	const string Phrase = "eat berry berry.";
	static readonly string NetworkMode = Environment.GetEnvironmentVariable("OPENPW_MESSAGE_PANEL_NETWORK");
	static Server hosted;

	public static void Initialize()
	{
		if (NetworkMode != null)
			Game.OnShellmapLoaded += () => Game.RunAfterTick(JoinMultiplayer);

		Game.AfterGameStart += () =>
		{
			var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.Static | BindingFlags.NonPublic)
				.GetValue(null);
			var world = renderer.World;
			if (world.Type == WorldType.Regular)
				AtTick(world, 10, () =>
				{
					if (NetworkMode == null)
						CheckCampaign(world);
					else
						CheckMultiplayer(world);
				});
		};
	}

	static void JoinMultiplayer()
	{
		var port = int.Parse(Environment.GetEnvironmentVariable("OPENPW_MESSAGE_PANEL_PORT"), CultureInfo.InvariantCulture);
		if (NetworkMode == "host")
		{
			var map = Game.ModData.MapCache.Single(m => Path.GetFileName(m.Path) == "2-one-vs-one");
			var settings = new ServerSettings
			{
				Map = map.Uid,
				EnableSingleplayer = false,
				EnableGeoIP = false,
				AdvertiseOnline = false,
				AdvertiseOnLocalNetwork = false,
			};
			hosted = new Server([new IPEndPoint(IPAddress.Loopback, port)], settings, Game.ModData, ServerType.Multiplayer);
			Console.WriteLine($"Loopback host listening on {port}");
		}

		var manager = Game.JoinServer(new ConnectionTarget("127.0.0.1", port), "", recordReplay: false);
		Game.LobbyInfoChanged += Ready;
		void Ready()
		{
			if (manager.LocalClient?.Slot == null || manager.LobbyInfo.NonBotClients.Count() != 2)
				return;

			Game.LobbyInfoChanged -= Ready;
			manager.IssueOrder(Order.Command($"state {Session.ClientState.Ready}"));
		}
	}

	static void CheckCampaign(World world)
	{
		Check(Game.IsHeadless && world.LobbyInfo.NonBotClients.Count() == 1 && world.LocalPlayer != null,
			"one human in a local campaign");
		Check(Path.GetFileName(Game.ModData.MapCache[world.Map.Uid].Path) == "primitive-07", "converted Primitive Mission 7");
		Check(world.WorldActor.TraitOrDefault<DevCommands>() == null, "Release developer commands are absent");

		var hud = Ui.Root.Get("PLAYER_WIDGETS");
		var worldRoot = Ui.Root.Get("WORLD_ROOT");
		var menu = Ui.Root.Get("MENU_ROOT");
		TextNotificationsManager.AddMissionLine("Probe", "Mission history entry");
		hud.Get<ButtonWidget>("MSG_BUTTON").OnClick();
		var info = menu.Get("GAME_INFO_PANEL");
		var chat = info.Get("CHAT_PANEL");
		var entry = chat.GetOrNull<TextFieldWidget>("CHAT_TEXTFIELD");
		var options = Tab(info, "menu-game-info.options");
		Check(info.IsVisible() && !worldRoot.IsVisible(), "the Messages button opened the game info menu");
		Console.WriteLine($"SWITCH Messages -> Options, chat input loaded: {entry != null}");
		// Switch before asserting the Chat widget. The published build must fail on the original callback.
		options.OnClick();
		Check(options.IsHighlighted() && info.Get("LOBBY_OPTIONS_PANEL").IsVisible(), "Options selected");
		Check(entry != null && Ui.KeyboardFocusWidget != entry, "Options released the menu chat field");

		var messages = Tab(info, "menu-game-info.chat");
		messages.OnClick();
		Check(messages.IsHighlighted() && chat.IsVisible(), "Messages selected again");
		Check(chat.Get<ScrollPanelWidget>("CHAT_SCROLLPANEL").Children.Count != 0, "mission history is displayed");
		Check(entry.IsDisabled() && Ui.KeyboardFocusWidget != entry, "campaign message history is read-only");
		options.OnClick();
		menu.Get<ButtonWidget>("RESUME").OnClick();
		Check(worldRoot.IsVisible() && menu.GetOrNull("GAME_INFO_PANEL") == null, "Resume restores the gameplay widgets");

		AtTick(world, world.WorldTick + 5, () => CheckPrivateInput(world, hud));
	}

	static void CheckPrivateInput(World world, Widget hud)
	{
		Check(!world.Paused, "simulation advances after Resume");
		var cash = world.LocalPlayer.PlayerActor.Trait<PlayerResources>();
		var initial = cash.Cash;
		var entry = hud.Get<TextFieldWidget>("CHAT_TEXTFIELD");
		var enter = new KeyInput { Key = Keycode.RETURN, Event = KeyInputEvent.Down };
		Check(Ui.HandleKeyPress(enter) && Ui.KeyboardFocusWidget == entry, "Return opens the private HUD input");
		Check(Ui.HandleTextInput(Phrase) && Ui.HandleKeyPress(enter), "private phrase submitted through the HUD input");
		Check(entry.Text.Length == 0 && Ui.KeyboardFocusWidget != entry, "HUD input clears and yields focus");
		AtTick(world, world.WorldTick + 25, () =>
		{
			Check(cash.Cash == initial + 10000, "private Release input grants exactly 10000 berries");
			Check(!TextNotificationsManager.Notifications.Any(n => n.Text == Phrase), "private input sends no chat message");
			Game.Disconnect();
			Game.EndTest(RunStatus.Success, "INC023_CAMPAIGN_TAB_SWITCH PASS");
		});
	}

	static void CheckMultiplayer(World world)
	{
		Check(Game.IsHeadless && world.LobbyInfo.NonBotClients.Count() == 2 && world.LocalPlayer != null,
			"two human players in a loopback multiplayer game");
		var cash = world.LocalPlayer.PlayerActor.Trait<PlayerResources>();
		var initial = cash.Cash;
		var isHost = NetworkMode == "host";
		if (isHost)
		{
			var menu = Ui.Root.Get("MENU_ROOT");
			Ui.Root.Get<ButtonWidget>("MSG_BUTTON").OnClick();
			var info = menu.Get("GAME_INFO_PANEL");
			var messages = Tab(info, "menu-game-info.chat");
			var options = Tab(info, "menu-game-info.options");
			var entry = info.Get("CHAT_PANEL").Get<TextFieldWidget>("CHAT_TEXTFIELD");
			Check(messages.IsHighlighted(), "multiplayer Messages opens on the chat tab");
			AtTick(world, world.WorldTick + 5, () =>
			{
				Check(!entry.IsDisabled(), "multiplayer chat enables input on its first UI tick");
				options.OnClick();
				messages.OnClick();
				Check(Ui.KeyboardFocusWidget == entry, "multiplayer chat tab takes keyboard focus");
				Check(Ui.HandleTextInput(Phrase) && Ui.HandleKeyPress(new KeyInput { Key = Keycode.RETURN, Event = KeyInputEvent.Down }),
					"multiplayer menu chat submits the phrase");
				options.OnClick();
				Check(options.IsHighlighted() && Ui.KeyboardFocusWidget != entry, "multiplayer Options releases chat focus");
				menu.Get<ButtonWidget>("RESUME").OnClick();
			});
		}

		AtTick(world, isHost ? 85 : 65, () =>
		{
			Check(TextNotificationsManager.Notifications.Any(n => n.Pool == TextNotificationPool.Chat && n.Text == Phrase),
				"the exact phrase was received as ordinary multiplayer chat");
			Check(cash.Cash == initial, "multiplayer chat grants no berries");
			Game.Disconnect();
			hosted?.Shutdown();
			Game.EndTest(RunStatus.Success, $"INC023_MULTIPLAYER_CHAT {NetworkMode} PASS");
		});
	}

	static ButtonWidget Tab(Widget info, string key)
	{
		var text = FluentProvider.GetMessage(key);
		return info.Children.Single(w => w.Id?.StartsWith("TAB_CONTAINER_", StringComparison.Ordinal) == true && w.IsVisible())
			.Children.OfType<ButtonWidget>().Single(w => w.GetText() == text);
	}

	static void AtTick(World world, int tick, Action check)
	{
		Game.RunAfterDelay(1, () =>
		{
			if (world.WorldTick >= tick)
				Sync.RunUnsynced(world, check);
			else
				AtTick(world, tick, check);
		});
	}

	static void Check(bool condition, string name)
	{
		if (!condition)
			throw new InvalidOperationException(name);
		Console.WriteLine($"CHECK PASS {name}");
	}
}
