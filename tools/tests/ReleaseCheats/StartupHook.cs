using System;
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
using OpenRA.Traits;
using OpenRA.Widgets;

public static class StartupHook
{
	const string Phrase = "eat berry berry.";
	const string Control = "eat berry berry!";
	const string CheatOrder = "PwCheatGrantBerries";
	const string SaveName = "opw27-test.orasav";
	const string HostedSaveName = "opw27-hosted.orasav";
	static readonly string Mode = Environment.GetEnvironmentVariable("OPENPW_RELEASE_CHEATS_FIXTURE");
	static Server hosted;

	public static void Initialize()
	{
		Game.AfterGameStart += Probe;
		if (!Mode.StartsWith("replay-", StringComparison.Ordinal))
			Game.OnShellmapLoaded += () => Game.RunAfterTick(Start);
	}

	static void Start()
	{
		var campaign = Mode == "local" || Mode == "resume";
		var mapFolder = campaign ? "primitive-01" : "2-one-vs-one";
		var map = Game.ModData.MapCache.Single(m => Path.GetFileName(m.Path) == mapFolder);
		if (campaign || Mode == "resume-hosted")
		{
			var saveName = campaign ? SaveName : HostedSaveName;
			Order[] orders = Mode.StartsWith("resume", StringComparison.Ordinal)
				? [Order.FromTargetString("LoadGameSave", saveName, true), Order.Command($"state {Session.ClientState.Ready}")]
				: [Order.Command($"state {Session.ClientState.Ready}")];
			Game.CreateAndStartLocalServer(map.Uid, orders);
			return;
		}

		var settings = new ServerSettings
		{
			Map = map.Uid,
			EnableGeoIP = false,
			AdvertiseOnline = false,
			AdvertiseOnLocalNetwork = false,
		};

		ConnectionTarget target;
		if (Mode == "multiplayer")
		{
			hosted = new Server([new IPEndPoint(IPAddress.Loopback, 0)], settings, Game.ModData, ServerType.Multiplayer);
			target = hosted.GetEndpointForLocalConnection();
		}
		else
			target = Game.CreateLocalServer(map.Uid, Mode == "skirmish");

		var manager = Game.JoinServer(target, "", recordReplay: Mode == "multiplayer");
		Game.LobbyInfoChanged += Ready;

		void Ready()
		{
			if (manager.LocalClient == null || !manager.LobbyInfo.Slots.ContainsKey("Multi1"))
				return;

			Game.LobbyInfoChanged -= Ready;
			manager.IssueOrder(Order.Command($"slot_bot Multi1 {manager.LocalClient.Index} opw27-inert"));
			manager.IssueOrder(Order.Command($"state {Session.ClientState.Ready}"));
		}
	}

	static void Probe()
	{
		var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.Static | BindingFlags.NonPublic)
			.GetValue(null);
		var world = renderer.World;
		if (world.Type != WorldType.Regular)
			return;

		Check(Game.IsHeadless, "null renderer");
		Check(world.LobbyInfo.NonBotClients.Count() == 1, "one human in the session");
		var player = world.Players.Single(p => !p.IsBot && !p.NonCombatant && p.PlayerReference.Playable);
		var cash = player.PlayerActor.Trait<PlayerResources>();
		var botCash = world.Players.Single(p => p.IsBot).PlayerActor.Trait<PlayerResources>();
		var initialCash = cash.Cash;
		var initialBotCash = botCash.Cash;
		Check(world.WorldActor.TraitOrDefault<DevCommands>() == null, "developer chat commands are absent");
		if (Mode.StartsWith("replay-", StringComparison.Ordinal))
		{
			Check(world.IsReplay, "recorded session is playing");
			AtTick(world, 95, () =>
			{
				if (Mode == "replay-local")
					Check(cash.Cash == initialCash + 10000, "recorded private order grants exactly 10000 berries");
				else
					Check(cash.Cash == initialCash, "recorded multiplayer order grants no berries");
				Finish();
			});
			return;
		}

		Check(world.LocalPlayer == player && !world.IsGameOver, "active local player");
		var widgets = Ui.Root.Get("PLAYER_WIDGETS");
		var entry = widgets.Get<TextFieldWidget>("CHAT_TEXTFIELD");
		var cashLabel = widgets.Get<LabelWithTooltipWidget>("CASH");
		var initialLabel = cashLabel.GetText();
		if (Mode.StartsWith("resume", StringComparison.Ordinal))
		{
			var savedGrant = Mode == "resume" ? 10000 : 0;
			// The engine opens the paused in-game menu when it finishes loading a save.
			void ResumeWhenLoaded()
			{
				var button = Ui.Root.Get("MENU_ROOT").GetOrNull<ButtonWidget>("RESUME");
				if (world.IsLoadingGameSave || button == null)
				{
					Game.RunAfterDelay(1, ResumeWhenLoaded);
					return;
				}

				button.OnClick();
				Check(!world.IsLoadingGameSave, "save is loaded in a private game");
				Check(cash.Cash == initialCash + savedGrant, $"save restores exactly {savedGrant} granted berries");
				Submit(entry, Phrase);
				AtTick(world, world.WorldTick + 25, () =>
				{
					Check(cash.Cash == initialCash + savedGrant + 10000, "loaded private game accepts the phrase");
					Finish();
				});
			}

			Game.RunAfterDelay(1, ResumeWhenLoaded);
			Game.RunAfterDelay(8000, () => throw new InvalidOperationException(
				$"save did not resume (world tick {world.WorldTick}, net frame {Game.NetFrameNumber}, "
				+ $"loading {world.IsLoadingGameSave}, paused {world.Paused})"));
			return;
		}
		AtTick(world, 10, () => Submit(entry, Control));
		AtTick(world, 30, () =>
		{
			Check(cash.Cash == initialCash, "punctuation control grants no berries");
			Submit(entry, Phrase);
		});
		AtTick(world, 65, () =>
		{
			if (Mode == "multiplayer")
			{
				Check(cash.Cash == initialCash, "exact phrase grants no berries in hosted multiplayer");
				Check(TextNotificationsManager.Notifications.Any(n => n.Pool == TextNotificationPool.Chat && n.Text == Phrase),
					"multiplayer phrase is sent as ordinary chat");
				world.IssueOrder(new Order(CheatOrder, player.PlayerActor, false));
			}
			else
			{
				Check(cash.Cash == initialCash + 10000, "exact phrase grants exactly 10000 berries");
				var expectedLabel = FluentProvider.GetMessage("label-berries", "amount", cash.Cash + cash.Resources);
				Check(cashLabel.GetText() != initialLabel && cashLabel.GetText() == expectedLabel, "resource HUD reflects the grant");
				Check(!TextNotificationsManager.Notifications.Any(n => n.Text == Phrase), "no cheat confirmation text");
			}

			Check(botCash.Cash == initialBotCash, "other player's berry balance is unchanged");
			if (Mode == "local")
				world.RequestGameSave(SaveName, false);
		});
		AtTick(world, 100, () =>
		{
			if (Mode == "multiplayer")
			{
				Check(cash.Cash == initialCash, "direct order grants no berries in hosted multiplayer");
				world.RequestGameSave(HostedSaveName, false);
			}
			else
				Finish();
		});
		if (Mode == "multiplayer")
			AtTick(world, 120, Finish);
	}

	static void Submit(TextFieldWidget entry, string text)
	{
		entry.Text = text;
		Check(entry.OnEnterKey(default) && entry.Text.Length == 0, $"chat submits and closes for {text}");
	}

	static void AtTick(World world, int tick, Action check)
	{
		Game.RunAfterDelay(1, () =>
		{
			if (world.WorldTick >= tick)
				check();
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

	static void Finish()
	{
		Game.Disconnect();
		hosted?.Shutdown();
		Game.EndTest(RunStatus.Success, $"RELEASE_CHEATS_FIXTURE {Mode} PASS");
	}
}
