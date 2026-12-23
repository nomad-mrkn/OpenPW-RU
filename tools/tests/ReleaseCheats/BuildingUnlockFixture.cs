using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using OpenRA;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Network;
using OpenRA.Server;
using OpenRA.Traits;
using OpenRA.Widgets;

public static partial class StartupHook
{
	const string BerryPhrase = "eat berry berry.";
	const string UnlockPhrase = "unlock buildings.";
	const string UnlockOrder = "PwCheatUnlockBuildings";
	const string Tower = "primitive-stonetower";
	const string SkyHouse = "primitive-skyhouse";
	static readonly string UnlockSavePrefix = Environment.GetEnvironmentVariable("OPENPW_UNLOCK_SAVE_PREFIX");

	static Server hosted;

	static bool IsUnlockFixture => Mode?.Contains("unlock-", StringComparison.Ordinal) == true;
	static bool IsUnlockCampaign => Mode.EndsWith("-campaign", StringComparison.Ordinal);
	static string UnlockSave => $"{UnlockSavePrefix}-unlock-{(IsUnlockCampaign ? "private" : "hosted")}.orasav";

	static void StartUnlockFixture()
	{
		var folder = IsUnlockCampaign ? "primitive-01" : "2-one-vs-one";
		var map = Game.ModData.MapCache.Single(m => Path.GetFileName(m.Path) == folder);

		if (Mode.StartsWith("resume-", StringComparison.Ordinal))
		{
			Game.CreateAndStartLocalServer(map.Uid,
			[
				Order.FromTargetString("LoadGameSave", UnlockSave, true),
				Order.Command($"state {Session.ClientState.Ready}"),
			]);
			return;
		}

		if (IsUnlockCampaign)
		{
			Game.CreateAndStartLocalServer(map.Uid, [Order.Command($"state {Session.ClientState.Ready}")]);
			return;
		}

		ConnectionTarget target;
		if (Mode == "unlock-hosted")
		{
			var settings = new ServerSettings { Map = map.Uid, AdvertiseOnline = false, AdvertiseOnLocalNetwork = false, EnableGeoIP = false };
			hosted = new Server([new IPEndPoint(IPAddress.Loopback, 0)], settings, Game.ModData, ServerType.Multiplayer);
			target = hosted.GetEndpointForLocalConnection();
		}
		else
			target = Game.CreateLocalServer(map.Uid, isSkirmish: true);

		var manager = Game.JoinServer(target, "", recordReplay: Mode == "unlock-hosted");
		Game.LobbyInfoChanged += SetUpSkirmish;
		void SetUpSkirmish()
		{
			if (manager.LocalClient == null || !manager.LobbyInfo.Slots.ContainsKey("Multi1"))
				return;

			Game.LobbyInfoChanged -= SetUpSkirmish;
			var index = manager.LocalClient.Index;
			manager.IssueOrder(Order.Command($"faction {index} primitive"));
			Game.LobbyInfoChanged += StartWithBot;
			manager.IssueOrder(Order.Command($"slot_bot Multi1 {index} easy"));
		}

		void StartWithBot()
		{
			var bot = manager.LobbyInfo.ClientInSlot("Multi1");
			if (bot == null)
				return;

			Game.LobbyInfoChanged -= StartWithBot;
			manager.IssueOrder(Order.Command($"faction {bot.Index} primitive"));
			manager.IssueOrder(Order.Command($"state {Session.ClientState.Ready}"));
			manager.IssueOrder(Order.Command("startgame"));
		}
	}

	static void ProbeUnlockFixture(World world, Player player)
	{
		var techTree = player.PlayerActor.Trait<TechTree>();
		var cash = player.PlayerActor.Trait<PlayerResources>();
		var prerequisites = world.Map.Rules.Actors[Tower].TraitInfo<BuildableInfo>().Prerequisites;
		Check(prerequisites.SequenceEqual(IsUnlockCampaign ? ["~disabled"] : ["primitive-powerhouse"]),
			IsUnlockCampaign ? "converted campaign marks the tower ~disabled" : "normal tower requires a powerhouse");

		bool HasSite() => world.Actors.Any(a => a.Owner == player && a.Info.Name == Tower && a.TraitOrDefault<UnderConstruction>() != null);
		bool SubmitDirect() => (bool)typeof(PwReleaseCheats).GetMethod("TrySubmit", BindingFlags.NonPublic | BindingFlags.Static)
			.Invoke(null, [world, UnlockPhrase]);

		if (world.IsReplay)
		{
			Check(!SubmitDirect(), "replay rejects new cheat submission");
			AtTick(world, 100, () =>
			{
				Check(HasSite() == IsUnlockCampaign && !techTree.HasPrerequisites(prerequisites),
					IsUnlockCampaign ? "private replay reconstructs the restricted build" : "hosted replay rejects the recorded forged unlock");
				Console.WriteLine($"UNLOCK_FIXTURE {Mode} PASS");
			});
			return;
		}

		var entry = Ui.Root.Get<TextFieldWidget>("CHAT_TEXTFIELD");
		Actor Worker() => world.Actors.First(a => a.Owner == player && a.Info.Name == "primitive-buildman" && !a.IsDead);

		if (Mode.StartsWith("resume-", StringComparison.Ordinal))
		{
			Check(world.IsLoadingGameSave && !SubmitDirect(), "save reconstruction rejects new cheat submission");
			Game.RunAfterDelay(1, ResumeWhenLoaded);
			return;
		}

		var isHosted = Mode == "unlock-hosted";
		AtTick(world, 10, () =>
		{
			SelectWorker(world, Worker());
			if (IsUnlockCampaign)
				Submit(entry, BerryPhrase); // Fund the later construction and production controls through an ordinary order.
			else
				Check(cash.GetCashAndResources() >= Cost(world, Tower), "starting berries cover tower placement");

			foreach (var rejected in new[] { "unlock buildings", "unlock buildings!", "Unlock buildings.", "unlock  buildings." })
				Submit(entry, rejected);

			if (isHosted)
			{
				Submit(entry, UnlockPhrase);
				world.IssueOrder(new Order(UnlockOrder, player.PlayerActor, false));
			}
		});

		var before = 0;
		AtTick(world, 30, () =>
		{
			Check(PaletteSlot(world, Tower).IsDisabled(), "palette enforces missing building prerequisite");
			Check(!techTree.HasPrerequisites(prerequisites), "building prerequisite is unmet");
			Check(TextNotificationsManager.Notifications.Any(n => n.Text == (isHosted ? UnlockPhrase : "unlock buildings!")),
				isHosted ? "hosted literal remains ordinary chat" : "rejected punctuation remains ordinary chat");
			before = cash.Spent;
			world.IssueOrder(BuildOrder(world, Worker(), Tower, FreeCell(world, Worker(), Tower)));
		});
		AtTick(world, 50, () =>
		{
			Check(!HasSite() && cash.Spent == before,
				isHosted ? "hosted phrase and forged order leave placement locked" : "locked build order creates no site and charges nothing");
			if (!isHosted)
			{
				Submit(entry, UnlockPhrase);
				Submit(entry, UnlockPhrase);
			}
		});
		AtTick(world, 70, () =>
		{
			if (isHosted)
				return;

			Check(!TextNotificationsManager.Notifications.Any(n => n.Text == UnlockPhrase), "private literal is consumed by the chat wrapper");
			Check(!PaletteSlot(world, Tower).IsDisabled() && !techTree.HasPrerequisites(prerequisites),
				"repeat activation unlocks the palette without granting tech prerequisites");
			Check(world.LocalPlayer == player && Game.IsCurrentWorld(world) && !world.IsGameOver, "activation preserves the current match");
			CheckBuilderControls(world, Worker());
			if (IsUnlockCampaign)
				CheckCampaignQueues(world, player);
			else
				CheckOtherPlayer(world, player);
			Check(!HasSite() && cash.Spent == before, "placement and roster controls create no tower and charge nothing");
			PlaceFromPalette(world, Worker(), Tower);
		});
		AtTick(world, 95, () =>
		{
			if (!isHosted)
				Check(HasSite() && cash.Spent == before + Cost(world, Tower), "palette targeting creates a site and charges the normal cost");
			if (IsUnlockCampaign)
			{
				CheckCampaignProgress(world);
				world.RequestGameSave(UnlockSave, false);
			}
			else if (isHosted)
				world.RequestGameSave(UnlockSave, false);
		});
		AtTick(world, IsUnlockCampaign ? 275 : 125, () =>
		{
			if (Mode != "unlock-skirmish")
				Check(Directory.EnumerateFiles(Platform.SupportDir, UnlockSave, SearchOption.AllDirectories).Any(), "game wrote the requested save");

			CompleteUnlockFixture();
		});

		void ResumeWhenLoaded()
		{
			var resume = Ui.Root.GetOrNull("MENU_ROOT")?.GetOrNull<ButtonWidget>("RESUME");
			if (world.IsLoadingGameSave || resume == null)
			{
				Game.RunAfterDelay(1, ResumeWhenLoaded);
				return;
			}

			resume.OnClick();
			SelectWorker(world, Worker());
			AtTick(world, world.WorldTick + 10, () =>
			{
				Check(HasSite() == IsUnlockCampaign && PaletteSlot(world, Tower).IsDisabled() != IsUnlockCampaign,
					IsUnlockCampaign ? "private save reconstructs the site and unlocked palette" : "hosted save keeps recorded unlock and build ineligible");
				if (IsUnlockCampaign)
					CheckCampaignProgress(world);
				else
					Submit(entry, UnlockPhrase);
			});
			AtTick(world, world.WorldTick + 25, () =>
			{
				Check(!PaletteSlot(world, Tower).IsDisabled(), "private resumed session has an unlocked palette");
				if (!IsUnlockCampaign)
					PlaceFromPalette(world, Worker(), Tower);
			});
			AtTick(world, world.WorldTick + 45, () =>
			{
				Check(HasSite(), "resumed game has the restricted construction site");
				CompleteUnlockFixture();
			});
		}
	}

	static void CheckBuilderControls(World world, Actor worker)
	{
		var cash = worker.Owner.PlayerActor.Trait<PlayerResources>();
		var spent = cash.Spent;
		var occupied = world.Actors.First(a => a.Owner == worker.Owner && a.Info.Name == "primitive-sanctuary").Location;
		var tower = world.Map.Rules.Actors[Tower];
		Check(!Builder.CanPlace(world, worker, tower, tower.TraitInfo<BuildingInfo>(), occupied), "occupied control fails the footprint check");

		var builder = (IResolveOrder)worker.Trait<Builder>();
		builder.ResolveOrder(worker, BuildOrder(world, worker, Tower, occupied));
		const string Foreign = "demon-tomb";
		var foreignCell = FreeCell(world, worker, Foreign);
		Check(!worker.Trait<Builder>().CanBuild(Foreign), "foreign building is outside the worker roster");
		builder.ResolveOrder(worker, BuildOrder(world, worker, Foreign, foreignCell));
		if (!IsUnlockCampaign)
		{
			SwitchBuildingGroup(world, "SLOT_15");
			Check(cash.GetCashAndResources() < Cost(world, SkyHouse) && PaletteSlot(world, SkyHouse).IsDisabled(),
				"unlocked palette still disables an unaffordable building");
			builder.ResolveOrder(worker, BuildOrder(world, worker, SkyHouse, FreeCell(world, worker, SkyHouse)));
			SwitchBuildingGroup(world, "SLOT_14");
		}

		world.AddFrameEndTask(w =>
		{
			Check(cash.Spent == spent && !w.Actors.Any(a => a.Owner == worker.Owner
				&& (a.Info.Name == Foreign || a.Info.Name == Tower && a.Location == occupied
				|| !IsUnlockCampaign && a.Info.Name == SkyHouse)), "authoritative placement, roster and cost controls reject construction");
		});
	}

	static void CheckOtherPlayer(World world, Player player)
	{
		var other = world.Players.Single(p => p.IsBot && !p.NonCombatant);
		var worker = world.Actors.First(a => a.Owner == other && a.Info.Name == "primitive-buildman");
		var cash = other.PlayerActor.Trait<PlayerResources>();
		var prerequisites = world.Map.Rules.Actors[Tower].TraitInfo<BuildableInfo>().Prerequisites;
		Check(other != player && !other.PlayerActor.Trait<TechTree>().HasPrerequisites(prerequisites),
			"other player's worker lacks the same prerequisite");
		var cost = Cost(world, Tower);
		cash.GiveCash(cost);
		Check(cash.GetCashAndResources() >= cost, "other player can afford the isolated build attempt");
		var before = cash.Spent;
		var cell = FreeCell(world, worker, Tower);
		((IResolveOrder)worker.Trait<Builder>()).ResolveOrder(worker, BuildOrder(world, worker, Tower, cell));
		Check(cash.Spent == before, "other player's build attempt charges nothing");
		world.AddFrameEndTask(w => Check(!w.Actors.Any(a => a.Owner == other && a.Info.Name == Tower && a.Location == cell),
			"other player's authoritative build remains locked"));
	}

	static void CheckCampaignQueues(World world, Player player)
	{
		foreach (var (building, item) in new[]
		{
			("primitive-powerhouse", "primitive-giant"),
			("primitive-sanctuary", "primitive-upgrade-level-up-exp-2"),
		})
		{
			var producer = world.Actors.First(a => a.Owner == player && a.Info.Name == building);
			var queue = producer.Trait<ProductionQueue>();
			var requirements = world.Map.Rules.Actors[item].TraitInfo<BuildableInfo>().Prerequisites;
			Check(!player.PlayerActor.Trait<TechTree>().HasPrerequisites(requirements), $"{item} prerequisite stays unmet");
			world.IssueOrder(Order.StartProduction(producer, item, 1));
			AtTick(world, world.WorldTick + 20, () => Check(!queue.AllQueued().Any(p => p.Item == item), $"{item} order stays locked"));
		}
	}

	static void CheckCampaignProgress(World world)
	{
		Check(Game.IsCurrentWorld(world) && world.LocalPlayer.WinState == WinState.Undefined
			&& !PwCampaignProgress.HasWon("primitive-01") && !PwCampaignProgress.IsOpen("primitive", 2),
			"campaign result and next-mission access remain unchanged");
	}

	static void SelectWorker(World world, Actor worker)
	{
		world.Selection.Combine(world, [worker], false, false);
		Sync.RunUnsynced(world, Ui.Tick);
		var group = Ui.Root.Get("COMMAND_PANEL").Get<SlotButtonWidget>("SLOT_14");
		Check(group.IsVisible() && !group.IsDisabled(), "selected worker offers the basic buildings including Stone Tower");
		Sync.RunUnsynced(world, group.OnClick);
	}

	static void SwitchBuildingGroup(World world, string group)
	{
		var panel = Ui.Root.Get("COMMAND_PANEL");
		var cancel = FluentProvider.GetMessage("button-cancel");
		var back = Enumerable.Range(6, 16).Select(i => panel.Get<SlotButtonWidget>($"SLOT_{i}"))
			.Single(s => s.IsVisible() && s.GetTooltipText() == cancel);
		Sync.RunUnsynced(world, back.OnClick);
		Sync.RunUnsynced(world, Ui.Tick);
		var button = panel.Get<SlotButtonWidget>(group);
		Check(button.IsVisible() && !button.IsDisabled(), $"worker can switch to {group}");
		Sync.RunUnsynced(world, button.OnClick);
		Sync.RunUnsynced(world, Ui.Tick);
	}

	static SlotButtonWidget PaletteSlot(World world, string building)
	{
		Sync.RunUnsynced(world, Ui.Tick);
		var panel = Ui.Root.Get("COMMAND_PANEL");
		var info = world.Map.Rules.Actors[building];
		var name = FluentProvider.GetMessage(info.TraitInfo<TooltipInfo>().Name);
		var tooltip = FluentProvider.GetMessage("tooltip-slot", "name", name, "cost", Cost(world, building));
		return Enumerable.Range(6, 16).Select(i => panel.Get<SlotButtonWidget>($"SLOT_{i}"))
			.Single(s => s.IsVisible() && s.GetTooltipText() == tooltip);
	}

	static CPos FreeCell(World world, Actor worker, string building)
	{
		var info = world.Map.Rules.Actors[building];
		var footprint = info.TraitInfo<BuildingInfo>();
		return world.Map.AllCells.Where(c => world.Map.Contains(c) && Builder.CanPlace(world, worker, info, footprint, c))
			.OrderBy(c => (c - worker.Location).LengthSquared).First();
	}

	static int Cost(World world, string building) => world.Map.Rules.Actors[building].TraitInfo<ValuedInfo>().Cost;

	static Order BuildOrder(World world, Actor worker, string building, CPos cell) =>
		new(Builder.OrderID, worker, Target.FromCell(world, cell), false) { TargetString = building };

	static void PlaceFromPalette(World world, Actor worker, string building)
	{
		var slot = PaletteSlot(world, building);
		Check(!slot.IsDisabled(), "target building is enabled in the worker palette");
		var order = Sync.RunUnsynced(world, () =>
		{
			slot.OnClick();
			var generator = world.OrderGenerator;
			Check(generator is BuildAtCellOrderGenerator, "palette click enters the build targeting mode");
			var cell = FreeCell(world, worker, building);
			var click = new MouseInput(MouseInputEvent.Up, generator.ActionButton, default, default, Modifiers.None, 1);
			return generator.Order(world, cell, default, click).Single();
		});
		Check(order.OrderString == Builder.OrderID && order.Subject == worker && order.TargetString == building,
			"placement click issues PwBuildAt on the selected worker");
		world.IssueOrder(order);
	}

	static void CompleteUnlockFixture()
	{
		Console.WriteLine($"UNLOCK_FIXTURE {Mode} PASS");
		Finish();
	}
}
