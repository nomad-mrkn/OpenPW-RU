using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Effects;
using OpenRA.FileFormats;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Effects;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Network;
using OpenRA.Orders;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
var (engine, modsPath, support) = (args[0], args[1], args[2]);
Platform.OverrideEngineDir(engine);
Platform.OverrideSupportDir(support);
Platform.OverrideLogDir(support);
using var logging = new DisposableAction(Log.Dispose, () => { });
foreach (var channel in new[] { "debug", "perf", "sound" })
	Log.AddChannel(channel, $"{channel}.log");
Game.Settings = new Settings(Path.Combine(support, "settings.yaml"), new Arguments(["Game.Platform=Null", "Game.MouseControlStyle=Modern"]));
var platformAssembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "OpenRA.Platforms.Null.dll"));
var platform = (IPlatform)Activator.CreateInstance(platformAssembly.GetType("OpenRA.Platforms.Null.NullPlatform", true));
using var graphics = Game.Renderer = new Renderer(platform, Game.Settings.Graphics, 256);
Game.Sound = new Sound(platform, Game.Settings.Sound);

var fixture = Path.Combine(modsPath, "fixture");
// Load the shipped queue and unit prices into the small synthetic map.
const string PowerHouse = "primitive-powerhouse";
const string PowerMan = "primitive-powerman";
var primitive = Path.Combine(AppContext.BaseDirectory, "Primitive");
var building = MiniYaml.FromFile(Path.Combine(primitive, "buildings.yaml")).Single(n => n.Key == PowerHouse);
var fighter = MiniYaml.FromFile(Path.Combine(primitive, "units.yaml")).Single(n => n.Key == PowerMan);
MiniYamlNode[] productionRules =
[
	new(PowerHouse, null, [new MiniYamlNode("Inherits", "rally-factory"),
		new MiniYamlNode("-Production", ""),
		building.Value.Nodes.Single(n => n.Key == "PwProduction"),
		building.Value.Nodes.Single(n => n.Key == "PwProductionQueue")]),
	// Use the fixture's foot locomotor without granting construction orders to the fighter.
	new(PowerMan, null, fighter.Value.Nodes.Where(n => n.Key is "Valued" or "Buildable" or "UsesPopulation")
		.Prepend(new MiniYamlNode("Inherits", "worker")).Append(new MiniYamlNode("-Builder", "")))
];
File.AppendAllText(Path.Combine(fixture, "rules.yaml"), "\n" + productionRules.WriteToString());
// The real rally indicator ticks its animation on the Null platform.
File.WriteAllBytes(Path.Combine(fixture, "flag.png"),
	new Png(new byte[] { 255, 255, 255, 255 }, SpriteFrameType.Rgba32, 1, 1).Save());
var installed = new InstalledMods([], [fixture]);
var assemblies = (Dictionary<string, Assembly>)typeof(ObjectCreator)
	.GetField("ResolvedAssemblies", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
foreach (var assembly in new[] { typeof(Production).Assembly, typeof(Builder).Assembly })
{
	using var stream = File.OpenRead(assembly.Location);
	assemblies.Add(CryptoUtil.SHA1Hash(stream), assembly);
}

using var mod = Game.ModData = new ModData(installed["fixture"], installed);
ChromeMetrics.Initialize(mod);
Game.Sound.Initialize(mod.SoundLoaders, mod.ModFiles);
FluentProvider.Initialize(mod.Manifest, mod.ModFiles);
Ui.Initialize(mod);

var mapPath = Path.Combine(fixture, "maps", "orders");
Directory.CreateDirectory(mapPath);
using var folder = new Folder(mapPath);
using (var template = new Map(mod, mod.DefaultTerrainInfo["TEST"], new Size(24, 24)))
{
	template.SetBounds(new PPos(1, 1), new PPos(22, 22));
	template.Save(folder);
}

mod.MapCache.LoadMaps(mod);
using var map = new Map(mod, folder);
map.Sequences.LoadSprites();
using var manager = new OrderManager(new EchoConnection());
using var world = (World)Activator.CreateInstance(typeof(World), Internal, null, [map, mod, manager, WorldType.Regular], null);
var local = new Player(world, null, new PlayerReference { Name = "Local", Faction = "primitive" }, world.SharedRandom);
var remote = new Player(world, null, new PlayerReference { Name = "Remote", Faction = "primitive" }, world.SharedRandom);
world.SetPlayers([local, remote], local);
using var renderer = (WorldRenderer)Activator.CreateInstance(typeof(WorldRenderer), Internal, null, [mod, world], null);
world.LoadComplete(renderer);
// Initialize the Null renderer's screen buffer through a normal UI-only frame.
graphics.BeginUI();
graphics.EndFrame(new DefaultInputHandler(world));
var money = local.PlayerActor.Trait<PlayerResources>();

// Stock House cost 200 and credited 150 at the cancel click. Two orders in the
// same frame may claim the same footprint, but only the placed site is paid for.
var worker = Spawn("worker", local, 3, 4);
var rivalWorker = Spawn("worker", local, 3, 5);
Require(PwPopulation.Used(local) == 2, "Both workers use supply before placement");
var location = new CPos(4, 4);
var build = Target.FromCell(world, location);
worker.ResolveOrder(new Order(Builder.OrderID, worker, Target.FromActor(rivalWorker), false) { TargetString = "house" });
Place(worker, build);
Place(rivalWorker, build);
Tick(1);
var site = world.Actors.Single(a => a.Info.Name == "house");
Require(money.Cash == 800, "Only the accepted construction debits the stock House cost");
Tick(12);
Require(!worker.IsInWorld && site.Trait<UnderConstruction>().Builder == worker,
	"Worker enters the unfinished site through the construction activity");
Require(PwPopulation.Used(local) == 2 && PwPopulation.Capacity(local) == 0, "Inside builder keeps supply while the site provides none");
var cancel = new Order(UnderConstruction.CancelOrderID, site, false);
site.ResolveOrder(cancel);
site.ResolveOrder(cancel);
Require(money.Cash == 950, "Cancelling refunds 150 exactly once");
Require(!rivalWorker.Trait<Builder>().CanResume(rivalWorker, site), "Cancellation closes the site to resume orders");
Tick(1);
Require(site.Disposed && worker.IsInWorld && worker.Location != location, "Cancel frees the footprint and releases the builder");
Require(PwPopulation.Used(local) == 2, "Returning builder counts exactly once after cancellation");
var finished = Spawn("house", local, 4, 6);
finished.ResolveOrder(new Order(UnderConstruction.CancelOrderID, finished, false));
Tick(1);
Require(finished.IsInWorld && money.Cash == 950, "A finished building cannot receive a cancellation refund");
Console.WriteLine("Construction: 200 debit, 150 refund, duplicate placement and cancel, worker release");

var factory = Spawn("factory", local, 9, 5);
var otherFactory = Spawn("factory", local, 9, 8);
var queue = factory.Trait<PwProductionQueue>();
var upgrades = local.PlayerActor.Trait<PwUpgrades>();
var techTree = local.PlayerActor.Trait<TechTree>();
techTree.Update();
CheckResearchPanel();
money.Cash = 900;
money.AddStorageCapacity(100);
money.GiveResources(100);
Start(factory, "research-a");
Start(factory, "research-b");
Start(factory, "research-c", true);
Start(otherFactory, "research-b");
Start(factory, "research-a2");
Require(Names().SequenceEqual(["research-a", "research-b", "research-c"]), "Research reserves FIFO positions despite the priority flag");
Require(otherFactory.Trait<PwProductionQueue>().CurrentItem() == null, "One upgrade level cannot occupy two buildings");
Require(money.Cash == 100 && money.Resources == 0, "Active and pending research reserve the full price immediately");
Tick(5);
Require(money.Cash == 100 && money.Resources == 0, "Advancing prepaid research leaves both balances stable");
Cancel(factory, "research-b");
Require(Names().SequenceEqual(["research-a", "research-c"]) && money.Cash == 600 && money.Resources == 0,
	"Removing pending research credits 500 and keeps the active and next entries ordered");
Cancel(factory, "research-a");
Require(Names().SequenceEqual(["research-c"]) && money.Cash == 600 && money.Resources == 100,
	"Active research cancellation returns the full original balance even after progress");
Tick(16);
Require(upgrades.IsResearched("research-c") && !upgrades.IsResearched("research-a") && !upgrades.IsResearched("research-b"),
	"Only the retained entry completes");
Start(factory, "research-a");
Start(factory, "research-b");
Require(Names().SequenceEqual(["research-a", "research-b"]), "Cancelled entries may be re-submitted");
Tick(16);
Require(upgrades.IsResearched("research-a") && queue.CurrentItem()?.Item == "research-b", "Second entry advances after first completes");
Tick(16);
Require(upgrades.IsResearched("research-b"), "Second entry completes");
techTree.Update();
Start(factory, "research-a2");
Require(queue.CurrentItem()?.Item == "research-a2", "Next level becomes available after its prerequisite");
Cancel(factory, "research-a2");
Require(money.Cash == 100 && money.Resources == 0, "Completed research costs are charged only once");
Start(factory, "trainee");
Require(money.Cash == 100, "Ordinary training retains installments");
Tick(10);
Require(money.Cash == 20 && world.Actors.Any(a => a.Info.Name == "trainee"), "Ordinary production pays and spawns the unit");
Start(factory, "research-a2");
Require(queue.CurrentItem() == null && money.Cash == 20, "Unaffordable research cannot join the queue");
Console.WriteLine("Research: upfront debit, pending and active refunds, FIFO, prerequisites, ordinary training");

Spawn("worker", local, 3, 8);
Spawn("worker", local, 4, 8);
Spawn("worker", local, 5, 8);
money.Cash = 400;
Require(PwPopulation.Used(local) == 5 && PwPopulation.Capacity(local) == 9, "Worker training starts at 5/9");
var workers = otherFactory.Trait<PwProductionQueue>();
Start(otherFactory, "worker");
Start(otherFactory, "worker");
Tick(2);
Require(money.Cash == 200 && PwPopulation.Used(local) == 6 && workers.AllQueued().Count() == 2 && !workers.AllQueued().Last().Started,
	"Both workers cost 100 on entry but only the first uses supply");
Cancel(otherFactory, "worker");
Require(money.Cash == 300 && PwPopulation.Used(local) == 6, "Cancelling a pending worker refunds it without touching active supply");
Start(otherFactory, "worker");
Tick(4);
Require(money.Cash == 200 && PwPopulation.Used(local) == 7 && workers.AllQueued().Single().Started,
	"Finishing the first worker activates the second without a second debit");
Cancel(otherFactory, "worker");
Require(money.Cash == 300 && PwPopulation.Used(local) == 6, "Cancelling the active worker returns prepaid cash and supply");
var sixth = world.Actors.Single(a => a.Info.Name == "worker" && a.Location == new CPos(10, 8));
sixth.Trait<IPositionable>().SetPosition(sixth, new CPos(6, 9));
Spawn("worker", local, 6, 8);
Spawn("worker", local, 7, 8);
Start(otherFactory, "worker");
Start(otherFactory, "worker");
Tick(1);
Require(money.Cash == 100 && PwPopulation.Used(local) == 9 && workers.AllQueued().Count() == 2,
	"Only one remaining supply slot is needed to train the first of two workers");
Tick(8);
Require(PwPopulation.Used(local) == 9 && !workers.AllQueued().Single().Started,
	"A prepaid worker waits if the previous completion filled the final slot");
sixth.Dispose();
Tick(2);
Require(PwPopulation.Used(local) == 9 && workers.CurrentItem().Started && money.Cash == 100,
	"The waiting worker claims freed supply without charging again");
Cancel(otherFactory, "worker");
Require(PwPopulation.Used(local) == 8 && money.Cash == 200, "A promoted order refunds once");
Console.WriteLine("FIX01_ECONOMY PASS");

var tower = Spawn("tower", local, 14, 15);
var friendly = Spawn("victim", local, 15, 15);
var hostile = Spawn("victim", remote, 16, 16);
var distant = Spawn("victim", remote, 20, 20);
var unfinishedTower = world.CreateActor("tower",
	[new OwnerInit(local), new LocationInit(new CPos(14, 18)), new UnderConstructionInit()]);
var defense = tower.Trait<PwDefenseAttack>();
Require(defense.CanAim(tower) && defense.CanTarget(tower, friendly) && defense.CanTarget(tower, hostile),
	"Finished tower explicitly targets visible friendly and hostile actors");
Require(!defense.CanTarget(tower, tower) && !unfinishedTower.Trait<PwDefenseAttack>().CanAim(unfinishedTower),
	"Self and building under construction cannot be used for a shot");
Tick(1);
// The real input path uses the screen map populated by the render tick.
Sync.RunUnsynced(world, () => world.TickRender(renderer));
var point = renderer.ScreenPxPosition(friendly.CenterPosition);
var terrainPoint = renderer.ScreenPxPosition(map.CenterOfCell(new CPos(12, 16)));
Require(world.ScreenMap.ActorsAtMouse(point).Any(entry => entry.Actor == friendly),
	"The render tick registers the friendly target at the probe's click position");
IOrderGenerator Aim()
{
	world.OrderGenerator = new DefenseAttackOrderGenerator(tower, defense);
	return world.OrderGenerator;
}

var shot = Sync.RunUnsynced(world, () =>
{
	var targeting = Aim();
	Require(!targeting.Order(world, CPos.Zero, point, Mouse(MouseButton.Left, MouseInputEvent.Down)).Any()
		&& world.OrderGenerator == targeting, "Press leaves target mode active until mouse release");
	var order = targeting.Order(world, CPos.Zero, point, Mouse(MouseButton.Left, MouseInputEvent.Up)).Single();
	Require(order.Target.Actor == friendly && world.OrderGenerator != targeting, "Confirmation issues an actor order and exits the mode");
	targeting = Aim();
	Require(!targeting.Order(world, CPos.Zero, terrainPoint, Mouse(MouseButton.Left, MouseInputEvent.Up)).Any()
		&& world.OrderGenerator != targeting, "Ground click exits mode without issuing a shot");
	targeting = Aim();
	Require(!targeting.Order(world, CPos.Zero, point, Mouse(MouseButton.Right, MouseInputEvent.Up)).Any()
		&& world.OrderGenerator != targeting, "Right click cancels targeting");
	return order;
});
tower.ResolveOrder(new Order(PwDefenseAttack.OrderID, tower, Target.FromActor(distant), false));
tower.ResolveOrder(new Order(PwDefenseAttack.OrderID, tower, Target.FromCell(world, distant.Location), false));
unfinishedTower.ResolveOrder(new Order(PwDefenseAttack.OrderID, unfinishedTower, Target.FromActor(friendly), false));
Tick(2);
Require(tower.CurrentActivity == null && unfinishedTower.CurrentActivity == null, "Invalid orders leave both towers idle");
tower.ResolveOrder(shot);
Tick(3);
Require(Health(friendly) < 100 && Health(hostile) == 100, "Explicit friendly shot deals damage to the chosen actor only");
tower.ResolveOrder(new Order(PwDefenseAttack.OrderID, tower, Target.FromActor(hostile), false));
Tick(8);
Require(Health(hostile) < 100 && Health(distant) == 100, "Tower retargets an enemy in reach and ignores distant targets");
Console.WriteLine("Defense: targeting controls, friendly fire, enemy retargeting, range and incomplete defenses");
CheckQueueCost();
CheckApproachPayment();
CheckWizardRepair();
Console.WriteLine("OPW41_CONSTRUCTION_ORDERS_FOCUSED PASS");
Console.WriteLine("OPW41_CONSTRUCTION_PANEL_CANCEL PASS");

WPos[] RallyMarkers() => world.Effects.OfType<RallyPointIndicator>()
	.SelectMany(effect => ((IEffectAboveShroud)effect).RenderAboveShroud(renderer)).Select(r => r.Pos).ToArray();

void CheckApproachPayment()
{
	money.Cash = 400;
	var builder = Spawn("audit-builder", local, 2, 2);
	var destination = Target.FromCell(world, new CPos(9, 2));
	builder.ResolveOrder(new Order(Builder.OrderID, builder, destination, false) { TargetString = "approach-house" });
	var start = builder.CenterPosition;
	var walked = false;
	for (var tick = 0; tick < 200; tick++)
	{
		Require(money.Cash == 400, "House charged before placement");
		Tick(1);
		if (world.Actors.Any(a => a.Info.Name == "approach-house"))
		{
			Require(walked && money.Cash == 200, "House must cost 200 on the first site tick after walking");
			Tick(2);
			Require(money.Cash == 200, "Entering the site incurred a second charge");
			Console.WriteLine("TECH-001 PASS");
			return;
		}

		walked |= builder.CenterPosition != start;
	}

	throw new InvalidOperationException("Builder never placed the house");
}

void CheckWizardRepair()
{
	// E1-22. Isolate the repair clock from pathfinding by staggering arrivals at the HQ edge.
	var hq = Spawn("audit-heaven", local, 15, 2);
	hq.Trait<IHealth>().InflictDamage(hq, hq, new Damage(270), true);
	money.Cash = 400;
	Require(Health(hq) == 3730, "E1 starting damage");
	while (world.WorldTick % 8 != 0)
		Tick(1);

	int[] arrival = [0, 8, 16, 16, 88];
	int[] expected = [3735, 3745, 3765, 3785, 3805, 3825, 3845, 3865, 3885, 3905, 3925, 3950, 3975, 4000];
	var pulse = 0;
	for (var t = 0; t < 144; t++)
	{
		for (var i = 0; i < arrival.Length; i++)
			if (t == arrival[i])
			{
				var wizard = Spawn("audit-wizard", local, 15 + i, 1);
				wizard.ResolveOrder(new Order(Builder.RepairOrderID, wizard, Target.FromActor(hq), false));
			}

		Tick(1);
		if (t >= 23 && (t - 23) % 8 == 0 && pulse < expected.Length)
			pulse++;
		var hp = pulse == 0 ? 3730 : expected[pulse - 1];
		Require(Health(hq) == hp && money.Cash == 400 - (hp - 3730) / 5 * 2,
			$"Wizard repair at +{t + 1}: HP {Health(hq)}, cash {money.Cash}, expected HP {hp}");
	}

	Console.WriteLine("TECH-005 PASS");
}

void CheckRally(Actor producer, Widget widget, CommandPanelLogic panel)
{
	var waypoint = new CPos(18, 11);
	var destination = new CPos(18, 18);
	var exit = new CPos(13, 11);
	var rally = producer.Trait<RallyPoint>();

	void SetPoint(Actor selected, CPos cell, bool queued)
	{
		var order = Sync.RunUnsynced(world, () =>
		{
			panel.Tick();
			var button = widget.Get<SlotButtonWidget>($"SLOT_{CommandPanelLogic.OrderSlots + 2}");
			Require(button.IsVisible() && !button.IsDisabled(), "The selected Sanctuary exposes the rally action");
			button.OnClick();
			var targeting = world.OrderGenerator;
			var pixel = renderer.ScreenPxPosition(map.CenterOfCell(cell));
			var down = Mouse(MouseButton.Left, MouseInputEvent.Down) with { Modifiers = queued ? Modifiers.Shift : Modifiers.None };
			Require(!targeting.Order(world, cell, pixel, down).Any() && world.OrderGenerator == targeting,
				"Pressing the mouse must not commit a rally point");
			var result = targeting.Order(world, cell, pixel, down with { Event = MouseInputEvent.Up }).Single();
			Require(world.OrderGenerator != targeting && result.OrderString == "SetRallyPoint" && result.Subject == selected &&
				result.Queued == queued && map.CellContaining(result.Target.CenterPosition) == cell,
				"Releasing the mouse issues one rally order for the selected producer and exits targeting");
			return result;
		});

		selected.ResolveOrder(order);
	}

	SetPoint(producer, new CPos(15, 14), false);
	SetPoint(producer, waypoint, false);
	Require(rally.Path.SequenceEqual([waypoint]), "A new rally order replaces the previous route");
	SetPoint(producer, destination, true);
	Require(rally.Path.SequenceEqual([waypoint, destination]), "Shift appends the destination after the first rally point");
	renderer.AddPalette(rally.PaletteName, new ImmutablePalette(Enumerable.Repeat(0xffffffffu, 256)));
	Tick(1);
	var markers = RallyMarkers();
	Require(markers.Length == 2 && markers.All(pos => pos == map.CenterOfCell(destination)),
		"Show the rally marker on the last waypoint of the selected producer");
	world.Selection.Remove(producer);
	Require(RallyMarkers().Length == 0, "Hide rally markers after deselection");
	world.Selection.Add(producer);
	Require(RallyMarkers().SequenceEqual(markers), "Reselecting the producer must restore both rally sprites");
	Console.WriteLine($"RALLY_INDICATOR PASS target={destination} sprites={markers.Length} deselected=0");

	var cash = money.Cash;
	var prior = world.Actors.ToHashSet();
	Start(producer, "worker");
	Actor trained = null;
	var reached = false;
	for (var tick = 0; tick < 400; tick++)
	{
		Tick(1);
		if (trained == null)
		{
			trained = world.Actors.SingleOrDefault(a => a.Info.Name == "worker" && a.Owner == local && !prior.Contains(a));
			if (trained == null)
				continue;

			Require(trained.Location == exit, $"Worker left the wrong exit: {trained.Location}");
		}

		reached |= trained.Location == waypoint;
		Require(reached || trained.Location != destination, "The trained worker skipped its rally waypoint");
		if (trained.Location == destination && trained.IsIdle)
			break;
	}

	Require(trained != null && reached && trained.Location == destination && trained.IsIdle,
		$"Trained worker must visit {waypoint} then settle at {destination}, got {trained?.Location}, waypoint={reached}");
	Console.WriteLine($"OPW45AO_RALLY PASS exit={exit} waypoint={waypoint} destination={trained.Location}");
	trained.Dispose();
	Tick(1);
	money.Cash = cash;
	CheckTwoProducers(producer, SetPoint, widget, panel);
}

void CheckExplicitRally(Actor producer, Widget widget, CommandPanelLogic panel, Actor second, Actor witness)
{
	var controller = new PwWorldInteractionControllerWidget(world, renderer) { Id = "INTERACTION_CONTROLLER" };
	Ui.Root.AddChild(controller);
	var ui = mod.WidgetLoader.LoadWidget(new WidgetArgs
	{
		{ "modData", mod }, { "world", world }, { "worldRenderer", renderer },
	}, Ui.Root, "RALLY_FIXTURE");
	var radar = ui.Get<RadarWidget>("RADAR");
	var minimap = radar.Get<PwMinimapWidget>("PW_MINIMAP");
	for (var i = 0; i <= radar.AnimationLength; i++)
		radar.TickOuter();

	var rect = minimap.EventBounds;
	var start = rect.Location + new int2(83, 34);
	var end = new int2(rect.Right - 1, rect.Bottom - 1);
	var outside = new int2(rect.Right, start.Y);
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", Internal).GetValue(manager);
	Require(world.Selection.Actors.SequenceEqual([producer]) && pending.Count == 0, "Start with only the producer selected");

	void Send(MouseButton button, MouseInputEvent action, int2 point, Modifiers modifiers = Modifiers.None)
	{
		var input = Mouse(button, action) with { Location = point, Modifiers = modifiers };
		Require(Ui.HandleInput(input), $"Explicit rally must handle {button} {action}");
	}

	void Arm()
	{
		panel.Tick();
		var button = widget.Get<SlotButtonWidget>($"SLOT_{CommandPanelLogic.OrderSlots + 2}");
		Require(button.IsVisible() && !button.IsDisabled(), "Rally action must be available");
		button.OnClick();
		Require(world.OrderGenerator is AbilityOrderGenerator && pending.Count == 0, "Arm the rally action");
	}

	void Press(MouseButton button)
	{
		var mode = world.OrderGenerator;
		Send(button, MouseInputEvent.Down, start);
		Console.WriteLine($"EXPLICIT_DOWN {Game.Settings.Game.MouseControlStyle} {button} focus={minimap.HasMouseFocus} " +
			$"same={world.OrderGenerator == mode} orders={pending.Count}");
		Require(minimap.HasMouseFocus && world.OrderGenerator == mode && pending.Count == 0, "A rally press must wait for release");
	}

	var original = Game.Settings.Game.MouseControlStyle;
	Sync.RunUnsynced(world, () =>
	{
		foreach (var style in Enum.GetValues<MouseControlStyle>())
		{
			Game.Settings.Game.MouseControlStyle = style;
			Arm();
			var targeting = world.OrderGenerator;
			Send(MouseButton.Left, MouseInputEvent.Up, start);
			Require(world.OrderGenerator == targeting && pending.Count == 0, "Ignore a release without a matching press");
			Press(MouseButton.Left);
			Send(MouseButton.Left, MouseInputEvent.Up, outside);
			Require(!minimap.HasMouseFocus && pending.Count == 0 && world.OrderGenerator == targeting,
				"Releasing outside must drop capture and preserve targeting");
			Press(MouseButton.Right);
			Send(MouseButton.Right, MouseInputEvent.Up, start);
			Require(!minimap.HasMouseFocus && pending.Count == 0 && world.OrderGenerator is PwUnitOrderGenerator,
				"Right release cancels without a contextual order");

			Arm();
			Press(MouseButton.Left);
			world.CancelInputMode();
			Arm();
			var replacement = world.OrderGenerator;
			Send(MouseButton.Left, MouseInputEvent.Up, start);
			Require(!minimap.HasMouseFocus && pending.Count == 0 && world.OrderGenerator == replacement,
				"An old press must not confirm a new targeting mode");

			Press(MouseButton.Left);
			Require(minimap.YieldMouseFocus(default), "Release fixture capture");
			Send(MouseButton.Left, MouseInputEvent.Up, start);
			Require(!minimap.HasMouseFocus && pending.Count == 0 && world.OrderGenerator == replacement,
				"A release after loss of capture cannot issue a waypoint");

			Press(MouseButton.Left);
			var revision = world.Selection.Hash;
			world.Selection.Combine(world, [producer], false, false);
			Require(world.Selection.Hash != revision && world.OrderGenerator == replacement, "Reselect the same caster in rally mode");
			Send(MouseButton.Left, MouseInputEvent.Up, start);
			Require(!minimap.HasMouseFocus && pending.Count == 0 && world.OrderGenerator == replacement,
				"Reject a stale press after reselection");

			Press(MouseButton.Left);
			Send(MouseButton.Right, MouseInputEvent.Down, start);
			Send(MouseButton.Right, MouseInputEvent.Up, start);
			Console.WriteLine($"EXPLICIT_CHORD {style} focus={minimap.HasMouseFocus} same={world.OrderGenerator == replacement} orders={pending.Count}");
			Require(minimap.HasMouseFocus && pending.Count == 0 && world.OrderGenerator == replacement,
				"A second button must not steal an active rally press");
			Send(MouseButton.Left, MouseInputEvent.Up, start);
			var direct = pending.Single();
			Require(!minimap.HasMouseFocus && world.OrderGenerator is PwUnitOrderGenerator && direct.OrderString == "SetRallyPoint" &&
				direct.Subject == producer && !direct.Queued && map.CellContaining(direct.Target.CenterPosition) == new CPos(16, 7),
				"Left release must set the selected producer's rally point exactly once");
			pending.Clear();

			Arm();
			Press(MouseButton.Left);
			Send(MouseButton.Left, MouseInputEvent.Move, end);
			Require(pending.Count == 0 && minimap.HasMouseFocus, "Dragging must keep the order pending");
			Send(MouseButton.Left, MouseInputEvent.Up, end, Modifiers.Shift);
			var queued = pending.Single();
			var cell = map.CellContaining(queued.Target.CenterPosition);
			Require(!minimap.HasMouseFocus && world.OrderGenerator is PwUnitOrderGenerator && queued.OrderString == "SetRallyPoint" &&
				queued.Subject == producer && queued.Queued && cell == new CPos(map.Bounds.Right - 1, map.Bounds.Bottom - 1),
				"Use the release location and Shift state for the queued waypoint");
			pending.Clear();
			Console.WriteLine($"EXPLICIT_RALLY_RELEASE {style} PASS target=16,7 shift={cell} cancel=0 outside=0 replacement=0");
		}


		var rally = widget.Get<SlotButtonWidget>($"SLOT_{CommandPanelLogic.OrderSlots + 2}");
		var stale = 0;
		foreach (var style in Enum.GetValues<MouseControlStyle>())
		{
			Game.Settings.Game.MouseControlStyle = style;
			world.Selection.Combine(world, [producer, second], false, false);
			panel.Tick();
			Console.WriteLine($"GROUP_PANEL {style} AB visible={rally.IsVisible()}");
			foreach (var change in new[] { "stable", "queued", "retain", "return", "replace", "cancel" })
			{
				world.Selection.Combine(world, [producer], false, false);
				Arm();
				var mode = world.OrderGenerator;
				world.Selection.Combine(world, [producer, second], false, false);
				panel.Tick();
				Require(world.OrderGenerator == mode && world.Selection.Actors.Count == 2, "Keep A armed while selecting A+B");
				var button = change == "cancel" ? MouseButton.Right : MouseButton.Left;
				Press(button);
				var revision = world.Selection.Hash;
				if (change is "retain" or "return" or "cancel")
					world.Selection.Combine(world, [producer, witness], false, false);
				if (change == "return")
					world.Selection.Combine(world, [producer, second], false, false);
				if (change == "replace")
					world.Selection.Combine(world, [second, witness], false, false);
				var stable = change is "stable" or "queued";
				Require((world.Selection.Hash == revision) == stable, "Check the held selection revision");
				var same = world.OrderGenerator == mode;
				Require(same == (change != "replace"), "Only removing A should leave rally mode before release");
				var queued = change == "queued";
				Send(button, MouseInputEvent.Up, queued ? end : start, queued ? Modifiers.Shift : Modifiers.None);
				Console.WriteLine($"GROUP_MAP {style} {change} sameMode={same} focus={minimap.HasMouseFocus} orders={pending.Count} " +
					$"A={pending.Count(o => o.Subject == producer)} B={pending.Count(o => o.Subject == second)} C={pending.Count(o => o.Subject == witness)}");
				Require(!minimap.HasMouseFocus, "Release must clear capture");
				if (stable)
				{
					var sent = pending.Single();
					var target = queued ? new CPos(map.Bounds.Right - 1, map.Bounds.Bottom - 1) : new CPos(16, 7);
					Require(sent.Subject == producer && sent.OrderString == "SetRallyPoint" && sent.Queued == queued &&
						sent.Target.Type == TargetType.Terrain && map.CellContaining(sent.Target.CenterPosition) == target,
						"The explicit action stays bound to its original caster");
				}
				else
					Require(pending.Count == 0, "No stale order may cross a selection change");
				Require((world.OrderGenerator == mode) == (change is "retain" or "return"), "Retain unchanged mode after rejected confirmation only");
				pending.Clear();
				world.CancelInputMode();
			}

			foreach (var change in new[] { "stable", "retain", "return", "replace", "tick" })
			{
				world.Selection.Combine(world, [producer], false, false);
				panel.Tick();
				var bounds = rally.Bounds;
				rally.Bounds = new WidgetBounds(10, 10, 32, 32);
				var point = new int2(rally.RenderBounds.Left + 16, rally.RenderBounds.Top + 16);
				var down = Mouse(MouseButton.Left, MouseInputEvent.Down) with { Location = point };
				Require(rally.IsVisible() && !rally.IsDisabled() && rally.HandleMouseInput(down) && rally.HasMouseFocus, "Press the rally slot for A");
				if (change is "retain" or "return")
					world.Selection.Combine(world, [producer, second], false, false);
				if (change == "return")
					world.Selection.Combine(world, [producer], false, false);
				if (change is "replace" or "tick")
					world.Selection.Combine(world, [second, witness], false, false);
				if (change == "tick")
					panel.Tick();
				rally.HandleMouseInput(down with { Event = MouseInputEvent.Up });
				rally.Bounds = bounds;
				Require(!rally.HasMouseFocus && pending.Count == 0, "The slot release must clear capture without issuing an order");
				var armed = world.OrderGenerator is AbilityOrderGenerator;
				if (armed)
				{
					Press(MouseButton.Left);
					Send(MouseButton.Left, MouseInputEvent.Up, start);
				}

				Console.WriteLine($"GROUP_SLOT {style} {change} armed={armed} selectedA={world.Selection.Contains(producer)} orders={pending.Count} " +
					$"A={pending.Count(o => o.Subject == producer)} B={pending.Count(o => o.Subject == second)} C={pending.Count(o => o.Subject == witness)}");
				if (change == "stable")
					Require(armed && pending.Single().Subject == producer, "A stable panel gesture must still work");
				else if (armed || pending.Count != 0)
					stale++;
				pending.Clear();
				world.CancelInputMode();
			}
		}

		world.Selection.Combine(world, [producer], false, false);
		Console.WriteLine($"GROUP_REGRESSION stale={stale}");
		Require(stale == 0, "A stale panel press must not arm a new rally action");

		Game.Settings.Game.MouseControlStyle = original;
	});
	Ui.Root.RemoveChild(ui);
	Ui.Root.RemoveChild(controller);
}

void CheckMinimap(Actor first, Actor second, Actor witness)
{
	var ui = mod.WidgetLoader.LoadWidget(new WidgetArgs
	{
		{ "modData", mod }, { "world", world }, { "worldRenderer", renderer },
	}, Ui.Root, "RALLY_FIXTURE");
	var radar = ui.Get<RadarWidget>("RADAR");
	var minimap = radar.Get<PwMinimapWidget>("PW_MINIMAP");
	for (var i = 0; i <= radar.AnimationLength; i++)
		radar.TickOuter();

	var rect = minimap.EventBounds;
	Require(rect.Width == 118 && rect.Height == 118, $"Unexpected minimap rectangle {rect}");
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", Internal).GetValue(manager);
	Require(pending.Count == 0 && world.OrderGenerator is PwUnitOrderGenerator { ActionButton: MouseButton.Right },
		"Use the OpenPW modern controls and start with an empty order buffer");

	void Send(MouseInputEvent action, int2 position, MouseButton button, Modifiers modifiers)
	{
		var input = Mouse(button, action) with { Location = position, Modifiers = modifiers };
		Require(Sync.RunUnsynced(world, () => Ui.HandleInput(input)), $"Minimap did not handle {button} {action}");
	}

	void Click(int2 point, MouseButton button, Modifiers modifiers, int2? release = null)
	{
		Send(MouseInputEvent.Down, point, button, modifiers);
		Require(minimap.HasMouseFocus && pending.Count == 0, "The minimap owns the press without issuing orders");
		Send(MouseInputEvent.Up, release ?? point, button, modifiers);
		Require(!minimap.HasMouseFocus, "The minimap must release mouse capture");
	}

	var firstRoute = first.Trait<RallyPoint>();
	var secondRoute = second.Trait<RallyPoint>();
	var third = witness.Trait<RallyPoint>();
	var expectedCell = new CPos(16, 7);
	var pixel = rect.Location + new int2((int)((expectedCell.X - map.Bounds.Left + 0.5f) * rect.Width / map.Bounds.Width),
		(int)((expectedCell.Y - map.Bounds.Top + 0.5f) * rect.Height / map.Bounds.Height));
	Click(pixel, MouseButton.Left, Modifiers.None);
	Require(pending.Count == 0, "Left-click must not issue a rally command");
	Click(pixel, MouseButton.Right, Modifiers.None, new int2(rect.Right, pixel.Y));
	Require(pending.Count == 0, "Release outside the minimap must not issue orders");

	void Apply(int2 point, CPos cell, bool queued, params Actor[] selected)
	{
		Click(point, MouseButton.Right, queued ? Modifiers.Shift : Modifiers.None);
		var orders = pending.Where(o => o.OrderString == "SetRallyPoint").ToArray();
		Console.WriteLine($"RALLY_MINIMAP pixel={point} expected={cell} shift={queued} selected={selected.Length} " +
			$"commands={string.Join(",", pending.Select(o => o.OrderString))} cells={string.Join(";", orders.Select(o => map.CellContaining(o.Target.CenterPosition)))}");
		Require(pending.Count == selected.Length + 1 && pending[0].OrderString == "CreateGroup" &&
			orders.Length == selected.Length && selected.All(actor => orders.Count(o => o.Subject == actor) == 1) &&
			orders.All(o => o.Queued == queued && !RallyPoint.IsForceSet(o) && o.Target.Type == TargetType.Terrain &&
				map.CellContaining(o.Target.CenterPosition) == cell),
			"Minimap release must set the clicked cell for each selected producer");
		pending.Clear();
		foreach (var order in orders)
			order.Subject.ResolveOrder(order);
		Require(third.Path.Count == 0, "The unselected producer must keep its empty route");
	}

	world.Selection.Remove(second);
	foreach (var reselect in new[] { false, true })
	{
		Send(MouseInputEvent.Down, pixel, MouseButton.Right, Modifiers.None);
		Require(minimap.HasMouseFocus && pending.Count == 0, "Press the minimap with A selected");
		world.Selection.Remove(first);
		world.Selection.Add(second);
		if (reselect)
		{
			world.Selection.Remove(second);
			world.Selection.Add(first);
		}

		Send(MouseInputEvent.Up, pixel, MouseButton.Right, Modifiers.None);
		Console.WriteLine($"MINIMAP_TRANSFER reselect={reselect} focus={minimap.HasMouseFocus} orders={pending.Count} " +
			$"A={pending.Count(o => o.Subject == first)} B={pending.Count(o => o.Subject == second)}");
		Require(!minimap.HasMouseFocus && pending.Count == 0, "A selection change invalidates the held minimap order");
		if (!reselect)
		{
			world.Selection.Remove(second);
			world.Selection.Add(first);
		}
	}

	world.Selection.Add(second);
	Apply(pixel, expectedCell, false, first, second);
	Require(firstRoute.Path.SequenceEqual([expectedCell]) && secondRoute.Path.SequenceEqual([expectedCell]),
		"Minimap must replace both selected routes");
	world.Selection.Remove(second);
	var lastCell = new CPos(map.Bounds.Right - 1, map.Bounds.Bottom - 1);
	Apply(new int2(rect.Right - 1, rect.Bottom - 1), lastCell, true, first);
	Require(firstRoute.Path.SequenceEqual([expectedCell, lastCell]) && secondRoute.Path.SequenceEqual([expectedCell]),
		"Shift-right at the last pixel must append only to the selected route");
	world.Selection.Remove(first);
	Click(pixel, MouseButton.Right, Modifiers.None);
	Require(pending.Count == 0, "An empty selection cannot issue minimap orders");

	// A control-group switch replaces the selection in one step, keeping attack mode alive.
	Actor[] groupA = [Spawn("minimap-fighter", local, 6, 11), Spawn("minimap-fighter", local, 6, 12)];
	Actor[] groupB = [Spawn("minimap-fighter", local, 8, 11), Spawn("minimap-fighter", local, 8, 12)];
	var staleOrders = 0;
	void AttackGesture(MouseButton button, int switches)
	{
		world.Selection.Combine(world, groupA, false, false);
		var generator = new PwAttackMoveOrderGenerator(world, groupA);
		Sync.RunUnsynced(world, () => world.OrderGenerator = generator);
		Send(MouseInputEvent.Down, pixel, button, Modifiers.None);
		Require(minimap.HasMouseFocus && pending.Count == 0, "Attack minimap must capture without ordering on press");
		var revision = world.Selection.Hash;
		if (switches > 0)
			world.Selection.Combine(world, groupB, false, false);
		if (switches == 2)
			world.Selection.Combine(world, groupA, false, false);
		var selected = switches == 1 ? groupB : groupA;
		Require(world.Selection.Actors.SequenceEqual(selected) && world.OrderGenerator == generator &&
			(switches == 0 || world.Selection.Hash != revision), "Combine must change selection without cancelling attack mode");
		Send(MouseInputEvent.Up, pixel, button, Modifiers.None);
		var recipients = pending.SelectMany(o => o.GroupedActors ?? []).ToArray();
		Console.WriteLine($"ATTACK_MOVE_GROUP_TRANSFER button={button} switches={switches} sameGeneratorBeforeUp=True " +
			$"focus={minimap.HasMouseFocus} orders={pending.Count} A={recipients.Count(groupA.Contains)} B={recipients.Count(groupB.Contains)} " +
			$"commands={string.Join(",", pending.Select(o => o.OrderString))} after={world.OrderGenerator.GetType().Name}");
		Require(!minimap.HasMouseFocus, "Attack minimap release must yield focus");
		if (button == MouseButton.Right)
			Require(pending.Count == 0 && world.OrderGenerator is PwUnitOrderGenerator, "Right click must still cancel targeting");
		else if (switches == 0)
			Require(pending.Count == 1 && pending[0].OrderString == "AttackMove" && !pending[0].Queued &&
				pending[0].Target.Type == TargetType.Terrain && map.CellContaining(pending[0].Target.CenterPosition) == expectedCell &&
				recipients.SequenceEqual(groupA) && world.OrderGenerator is PwUnitOrderGenerator,
				"A stable attack must order exactly the selected group to the clicked cell");
		else
			staleOrders += pending.Count;
		pending.Clear();
		if (world.OrderGenerator == generator)
			Sync.RunUnsynced(world, world.CancelInputMode);
	}

	AttackGesture(MouseButton.Left, 0);
	AttackGesture(MouseButton.Right, 0);
	AttackGesture(MouseButton.Right, 1);
	AttackGesture(MouseButton.Left, 1);
	AttackGesture(MouseButton.Left, 2);
	Require(staleOrders == 0, "A held attack must not transfer across a selection change or round trip");
	world.Selection.Combine(world, [], false, false);
	foreach (var unit in groupA.Concat(groupB))
	{
		// Dispose runs at frame end. Keep these input-only actors out of the next simulation tick.
		world.Remove(unit);
		unit.Dispose();
	}

	Console.WriteLine("ATTACK_MOVE_GROUP_TRANSFER PASS");
	world.Selection.Add(first);
	world.Selection.Add(second);
	Ui.Root.RemoveChild(ui);
	Console.WriteLine("RALLY_MINIMAP PASS");
}

void CheckMixedRally(Actor first, Actor witness)
{
	var alternate = Spawn("rally-factory", local, 12, 8);
	var mobile = Spawn("worker", local, 3, 11);
	techTree.Update();
	var generator = new PwUnitOrderGenerator(world);
	var a = first.Trait<RallyPoint>();
	var b = alternate.Trait<RallyPoint>();
	var other = witness.Trait<RallyPoint>();
	var sentinel = new CPos(7, 19);
	var start = new CPos(18, 10);
	var corner = new CPos(18, 6);
	var branch = new CPos(15, 6);
	var end = new CPos(15, 9);
	witness.ResolveOrder(new Order("SetRallyPoint", witness, Target.FromCell(world, sentinel), false));
	Require(other.Path.SequenceEqual([sentinel]), "Seed the unselected producer's own route");

	void Send(CPos target, Modifiers modifiers, params Actor[] producers)
	{
		var pixel = renderer.ScreenPxPosition(map.CenterOfCell(target));
		var queued = modifiers == Modifiers.Shift;
		var input = Mouse(generator.ActionButton, MouseInputEvent.Up) with { Modifiers = modifiers };
		var orders = Sync.RunUnsynced(world, () => generator.Order(world, target, pixel, input).ToArray());
		var actions = orders.Where(o => o.OrderString != "CreateGroup").ToArray();
		Console.WriteLine($"MIXED target={target} queued={queued} orders=" +
			string.Join(";", actions.Select(o => $"{o.Subject.Info.Name}:{o.OrderString}:{o.Queued}")));
		Require(world.Selection.Actors.Count == producers.Length + 1 && world.Selection.Contains(mobile) &&
			producers.All(p => world.Selection.Contains(p)) && !world.Selection.Contains(witness), "Expected mixed selection");
		Actor[] recipients = modifiers == Modifiers.None ? [] : producers;
		var group = orders.Single(o => o.OrderString == "CreateGroup");
		Require(group.ExtraActors.Length == actions.Length && actions.All(o => group.ExtraActors.Contains(o.Subject)),
			"The APM group must contain only actors that receive an order");
		Require(actions.Length == recipients.Length + 1 && actions.Count(o => o.Subject == mobile && o.OrderString == "Move") == 1 &&
			recipients.All(p => actions.Count(o => o.Subject == p && o.OrderString == "SetRallyPoint" && !RallyPoint.IsForceSet(o)) == 1) &&
			actions.All(o => o.Queued == queued && o.Target.Type == TargetType.Terrain && map.CellContaining(o.Target.CenterPosition) == target),
			"Plain ground clicks move the worker only; modified orders retain their producer recipients");
		foreach (var action in actions)
			action.Subject.ResolveOrder(action);

		Require(other.Path.SequenceEqual([sentinel]), "Keep the unselected producer's nonempty route");
	}

	world.Selection.Add(alternate);
	world.Selection.Add(mobile);
	var previous = a.Path.ToArray();
	Send(start, Modifiers.None, first, alternate);
	Require(a.Path.SequenceEqual(previous) && b.Path.Count == 0, "A plain right-click must preserve both producer routes");
	Send(start, Modifiers.Ctrl, first, alternate);
	Require(a.Path.SequenceEqual([start]) && b.Path.SequenceEqual([start]), "Replace both producer routes");
	Send(corner, Modifiers.Shift, first, alternate);
	Require(a.Path.SequenceEqual([start, corner]) && b.Path.SequenceEqual([start, corner]), "Append both producer routes");
	world.Selection.Remove(first);
	Send(branch, Modifiers.Shift, alternate);
	world.Selection.Remove(alternate);
	Send(end, Modifiers.Shift);
	Require(a.Path.SequenceEqual([start, corner]) && b.Path.SequenceEqual([start, corner, branch]),
		"Only the selected producer receives the branch and a worker alone cannot update either route");
	world.Selection.Remove(mobile);
	world.Selection.Add(first);

	void Follow(Actor unit, params CPos[] path)
	{
		var next = 0;
		var ticks = 0;
		for (; ticks < 700; ticks++)
		{
			if (next < path.Length && unit.Location == path[next])
				next++;
			if (next == path.Length && unit.IsIdle)
				break;

			Tick(1);
		}

		Require(unit.IsInWorld && unit.IsIdle && unit.Location == path[^1] && next == path.Length,
			$"Expected {path.Length} ordered waypoints, saw {next}, ended at {unit.Location}");
		Console.WriteLine($"MIXED_ROUTE actor={unit.ActorID} ticks={ticks} visited={string.Join(";", path)} final={unit.Location}");
		unit.Dispose();
		Tick(1);
	}

	Follow(mobile, start, corner, branch, end);
	void Train(Actor producer, params CPos[] path)
	{
		var prior = world.Actors.ToHashSet();
		Start(producer, "worker");
		Actor trained = null;
		for (var tick = 0; tick < 100 && trained == null; tick++)
		{
			Tick(1);
			trained = world.Actors.SingleOrDefault(u => u.Owner == local && u.Info.Name == "worker" && !prior.Contains(u));
		}

		Require(trained != null && trained.Location == producer.Location + new CVec(1, 0), "Expected worker at the producer exit");
		Console.WriteLine($"MIXED_TRAIN producer={producer.Info.Name} actor={trained.ActorID} exit={trained.Location}");
		Follow(trained, path);
	}

	Train(first, start, corner);
	Train(alternate, start, corner, branch);
	Train(witness, sentinel);
	Require(a.Path.SequenceEqual([start, corner]) && b.Path.SequenceEqual([start, corner, branch]) && other.Path.SequenceEqual([sentinel]),
		"Production must retain the three independent routes");
	alternate.Dispose();
	Tick(1);
	Console.WriteLine("RALLY_84_GROUP PASS");
}

void CheckTwoProducers(Actor first, Action<Actor, CPos, bool> setPoint, Widget widget, CommandPanelLogic panel)
{
	var second = Spawn("primitive-sanctuary", local, 12, 5);
	var witness = Spawn("primitive-sanctuary", local, 4, 18);
	techTree.Update();
	var a = first.Trait<RallyPoint>();
	var b = second.Trait<RallyPoint>();
	var other = witness.Trait<RallyPoint>();
	var firstExit = first.Location + new CVec(1, 0);
	var secondExit = second.Location + new CVec(1, 0);
	var firstGoal = new CPos(19, 11);
	var secondGoal = new CPos(17, 5);
	var groupGoal = new CPos(19, 8);
	var cash = money.Cash;

	void Paths(CPos[] pathA, CPos[] pathB, string stage)
	{
		Require(a.Path.SequenceEqual(pathA) && b.Path.SequenceEqual(pathB) && other.Path.Count == 0,
			$"{stage}: unexpected routes A=[{string.Join(";", a.Path)}] B=[{string.Join(";", b.Path)}] unselected=[{string.Join(";", other.Path)}]");
	}

	void TrainPair(CPos goalA, string stage)
	{
		var prior = world.Actors.ToHashSet();
		Start(first, "worker");
		Start(second, "worker");
		Require(first.Trait<PwProductionQueue>().CurrentItem()?.Item == "worker" &&
			second.Trait<PwProductionQueue>().CurrentItem()?.Item == "worker", $"{stage}: both queues must accept training");
		Actor workerA = null, workerB = null;
		for (var tick = 0; tick < 400; tick++)
		{
			Tick(1);
			foreach (var unit in world.Actors.Where(u => u.Owner == local && u.Info.Name == "worker" && !prior.Contains(u)))
			{
				if (unit == workerA || unit == workerB)
					continue;

				if (unit.Location == firstExit && workerA == null)
					workerA = unit;
				else if (unit.Location == secondExit && workerB == null)
					workerB = unit;
				else
					throw new InvalidOperationException($"{stage}: unexpected worker at {unit.Location}");
			}

			if (goalA == firstExit && workerA != null)
				Require(workerA.Location == firstExit, "A worker left its exit after the rally reset");

			if (workerA is { IsIdle: true } && workerB is { IsIdle: true } &&
				workerA.Location == goalA && workerB.Location == secondGoal)
				break;
		}

		Require(workerA is { IsIdle: true, IsInWorld: true } && workerB is { IsIdle: true, IsInWorld: true } &&
			workerA.Location == goalA && workerB.Location == secondGoal,
			$"{stage}: expected idle A={goalA} B={secondGoal}, got A={workerA?.Location} B={workerB?.Location}");
		Console.WriteLine($"RALLY_PAIR {stage} A={firstExit}->{workerA.Location} B={secondExit}->{workerB.Location}");
		workerA.Dispose();
		workerB.Dispose();
		Tick(1);
	}

	Require(first.Owner == local && second.Owner == local && witness.Owner == local, "All producers must have the same owner");
	var initial = a.Path.ToArray();
	Require(initial.Length == 2, "Keep the first producer's queued route from the waypoint check");
	Paths(initial, [], "spawn");
	world.Selection.Remove(first);
	world.Selection.Add(second);
	setPoint(second, secondGoal, false);
	Paths(initial, [secondGoal], "set B");
	world.Selection.Remove(second);
	world.Selection.Add(first);
	setPoint(first, firstGoal, false);
	Paths([firstGoal], [secondGoal], "replace A");
	TrainPair(firstGoal, "separate");
	Paths([firstGoal], [secondGoal], "after first production");

	first.ResolveOrder(new Order("Stop", first, false));
	Paths([], [secondGoal], "reset A");
	TrainPair(firstExit, "reset");
	Paths([], [secondGoal], "after second production");

	// Use the mod's contextual input path. CreateGroup records selection for APM.
	var generator = new PwUnitOrderGenerator(world);
	var pixel = renderer.ScreenPxPosition(map.CenterOfCell(groupGoal));
	Order[] ContextOrders(Modifiers modifiers) => Sync.RunUnsynced(world, () =>
		generator.Order(world, groupGoal, pixel, Mouse(generator.ActionButton, MouseInputEvent.Up) with { Modifiers = modifiers }).ToArray());

	world.Selection.Remove(first);
	Require(ContextOrders(Modifiers.None).Length == 0, "An empty selection must issue no rally command");
	world.Selection.Add(first);
	world.Selection.Add(second);
	foreach (var modifiers in new[] { Modifiers.None, Modifiers.Ctrl })
	{
		if (modifiers == Modifiers.Ctrl)
		{
			groupGoal = new CPos(18, 7);
			pixel = renderer.ScreenPxPosition(map.CenterOfCell(groupGoal));
		}

		var orders = ContextOrders(modifiers);
		// QA29-LIVE-AO: stock warriors stayed at the exit after an ordinary ground right-click.
		// Keep the separate Ctrl, Shift, minimap and explicit-command contracts.
		if (modifiers == Modifiers.None)
		{
			Require(orders.Length == 0, $"Plain right-click issued {string.Join(",", orders.Select(o => o.OrderString))}");
			Paths([], [secondGoal], "plain right-click");
			continue;
		}

		var points = orders.Where(o => o.OrderString == "SetRallyPoint").ToArray();
		Require(orders.Length == 3 && orders.Count(o => o.OrderString == "CreateGroup") == 1 &&
			points.Length == 2 && points.Any(o => o.Subject == first) && points.Any(o => o.Subject == second) &&
			points.All(o => !o.Queued && !RallyPoint.IsForceSet(o) && map.CellContaining(o.Target.CenterPosition) == groupGoal),
			$"{modifiers}: expected one direct rally order per selected producer, got {string.Join(",", orders.Select(o => o.OrderString))}");
		foreach (var order in points)
			order.Subject.ResolveOrder(order);

		Paths([groupGoal], [groupGoal], $"group {modifiers}");
		Console.WriteLine($"RALLY_GROUP modifiers={modifiers} goal={groupGoal} selected=2 per_actor={points.Length} unselected={other.Path.Count}");
	}

	CheckMinimap(first, second, witness);
	world.Selection.Remove(second);
	CheckExplicitRally(first, widget, panel, second, witness);
	CheckMixedRally(first, witness);
	second.Dispose();
	witness.Dispose();
	Tick(1);
	money.Cash = cash;
	Console.WriteLine("RALLY_TWO_PRODUCERS PASS");
}

void CheckQueueCost()
{
	var power = Spawn(PowerHouse, remote, 3, 14);
	var sanctuary = Spawn("factory", remote, 7, 14);
	Spawn("house", remote, 3, 17);
	remote.PlayerActor.Trait<TechTree>().Update();
	var training = power.Trait<PwProductionQueue>();
	var balance = remote.PlayerActor.Trait<PlayerResources>();
	Require(balance.Cash == 1000 && PwPopulation.Capacity(remote) == 9, "Initial training budget and supply");
	// Move the first mobile fighter clear of the single exit before the next production cycle.
	power.ResolveOrder(new Order("SetRallyPoint", power, Target.FromCell(world, new CPos(6, 14)), false));
	Start(power, PowerMan);
	Start(power, PowerMan);
	Require(training.AllQueued().Count() == 2 && balance.Cash == 600,
		$"Two Powermen should leave 600 berries, got {balance.Cash}");
	Tick(5);
	Require(training.CurrentItem().Started && balance.Cash == 600, "Active training cannot charge a second time");
	Require(PwPopulation.Displayed(remote) == 2 && PwPopulation.Used(remote) == 4,
		$"Two Powermen should display 2 and reserve 4, got {PwPopulation.Displayed(remote)} and {PwPopulation.Used(remote)}");
	power.ResolveOrder(Order.StartProduction(power, PowerMan, 3));
	Require(training.AllQueued().Count() == 4 && balance.Cash == 200, "A supply rejection does not debit the fifth unit");
	Spawn("house", remote, 7, 17);
	Start(power, PowerMan);
	Start(sanctuary, "worker");
	Require(training.AllQueued().Count() == 5 && balance.Cash == 0 && sanctuary.Trait<PwProductionQueue>().CurrentItem() == null,
		"Five Powermen exhaust the budget across buildings even with spare supply");
	Require(PwPopulation.Displayed(remote) == 2 && PwPopulation.Used(remote) == 10,
		"Only the active Powerman appears on the HUD while the queue reserves ten slots");
	for (var i = 0; i < 4; i++)
		Cancel(power, PowerMan);
	Require(training.CurrentItem().Started && balance.Cash == 800, "Pending cancellations leave active progress intact");
	Require(PwPopulation.Displayed(remote) == 2 && PwPopulation.Used(remote) == 2,
		"Cancelling pending Powermen frees reservations without changing the HUD");
	Tick(training.CurrentItem().RemainingTime + 2);
	Require(training.CurrentItem() == null && balance.Cash == 800 && world.Actors.Count(a => a.Info.Name == PowerMan) == 1,
		"Completion consumes the single prepaid cost");
	Require(PwPopulation.Displayed(remote) == 2 && PwPopulation.Used(remote) == 2,
		"Completion replaces active supply with the spawned Powerman exactly once");

	balance.Cash = 199;
	balance.AddStorageCapacity(100);
	balance.GiveResources(100);
	power.ResolveOrder(Order.StartProduction(power, PowerMan, 3));
	Require(training.AllQueued().Count() == 1 && balance.Cash == 99 && balance.Resources == 0,
		"Only the affordable order in a batch reserves stored berries and cash");
	Tick(5);
	Cancel(power, PowerMan);
	Cancel(power, PowerMan);
	Require(training.CurrentItem() == null && balance.Cash == 199 && balance.Resources == 100,
		"Cancelling partially completed training restores both balances exactly once");
	balance.Cash = 400;
	power.ResolveOrder(Order.StartProduction(power, PowerMan, 2));
	Tick(5);
	Require(PwPopulation.Displayed(remote) == 4 && PwPopulation.Used(remote) == 6, "One live and one active Powerman appear");
	Tick(training.CurrentItem().RemainingTime + 3);
	Require(training.AllQueued().Count() == 1 && training.CurrentItem().Started &&
		PwPopulation.Displayed(remote) == 6 && PwPopulation.Used(remote) == 6, "The next Powerman appears when training starts");
	Console.WriteLine("POPULATION_QUEUE PASS");
	Console.WriteLine("QUEUE_COST PASS");
}

void CheckResearchPanel()
{
	const string ActiveResearch = "research-panel";
	const string PendingResearch = "research-b";
	var widget = new ContainerWidget();
	var templateSlot = new SlotButtonWidget(mod) { Id = "SLOT_0" };
	templateSlot.AddChild(new ContainerWidget { Id = "DIM" });
	templateSlot.AddChild(new ContainerWidget { Id = "OUTLINE" });
	templateSlot.AddChild(new SpriteWidget(renderer) { Id = "ICON" });
	templateSlot.AddChild(new LabelWidget(mod) { Id = "PROGRESS" });
	widget.AddChild(templateSlot);
	var panel = new CommandPanelLogic(widget, world, mod);
	world.Selection.Add(factory);
	var issued = (List<Order>)typeof(OrderManager).GetField("localOrders", Internal).GetValue(manager);

	void ApplyPanelAction(Action action)
	{
		action();
		var order = issued.Single();
		issued.Clear();
		Require(order.Subject == factory && order.OrderString == "PwCancelProductionEntry" && order.ExtraData != 0,
			"Panel issues one cancellation for the selected factory");
		factory.ResolveOrder(order);
	}

	SlotButtonWidget CancelButton()
	{
		panel.Tick();
		var button = widget.Children.OfType<SlotButtonWidget>()
			.Single(s => s.Visible && s.GetTooltipText() == FluentProvider.GetMessage("button-cancel"));
		Require(!button.IsDisabled(), "Shared research Cancel is enabled");
		return button;
	}

	money.Cash = 1000;
	Require(money.Resources == 0, "Panel refund fixture starts with 1000 cash and no stored berries");
	Start(factory, ActiveResearch);
	Require(money.Cash == 500, "Active panel research debits 500");
	Start(factory, PendingResearch);
	Require(money.Cash == 0 && Names().SequenceEqual([ActiveResearch, PendingResearch]), "Pending panel research debits 500");
	Tick(5);
	var active = queue.CurrentItem();
	var remaining = active.RemainingTime;
	Require(remaining > 0 && remaining < active.TotalTime, "Active panel research is in progress");
	var cancel = CancelButton();
	void CheckDelayedCancel(Action dispatch)
	{
		var first = queue.AllQueued().Last();
		Require(first.Item == PendingResearch && money.Cash == 0, "Start with a paid pending research");
		dispatch();
		var delayed = issued.Single();
		issued.Clear();
		Require(delayed.Subject == factory && delayed.TargetString == PendingResearch, "Dispatch for the pending entry");

		// Simulate a different action removing and requeuing this upgrade before delivery.
		Cancel(factory, PendingResearch);
		Require(money.Cash == 500 && Names().SequenceEqual([ActiveResearch]), "Independent cancellation refunds 500");
		Start(factory, PendingResearch);
		var replacement = queue.AllQueued().Last();
		Require(first != replacement && replacement.Item == first.Item && money.Cash == 0, "The replacement is a distinct prepaid entry");
		factory.ResolveOrder(delayed);
		factory.ResolveOrder(delayed);
		Console.WriteLine($"QUEUE_DELAYED command={delayed.OrderString} target={delayed.TargetString} kept={queue.AllQueued().Contains(replacement)} cash={money.Cash}");
		Require(queue.AllQueued().SequenceEqual([active, replacement]) && active.RemainingTime == remaining &&
			money.Cash == 0 && money.Resources == 0, "Late delivery must not cancel or refund the replacement");
	}

	CheckDelayedCancel(cancel.OnClick);
	SlotButtonWidget SecondResearch()
	{
		panel.Tick();
		return widget.Children.OfType<SlotButtonWidget>().Single(s => s.Visible && s.Get<LabelWidget>("PROGRESS").GetText() == "#2");
	}

	CheckDelayedCancel(SecondResearch().OnRightClick);
	var setModifiers = typeof(Game).GetMethod("HandleModifierKeys", BindingFlags.Static | BindingFlags.NonPublic);
	var modifiers = Game.GetModifierKeys();
	try
	{
		setModifiers.Invoke(null, [Modifiers.Shift]);
		CheckDelayedCancel(SecondResearch().OnClick);
	}
	finally
	{
		setModifiers.Invoke(null, [modifiers]);
	}

	Console.WriteLine("QUEUE_DELAYED_IDENTITY PASS");
	void CheckResearchGesture(MouseButton button, Modifiers mask, bool tick, bool changeSelection, bool reselect)
	{
		var slot = SecondResearch();
		var bounds = slot.Bounds;
		slot.Bounds = new WidgetBounds(10, 10, 32, 32);
		var location = new int2(slot.RenderBounds.Left + 16, slot.RenderBounds.Top + 16);
		var press = Mouse(button, MouseInputEvent.Down) with { Location = location, Modifiers = mask };
		try
		{
			setModifiers.Invoke(null, [mask]);
			Require(slot.HandleMouseInput(press) && slot.HasMouseFocus && issued.Count == 0, "Hold the pending research button");
			var pending = queue.AllQueued().Last();
			if (changeSelection)
			{
				world.Selection.Remove(factory);
				if (reselect)
					world.Selection.Add(factory);
			}
			else
			{
				Cancel(factory, PendingResearch);
				Start(factory, PendingResearch);
				Require(queue.AllQueued().Last() != pending, "Replace the pending research while holding its button");
				pending = queue.AllQueued().Last();
			}

			if (tick)
				panel.Tick();
			slot.HandleMouseInput(press with { Event = MouseInputEvent.Up });
			Console.WriteLine($"RESEARCH_GESTURE button={button} tick={tick} changed={changeSelection} reselected={reselect} focus={slot.HasMouseFocus} orders={issued.Count}");
			Require(!slot.HasMouseFocus, "Release the research button even if the panel hid it");
			if (changeSelection)
				Require(issued.Count == 0, "Selection changes discard held research actions");
			else
			{
				var order = issued.Single();
				issued.Clear();
				Require(order.Subject == factory && order.OrderString == "PwCancelProductionEntry" && order.TargetString == PendingResearch,
					"The research button cancels by name on release while selection stays stable");
				factory.ResolveOrder(order);
				Require(money.Cash == 500 && queue.AllQueued().SequenceEqual([active]), "Refund the replacement once");
				Start(factory, PendingResearch);
				pending = queue.AllQueued().Last();
			}

			Require(queue.AllQueued().SequenceEqual([active, pending]) && active.RemainingTime == remaining &&
				money.Cash == 0 && money.Resources == 0, "Preserve both prepaid entries and active progress");
		}
		finally
		{
			setModifiers.Invoke(null, [modifiers]);
			slot.Bounds = bounds;
			if (!world.Selection.Contains(factory))
				world.Selection.Add(factory);
		}
	}

	foreach (var (button, mask) in new[] { (MouseButton.Right, Modifiers.None), (MouseButton.Left, Modifiers.Shift) })
		foreach (var tick in new[] { false, true })
		{
			CheckResearchGesture(button, mask, tick, changeSelection: false, reselect: false);
			CheckResearchGesture(button, mask, tick, changeSelection: true, reselect: false);
			CheckResearchGesture(button, mask, tick, changeSelection: true, reselect: true);
		}

	ApplyPanelAction(CancelButton().OnClick);
	Require(money.Cash == 500 && money.Resources == 0 && Names().SequenceEqual([ActiveResearch]),
		"First shared Cancel refunds 500 and removes the pending research");
	Require(queue.CurrentItem() == active && active.RemainingTime == remaining, "First shared Cancel preserves active research progress");
	Require(CancelButton() == cancel, "The second click uses the same shared Cancel control");
	ApplyPanelAction(cancel.OnClick);
	Require(queue.CurrentItem() == null && money.Cash == 1000 && money.Resources == 0, "Second shared Cancel refunds 500 and clears the active item");

	Start(factory, ActiveResearch);
	Start(factory, PendingResearch);
	Tick(5);
	active = queue.CurrentItem();
	remaining = active.RemainingTime;
	ApplyPanelAction(SecondResearch().OnRightClick);
	Require(money.Cash == 500 && money.Resources == 0 && Names().SequenceEqual([ActiveResearch])
		&& queue.CurrentItem() == active && active.RemainingTime == remaining,
		"Targeted right-click refunds pending research and preserves the active item and progress");
	Cancel(factory, ActiveResearch);

	money.Cash = 1400;
	Start(factory, "research-a");
	Start(factory, PendingResearch);
	var down = Mouse(MouseButton.Left, MouseInputEvent.Down);
	var up = down with { Event = MouseInputEvent.Up };
	var held = CancelButton();
	Require(held.HandleMouseInput(down) && held.HasMouseFocus, "Hold Cancel before queuing another research");
	Start(factory, "research-c");
	held.HandleMouseInput(up);
	Require(issued.Count == 0 && !held.HasMouseFocus, "A held Cancel cannot transfer to a new research before the next UI tick");
	Start(factory, "trainee");
	Require(Names().SequenceEqual(["research-a", PendingResearch, "research-c", "trainee"]), "Mixed queue has two pending upgrades and a trainee");
	void CheckTarget(int position, string name)
	{
		var button = CancelButton();
		var label = button.Get<LabelWidget>("PROGRESS").GetText();
		var description = button.GetTooltipDesc();
		Console.WriteLine($"QUEUE_TARGET expected=#{position} {name} label={label} description={description}");
		Require(label == $"#{position}" && description.Contains(label) && description.Contains(name),
			"Cancel identifies the off-strip target by absolute position and name");
	}

	void CheckResearchPositions(int latest)
	{
		var badges = widget.Children.OfType<SlotButtonWidget>().Where(s => s.Visible && s.OnRightClick != null)
			.Select(s => s.Get<LabelWidget>("PROGRESS").GetText()).Where(text => text.StartsWith('#')).OrderBy(text => text).ToArray();
		Console.WriteLine($"QUEUE_NUMBERS badges={string.Join(",", badges)} target=#{latest}");
		Require(badges.SequenceEqual(["#2", $"#{latest}"]), "Research and Cancel must use the same positions as the portrait strip");
	}

	CheckTarget(3, "research-c");
	CheckResearchPositions(3);
	held = CancelButton();
	Require(held.HandleMouseInput(down), "Hold the third research");
	Cancel(factory, "research-c");
	Start(factory, "research-c");
	panel.Tick();
	held.HandleMouseInput(up);
	Require(issued.Count == 0 && !held.HasMouseFocus, "Rebinding cannot transfer a press to another instance of the same research");
	CheckTarget(4, "research-c");
	CheckResearchPositions(4);
	ApplyPanelAction(CancelButton().OnClick);
	Require(Names().SequenceEqual(["research-a", PendingResearch, "trainee"]), "Shared Cancel removes the latest pending upgrade and leaves training queued");
	Cancel(factory, PendingResearch);
	Cancel(factory, "research-a");
	Cancel(factory, "trainee");
	world.Selection.Remove(factory);

	var sanctuary = Spawn("primitive-sanctuary", local, 12, 11);
	techTree.Update();
	world.Selection.Add(sanctuary);
	var training = sanctuary.Trait<PwProductionQueue>();
	money.Cash = 1000;
	sanctuary.ResolveOrder(Order.StartProduction(sanctuary, "worker", 5));
	Tick(1);
	var five = training.AllQueued().ToArray();
	Require(five.Length == 5 && five[0].Started, "Training panel starts with five distinct entries");
	var stripRoot = new ContainerWidget();
	stripRoot.AddChild(new PwTrainingIconWidget(renderer) { Id = "ICON" });
	stripRoot.AddChild(new PwTrainingIconWidget(renderer) { Id = "NEXT_ICON" });
	stripRoot.AddChild(new LabelWidget(mod) { Id = "NEXT_NUMBER", GetText = () => "2" });
	stripRoot.AddChild(new ColorBlockWidget(mod) { Id = "PROGRESS_BACK" });
	stripRoot.AddChild(new ColorBlockWidget(mod) { Id = "PROGRESS_FILL" });
	var strip = new PwTrainingStrip(stripRoot, renderer);
	// Only widget bounds and input are exercised. The sprite token is never drawn.
	var token = (Sprite)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Sprite));
	void BindStrip() => strip.Bind(training, _ => token);
	BindStrip();
	var selection = new ContainerWidget();
	var native = new Rectangle(16, 509, 294, 80);
	Require(strip.Layout(selection, native, 1f), "Selected Sanctuary uses the extended training row");
	var icons = stripRoot.Children.OfType<PwTrainingIconWidget>().OrderBy(i => i.RenderBounds.Left).ToArray();
	Require(icons.Length == 5 && icons.All(i => i.IsVisible()) &&
		icons.Select(i => i.RenderBounds.Left).SequenceEqual([84, 132, 175, 218, 261]), "Five distinct training portraits occupy the lower shelf");
	Require(stripRoot.Children.OfType<LabelWidget>().Where(l => l.IsVisible()).OrderBy(l => l.RenderBounds.Left)
		.Select(l => l.GetText()).SequenceEqual(["1", "2", "3", "4", "5"]), "Every portrait has its queue number");
	Require(stripRoot.Get("PROGRESS_BACK").RenderBounds == new Rectangle(126, 535, 132, 7) &&
		stripRoot.Get("PROGRESS_FILL").Bounds.Width > 0, "Active training advances on the wide track");
	strip.Layout(selection, new Rectangle(32, 816, 588, 160), 2f);
	Require(icons.All(i => i.RenderBounds.Right <= 620 && i.RenderBounds.Bottom <= 976) &&
		icons.Zip(icons.Skip(1), (a, b) => a.RenderBounds.Right <= b.RenderBounds.Left).All(x => x), "Scaled portraits fit without overlap");
	strip.Layout(selection, native, 1f);
	panel.Tick();
	var stop = widget.Children.OfType<SlotButtonWidget>()
		.SingleOrDefault(s => s.Visible && s.GetTooltipText() == FluentProvider.GetMessage("button-cancel"));
	Require(stop != null && !stop.IsDisabled(), "Active Sanctuary training needs a separate Cancel button");
	var initialTime = five[0].RemainingTime;
	// ButtonWidget caches the description delegate on entry. Keep the cursor still across both changes.
	var tips = new TooltipContainerWidget { Id = "QUEUE_TOOLTIPS" };
	var containerField = typeof(ButtonWidget).GetField("TooltipContainer");
	var argsField = typeof(TooltipContainerWidget).GetField("widgetArgs", Internal);
	var oldHover = Ui.MouseOverWidget;
	var oldTip = containerField.GetValue(stop);
	Ui.Root.AddChild(tips);
	containerField.SetValue(stop, tips.Id);
	Ui.MouseOverWidget = stop;
	stop.MouseEntered();
	string HoverText() => ((Func<string>)((WidgetArgs)argsField.GetValue(tips))["getDesc"])();

	void CheckSixth(string name, int balance)
	{
		Start(sanctuary, name);
		BindStrip();
		Require(training.AllQueued().Count() == 6 && money.Cash == balance && icons.Count(i => i.IsVisible()) == 5,
			"A sixth entry leaves the five portraits in place");
		CheckTarget(6, name);
		Require(HoverText() == stop.GetTooltipDesc(), "Hover updates without moving the mouse");
		var argsBeforeTick = argsField.GetValue(tips);
		panel.Tick();
		Require(argsField.GetValue(tips) == argsBeforeTick, "An unchanged target preserves the cached tooltip");
		stop.OnClick();
		var order = issued.Single();
		issued.Clear();
		Require(order.OrderString == "PwCancelProductionEntry" && order.Subject == sanctuary && order.TargetString == name,
			"Cancel identifies the sixth entry by ID");
		sanctuary.ResolveOrder(order);
		sanctuary.ResolveOrder(order);
		BindStrip();
		Require(training.AllQueued().SequenceEqual(five) && five[0].RemainingTime == initialTime && money.Cash == 500,
			"Replaying the cancellation refunds the sixth entry once and preserves the first five");
		Require(CancelButton().Get<LabelWidget>("PROGRESS").GetText() == "" && stop.GetTooltipDesc() == "" && HoverText() == "",
			"Cancel clears its overflow label when the target fits");
	}

	try
	{
		Require(HoverText() == "", "The hovered five-entry action starts with an empty description");
		CheckSixth("worker", 400);
		CheckSixth(PendingResearch, 0);
	}
	finally
	{
		stop.MouseExited();
		containerField.SetValue(stop, oldTip);
		Ui.MouseOverWidget = oldHover;
		Ui.Root.RemoveChild(tips);
	}

	Console.WriteLine("QUEUE_TOOLTIP_CACHE PASS");
	sanctuary.ResolveOrder(Order.StartProduction(sanctuary, "worker", 5));
	CheckTarget(10, "worker");
	for (var i = 0; i < 5; i++)
		Cancel(sanctuary, "worker");
	Require(training.AllQueued().SequenceEqual(five) && money.Cash == 500 && CancelButton() == stop,
		"Restoring five entries after a two-digit queue preserves all original orders");
	Console.WriteLine("QUEUE_SIXTH PASS");
	stop.OnClick();
	var remove = issued.Single();
	issued.Clear();
	Require(remove.Subject == sanctuary && remove.OrderString == "PwCancelProductionEntry", "Cancel targets the latest entry by identity");
	sanctuary.ResolveOrder(remove);
	sanctuary.ResolveOrder(remove);
	Require(training.AllQueued().SequenceEqual(five.Take(4)) && money.Cash == 600, "Duplicate cancel removes one waiting entry and preserves training");
	BindStrip();
	Require(!icons[4].IsVisible(), "The fifth portrait disappears after cancellation");
	var click = new MouseInput(MouseInputEvent.Down, MouseButton.Left, new int2(185, 560), default, default, 1);
	var release = click with { Event = MouseInputEvent.Up };
	Require(stripRoot.HandleMouseInputOuter(click), "Hold portrait three before a selection change");
	world.Selection.Remove(sanctuary);
	world.Selection.Add(worker);
	Require(stripRoot.HandleMouseInputOuter(release) && !icons[2].HasMouseFocus && issued.Count == 0,
		"Releasing before the next UI tick must not cancel a deselected producer's order");
	Require(!icons[2].HandleMouseInputOuter(click) && !icons[2].HasMouseFocus, "A stale portrait cannot start a new press");
	world.Selection.Remove(worker);
	world.Selection.Add(sanctuary);
	Require(stripRoot.HandleMouseInputOuter(click), "Hold portrait three across a selection round trip");
	world.Selection.Remove(sanctuary);
	world.Selection.Add(sanctuary);
	Require(stripRoot.HandleMouseInputOuter(release) && !icons[2].HasMouseFocus && issued.Count == 0,
		"Reselecting the same building must not revive its old press");
	Require(stripRoot.HandleMouseInputOuter(click), "Hold portrait three before releasing on its right edge");
	Require(icons[2].HandleMouseInputOuter(release with { Location = new int2(icons[2].RenderBounds.Right, 560) }) &&
		!icons[2].HasMouseFocus && issued.Count == 0, "The right edge belongs outside the portrait");
	Require(training.AllQueued().SequenceEqual(five.Take(4)) && money.Cash == 600, "Discarded gestures preserve orders and balance");
	Console.WriteLine("QUEUE_PORTRAIT_GUARD PASS");
	Require(stripRoot.HandleMouseInputOuter(click) && stripRoot.HandleMouseInputOuter(click with { Event = MouseInputEvent.Up }),
		"The third portrait accepts both halves of a click");
	var third = issued.Single();
	issued.Clear();
	sanctuary.ResolveOrder(third);
	Require(training.AllQueued().SequenceEqual([five[0], five[1], five[3]]) && money.Cash == 700,
		"Selecting portrait three cancels that entry and preserves its neighbors");
	BindStrip();
	Require(stripRoot.HandleMouseInputOuter(click), "Press the third portrait before a pending entry changes");
	Cancel(sanctuary, "worker");
	BindStrip();
	icons[2].HandleMouseInput(click with { Event = MouseInputEvent.Up });
	Require(issued.Count == 0 && icons.Count(i => i.IsVisible()) == 2, "Releasing a removed portrait cannot cancel its replacement");
	while (training.CurrentItem() != null)
		Cancel(sanctuary, "worker");
	panel.Tick();
	Require(!stop.Visible, "Cancel hides when training ends");
	Sync.RunUnsynced(world, () =>
	{
		var rally = new AbilityOrderGenerator(sanctuary, "SetRallyPoint", targetString: null);
		world.OrderGenerator = rally;
		var cancelMode = CancelButton();
		var bounds = cancelMode.Bounds;
		cancelMode.Bounds = new WidgetBounds(10, 10, 32, 32);
		var point = new int2(cancelMode.RenderBounds.Left + 16, cancelMode.RenderBounds.Top + 16);
		var press = down with { Location = point };
		var releaseMode = up with { Location = point };
		Require(cancelMode.HandleMouseInput(press) && cancelMode.HasMouseFocus, "Hold the rally Cancel action");
		world.CancelInputMode();
		panel.Tick();
		Require(cancelMode.Visible && !cancelMode.IsDisabled(), "A usable training action replaces Cancel");
		cancelMode.HandleMouseInput(releaseMode);
		Console.WriteLine($"MODE_CANCEL_REBIND afterExit={string.Join(",", issued.Select(o => o.OrderString))} focus={cancelMode.HasMouseFocus}");
		Require(!cancelMode.HasMouseFocus && issued.Count == 0, "Releasing the previous Cancel must not start production");
		Require(cancelMode.HandleMouseInput(press), "A fresh press can train");
		cancelMode.HandleMouseInput(releaseMode);
		Require(issued.Count == 1 && issued[0].OrderString == "StartProduction" && issued[0].Subject == sanctuary &&
			issued[0].ExtraData == 1 && issued[0].TargetString == "worker", "Only a fresh click starts training");
		issued.Clear();
		world.OrderGenerator = rally;
		Require(CancelButton() == cancelMode && cancelMode.HandleMouseInput(press), "Hold Cancel in the same mode");
		panel.Tick();
		cancelMode.HandleMouseInput(releaseMode);
		Require(!cancelMode.HasMouseFocus && world.OrderGenerator != rally && issued.Count == 0, "A stable Cancel still exits rally mode");
		foreach (var tick in new[] { false, true })
		{
			world.OrderGenerator = new AbilityOrderGenerator(sanctuary, "SetRallyPoint", targetString: null);
			Require(CancelButton() == cancelMode && cancelMode.HandleMouseInput(press), "Press Cancel before replacing the target mode");
			var next = new AbilityOrderGenerator(sanctuary, "SetRallyPoint", targetString: null);
			world.OrderGenerator = next;
			if (tick)
				panel.Tick();
			cancelMode.HandleMouseInput(releaseMode);
			Require(!cancelMode.HasMouseFocus && world.OrderGenerator == next && issued.Count == 0,
				"A held Cancel cannot dismiss a replacement mode even before the next tick");
			world.CancelInputMode();
		}

		world.OrderGenerator = new AbilityOrderGenerator(sanctuary, "SetRallyPoint", targetString: null);
		Require(CancelButton() == cancelMode && cancelMode.HandleMouseInput(press), "Hold Cancel before an immediate exit");
		world.CancelInputMode();
		var normal = world.OrderGenerator;
		cancelMode.HandleMouseInput(releaseMode);
		Require(!cancelMode.HasMouseFocus && world.OrderGenerator == normal && issued.Count == 0,
			"Releasing before rebinding must leave the default generator intact");
		panel.Tick();

		var unfinished = world.CreateActor("house",
			[new OwnerInit(local), new LocationInit(new CPos(17, 16)), new UnderConstructionInit()]);
		world.Selection.Remove(sanctuary);
		world.Selection.Add(unfinished);
		Require(CancelButton() == cancelMode && cancelMode.HandleMouseInput(press), "Hold Cancel on the unfinished house");
		panel.Tick();
		cancelMode.HandleMouseInput(releaseMode);
		Require(!cancelMode.HasMouseFocus && issued.Count == 1 && issued[0].OrderString == UnderConstruction.CancelOrderID &&
			issued[0].Subject == unfinished, "A stable press still cancels the selected site");
		issued.Clear();
		Require(CancelButton() == cancelMode && cancelMode.HandleMouseInput(press), "Press Cancel on the unfinished house");
		world.Selection.Remove(unfinished);
		world.Selection.Add(sanctuary);
		cancelMode.HandleMouseInput(releaseMode);
		Require(!cancelMode.HasMouseFocus && issued.Count == 0, "Do not cancel a deselected site before the next UI tick");
		world.Selection.Remove(sanctuary);
		world.Selection.Add(unfinished);
		Require(CancelButton() == cancelMode && cancelMode.HandleMouseInput(press), "Hold construction Cancel");
		world.Selection.Remove(unfinished);
		world.Selection.Add(sanctuary);
		panel.Tick();
		cancelMode.HandleMouseInput(releaseMode);
		Console.WriteLine($"SITE_CANCEL_REBIND afterSwitch={string.Join(",", issued.Select(o => o.OrderString))}");
		Require(!cancelMode.HasMouseFocus && issued.Count == 0, "A construction Cancel cannot turn into training");
		Require(cancelMode.Visible && cancelMode.HandleMouseInput(press), "The replacement action accepts a new press");
		cancelMode.HandleMouseInput(releaseMode);
		Require(issued.Count == 1 && issued[0].OrderString == "StartProduction" && issued[0].Subject == sanctuary &&
			issued[0].ExtraData == 1 && issued[0].TargetString == "worker", "A new press trains one worker after switching sites");
		issued.Clear();
		unfinished.Dispose();

		var turret = Spawn("tower", local, 17, 15);
		world.Selection.Remove(sanctuary);
		world.Selection.Add(turret);
		DefenseAttackOrderGenerator Aim() => new(turret, turret.Trait<PwDefenseAttack>());
		void HoldDefenseCancel()
		{
			world.OrderGenerator = Aim();
			Require(CancelButton() == cancelMode && cancelMode.HandleMouseInput(press) && cancelMode.HasMouseFocus,
				"Press Cancel while the tower is targeting");
		}

		HoldDefenseCancel();
		panel.Tick();
		cancelMode.HandleMouseInput(releaseMode);
		Require(!cancelMode.HasMouseFocus && world.OrderGenerator is not DefenseAttackOrderGenerator && issued.Count == 0,
			"A stable tower Cancel ends targeting without issuing an order");
		var preserved = true;
		foreach (var tick in new[] { false, true })
		{
			HoldDefenseCancel();
			var replacement = Aim();
			world.OrderGenerator = replacement;
			if (tick)
				panel.Tick();
			cancelMode.HandleMouseInput(releaseMode);
			Console.WriteLine($"DEFENSE_CANCEL replace tick={tick} preserved={world.OrderGenerator == replacement}");
			preserved &= world.OrderGenerator == replacement && !cancelMode.HasMouseFocus && issued.Count == 0;
			world.CancelInputMode();
		}

		HoldDefenseCancel();
		world.Selection.Remove(turret);
		world.Selection.Add(sanctuary);
		panel.Tick();
		Require(cancelMode.Visible && !cancelMode.IsDisabled(), "Training replaces tower Cancel");
		cancelMode.HandleMouseInput(releaseMode);
		Console.WriteLine($"DEFENSE_CANCEL afterSwitch={string.Join(",", issued.Select(o => o.OrderString))}");
		Require(!cancelMode.HasMouseFocus && issued.Count == 0, "A held tower Cancel cannot train a unit");
		Require(preserved, "A held tower Cancel cannot dismiss a replacement targeting session");
		Require(cancelMode.HandleMouseInput(press), "A fresh training press works after leaving the tower");
		cancelMode.HandleMouseInput(releaseMode);
		Require(issued.Count == 1 && issued[0].OrderString == "StartProduction" && issued[0].Subject == sanctuary &&
			issued[0].ExtraData == 1 && issued[0].TargetString == "worker", "A fresh click trains one worker");
		issued.Clear();
		foreach (var tick in new[] { false, true })
		{
			world.Selection.Remove(sanctuary);
			world.Selection.Add(turret);
			panel.Tick();
			Require(cancelMode.Visible && !cancelMode.IsDisabled() && cancelMode.HandleMouseInput(press) &&
				cancelMode.HasMouseFocus, "Hold the tower Attack button");
			world.Selection.Remove(turret);
			world.Selection.Add(sanctuary);
			if (tick)
				panel.Tick();
			cancelMode.HandleMouseInput(releaseMode);
			Console.WriteLine($"DEFENSE_ATTACK tick={tick} targeting={world.OrderGenerator is DefenseAttackOrderGenerator} orders={issued.Count}");
			Require(!cancelMode.HasMouseFocus && world.OrderGenerator is not DefenseAttackOrderGenerator && issued.Count == 0,
				"A held tower Attack cannot start targeting or training after switching buildings");
		}

		world.Selection.Remove(sanctuary);
		world.Selection.Add(turret);
		panel.Tick();
		Require(cancelMode.HandleMouseInput(press) && cancelMode.HasMouseFocus, "Hold Attack before reselecting the tower");
		world.Selection.Remove(turret);
		world.Selection.Add(sanctuary);
		world.Selection.Remove(sanctuary);
		world.Selection.Add(turret);
		panel.Tick();
		cancelMode.HandleMouseInput(releaseMode);
		var revived = world.OrderGenerator is DefenseAttackOrderGenerator;
		Console.WriteLine($"DEFENSE_RESELECT targeting={revived}");
		if (revived)
			world.CancelInputMode();
		Require(!cancelMode.HasMouseFocus && issued.Count == 0, "Tower reselection releases the press without orders");

		var foundation = world.CreateActor("tower",
			[new OwnerInit(local), new LocationInit(new CPos(18, 16)), new UnderConstructionInit()]);
		world.Selection.Remove(turret);
		world.Selection.Add(foundation);
		Require(CancelButton() == cancelMode && cancelMode.HandleMouseInput(press) && cancelMode.HasMouseFocus,
			"Hold construction Cancel before this tower completes");
		// Exercise the completion callback without advancing other production in this fixture.
		var construction = foundation.Trait<UnderConstruction>();
		typeof(UnderConstruction).GetMethod("Complete", Internal).Invoke(construction, [foundation]);
		panel.Tick();
		Require(construction.IsComplete && foundation.Trait<PwDefenseAttack>().CanAim(foundation) &&
			cancelMode.Visible && !cancelMode.IsDisabled(), "The same tower now offers Attack");
		cancelMode.HandleMouseInput(releaseMode);
		Console.WriteLine($"DEFENSE_COMPLETE targeting={world.OrderGenerator is DefenseAttackOrderGenerator}");
		Require(!cancelMode.HasMouseFocus && world.OrderGenerator is not DefenseAttackOrderGenerator && issued.Count == 0,
			"Completing the same building must not turn Cancel into Attack");
		Require(!revived, "Reselecting the tower must not restore an old press");
		world.Selection.Remove(foundation);
		foundation.Dispose();
		world.Selection.Add(turret);
		panel.Tick();
		Require(cancelMode.HandleMouseInput(press), "A fresh tower attack press works");
		panel.Tick();
		cancelMode.HandleMouseInput(releaseMode);
		Require(world.OrderGenerator is DefenseAttackOrderGenerator selectedTower && selectedTower.Tower == turret &&
			!cancelMode.HasMouseFocus && issued.Count == 0, "Stable tower attack selects the correct source");
		world.CancelInputMode();
		world.Selection.Remove(turret);
		world.Selection.Add(sanctuary);
		panel.Tick();
		Console.WriteLine("ATTACK_DEFENSE_REBIND PASS");
		turret.Dispose();
		Console.WriteLine("CANCEL_DEFENSE_REBIND PASS");
		cancelMode.Bounds = bounds;
	});
	Console.WriteLine("MODE_CANCEL_REBIND PASS");
	BindStrip();
	Require(icons.All(i => !i.IsVisible()) && !stripRoot.Get("PROGRESS_BACK").IsVisible(), "Empty training clears the row");
	var second = Spawn("primitive-sanctuary", local, 15, 11);
	techTree.Update();
	Start(sanctuary, "worker");
	Start(second, "worker");
	void HoldCancel()
	{
		Require(CancelButton() == stop && stop.HandleMouseInput(down) && stop.HasMouseFocus, "Press the active training Cancel");
	}

	void ReleaseWithoutOrder()
	{
		panel.Tick();
		stop.HandleMouseInput(up);
		Require(!stop.HasMouseFocus && issued.Count == 0, "A rebound or hidden Cancel must discard the held gesture");
	}

	HoldCancel();
	world.Selection.Remove(sanctuary);
	world.Selection.Add(second);
	ReleaseWithoutOrder();
	HoldCancel();
	world.Selection.Remove(second);
	ReleaseWithoutOrder();
	Cancel(second, "worker");
	second.Dispose();
	world.Selection.Add(sanctuary);
	HoldCancel();
	Start(sanctuary, "worker");
	ReleaseWithoutOrder();
	HoldCancel();
	Cancel(sanctuary, "worker");
	ReleaseWithoutOrder();
	HoldCancel();
	world.Selection.Remove(sanctuary);
	stop.HandleMouseInput(up);
	Require(issued.Count == 0, "Recheck selection on release even without an intervening UI tick");
	world.Selection.Add(sanctuary);
	HoldCancel();
	world.Selection.Remove(sanctuary);
	world.Selection.Add(sanctuary);
	stop.HandleMouseInput(up);
	Require(!stop.HasMouseFocus && issued.Count == 0, "A selection round trip discards a held Cancel before the next tick");
	HoldCancel();
	Sync.RunUnsynced(world, () =>
	{
		world.OrderGenerator = new AbilityOrderGenerator(sanctuary, "SetRallyPoint", targetString: null);
		stop.HandleMouseInput(up);
		Require(!stop.HasMouseFocus && issued.Count == 0, "Entering rally mode invalidates a held queue action before the next tick");
		world.CancelInputMode();
	});
	Start(sanctuary, PendingResearch);
	Tick(1);
	var firstWorker = training.CurrentItem();
	var time = firstWorker.RemainingTime;
	BindStrip();
	panel.Tick();
	Require(strip.Layout(selection, native, 1f) && icons[1].IsVisible() &&
		widget.Children.OfType<SlotButtonWidget>().Any(s => s.Visible && s.Get<LabelWidget>("PROGRESS").GetText() == "#2"),
		"Research behind a worker uses the same second position as its portrait");
	Start(sanctuary, "worker");
	void CancelTail(string expected)
	{
		HoldCancel();
		panel.Tick();
		Require(stop.HandleMouseInput(up), "A stable Cancel works across UI ticks");
		var order = issued.Single();
		issued.Clear();
		Require(order.Subject == sanctuary && order.OrderString == "PwCancelProductionEntry" && order.TargetString == expected,
			"Cancel identifies the final entry of a mixed training queue");
		sanctuary.ResolveOrder(order);
	}

	foreach (var refresh in new[] { false, true })
	{
		HoldCancel();
		Cancel(sanctuary, PendingResearch);
		if (refresh)
			panel.Tick();
		stop.HandleMouseInput(up);
		Require(!stop.HasMouseFocus && issued.Count == 0, "A shifted entry discards a held Cancel with or without a UI tick");
		Cancel(sanctuary, "worker");
		Start(sanctuary, PendingResearch);
		Start(sanctuary, "worker");
	}

	Console.WriteLine("QUEUE_CANCEL_GUARD PASS");
	CancelTail("worker");
	CancelTail(PendingResearch);
	Require(training.AllQueued().Single() == firstWorker && firstWorker.RemainingTime == time && money.Cash == 900,
		"Removing a repeated unit then research preserves the first worker, progress and exact refunds");
	CancelTail("worker");
	BindStrip();
	Require(!strip.Layout(selection, native, 1f) && money.Cash == 1000, "Last cancellation frees the selection rows on the first update");
	Start(sanctuary, "worker");
	HoldCancel();
	Cancel(sanctuary, "worker");
	Start(sanctuary, ActiveResearch);
	ReleaseWithoutOrder();
	Start(sanctuary, "worker");
	BindStrip();
	Require(!strip.Layout(selection, native, 1f) && icons[1].IsVisible(), "Research-first mixed queues retain the compact layout");
	CancelButton().OnClick();
	var researchCancel = issued.Single();
	issued.Clear();
	Require(researchCancel.TargetString == ActiveResearch, "The research action still targets the latest research");
	sanctuary.ResolveOrder(researchCancel);
	BindStrip();
	Require(strip.Layout(selection, native, 1f), "Transition to a worker reserves the rows on the first update");
	Cancel(sanctuary, "worker");
	Require(money.Cash == 1000, "Mixed queue checks restore the full balance");
	bool RefreshSelection() => strip.Refresh(world, selection, native, 1f, _ => token);
	Start(sanctuary, "panel-worker");
	Require(RefreshSelection() && icons[0].IsVisible(), "First selection pass reserves the stat rows for active training");
	world.Selection.Remove(sanctuary);
	world.Selection.Add(worker);
	Require(!RefreshSelection() && !icons[0].IsVisible() && selection.Bounds.Width == native.Width,
		"Switching to a unit immediately restores the full stat area");
	world.Selection.Remove(worker);
	world.Selection.Add(sanctuary);
	Require(RefreshSelection(), "Reselecting the producer reserves its rows in the same pass");
	Cancel(sanctuary, "panel-worker");
	Require(!RefreshSelection() && !icons[0].IsVisible(), "Removing the last training entry restores the stat rows immediately");
	Console.WriteLine("QUEUE_GESTURES_MIXED PASS");
	CheckRally(sanctuary, widget, panel);
	world.Selection.Remove(sanctuary);
	var sanctuaryRoute = sanctuary.Trait<RallyPoint>().Path.ToArray();
	Require(sanctuaryRoute.Length == 2, "Keep the Sanctuary route as an independent control");

	// The local PowerHouse needs two free supply slots per accepted Powerman.
	var powerHouse = Spawn(PowerHouse, local, 12, 14);
	var extraHouse = Spawn("house", local, 16, 14);
	techTree.Update();
	world.Selection.Add(powerHouse);
	var powerQueue = powerHouse.Trait<PwProductionQueue>();
	var powerGoal = new CPos(18, 14);
	var rallyOrder = Sync.RunUnsynced(world, () =>
	{
		panel.Tick();
		var train = widget.Get<SlotButtonWidget>($"SLOT_{CommandPanelLogic.OrderSlots}");
		var rally = widget.Get<SlotButtonWidget>($"SLOT_{CommandPanelLogic.OrderSlots + 1}");
		Require(train.IsVisible() && rally.IsVisible() && !rally.IsDisabled(),
			"PowerHouse must expose explicit rally alongside training");
		Require(rally.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = Keycode.R }),
			"The PowerHouse rally button must handle R");
		rally.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Up, Key = Keycode.R });
		var pixel = renderer.ScreenPxPosition(map.CenterOfCell(powerGoal));
		return world.OrderGenerator.Order(world, powerGoal, pixel, Mouse(MouseButton.Left, MouseInputEvent.Up)).Single();
	});
	Require(rallyOrder.Subject == powerHouse && rallyOrder.OrderString == "SetRallyPoint" && !rallyOrder.Queued &&
		map.CellContaining(rallyOrder.Target.CenterPosition) == powerGoal && issued.Count == 0,
		"The explicit action must target the selected PowerHouse without starting training");
	powerHouse.ResolveOrder(rallyOrder);
	CheckPowerHouseRouting(powerHouse, powerGoal, sanctuary, sanctuaryRoute, widget, panel, issued);
	sanctuary.Dispose();
	Console.WriteLine($"RALLY_POWERHOUSE PASS producer={rallyOrder.Subject.Info.Name} order={rallyOrder.OrderString} target={powerGoal} key=R");
	var powerCash = money.Cash;
	var powerUsed = PwPopulation.Used(local);
	var powerDisplayed = PwPopulation.Displayed(local);
	Require(PwPopulation.Capacity(local) - powerUsed >= 12 && money.Resources == 0, "Supply and cash-only test for six Powermen");
	money.Cash = 1200;
	powerHouse.ResolveOrder(Order.StartProduction(powerHouse, PowerMan, 5));
	Tick(1);
	var powerFive = powerQueue.AllQueued().ToArray();
	Require(powerFive.Length == 5 && powerFive[0].Started && money.Cash == 200, "Five prepaid Powermen leave 200");
	var powerTime = powerFive[0].RemainingTime;
	Start(powerHouse, PowerMan);
	Require(powerQueue.AllQueued().Count() == 6 && money.Cash == 0 && PwPopulation.Used(local) == powerUsed + 12 &&
		PwPopulation.Displayed(local) == powerDisplayed + 2, "Six Powermen reserve twelve places with only one active");
	strip.Bind(powerQueue, _ => token);
	Require(strip.Layout(selection, native, 1f) && icons.Count(i => i.IsVisible()) == 5, "The PowerHouse strip has five portraits for six entries");
	var powerStop = CancelButton();
	var powerLabel = powerStop.Get<LabelWidget>("PROGRESS").GetText();
	var powerTitle = powerStop.GetTooltipText();
	var powerTip = powerStop.GetTooltipDesc();
	Console.WriteLine($"POWERHOUSE tail=6 label=[{powerLabel}] title=[{powerTitle}] tooltip=[{powerTip}] cash={money.Cash} remaining={powerTime}");
	powerStop.OnClick();
	var powerOrder = issued.Single();
	issued.Clear();
	Require(powerOrder.Subject == powerHouse && powerOrder.OrderString == "PwCancelProductionEntry" && powerOrder.TargetString == PowerMan,
		"The PowerHouse cancel action identifies a Powerman entry");
	powerHouse.ResolveOrder(powerOrder);
	powerHouse.ResolveOrder(powerOrder);
	Require(powerQueue.AllQueued().SequenceEqual(powerFive) && powerFive[0].RemainingTime == powerTime &&
		money.Cash == 200 && money.Resources == 0 && PwPopulation.Used(local) == powerUsed + 10 &&
		PwPopulation.Displayed(local) == powerDisplayed + 2, "Duplicate delivery removes only the sixth Powerman and refunds exactly once");
	strip.Bind(powerQueue, _ => token);
	var powerBack = CancelButton();
	var powerBackLabel = powerBack.Get<LabelWidget>("PROGRESS").GetText();
	var powerBackTip = powerBack.GetTooltipDesc();
	Console.WriteLine($"POWERHOUSE tail=5 label=[{powerBackLabel}] title=[{powerBack.GetTooltipText()}] tooltip=[{powerBackTip}] cash={money.Cash} remaining={powerFive[0].RemainingTime}");
	Require(powerBackLabel == "" && powerBackTip == "" && icons.All(i => i.IsVisible()), "The ordinary five-entry action returns immediately");
	foreach (var entry in powerFive)
		Cancel(powerHouse, entry.Item);
	Require(!powerQueue.AllQueued().Any() && money.Cash == 1200 && PwPopulation.Used(local) == powerUsed, "All PowerHouse reservations returned");
	money.Cash = powerCash;
	world.Selection.Remove(powerHouse);
	powerHouse.Dispose();
	extraHouse.Dispose();
	Tick(1);
	Require(powerLabel == "#6" && powerTip.Contains("#6") && powerTip.Contains(PowerMan), "The PowerHouse Cancel label and tooltip must identify entry #6");
	Console.WriteLine("QUEUE_POWERHOUSE_OVERFLOW PASS");
	Console.WriteLine("QUEUE_PANEL PASS");
}

void CheckPowerHouseRouting(Actor selected, CPos goal, Actor sanctuary, CPos[] sanctuaryRoute,
	Widget widget, CommandPanelLogic panel, List<Order> issued)
{
	var cash = money.Cash;
	var controller = new PwWorldInteractionControllerWidget(world, renderer);
	void ClickSlot(int index)
	{
		panel.Tick();
		var slot = widget.Get<SlotButtonWidget>($"SLOT_{CommandPanelLogic.OrderSlots + index}");
		var bounds = slot.Bounds;
		slot.Bounds = new WidgetBounds(10, 10, 32, 32);
		var point = new int2(slot.RenderBounds.Left + 16, slot.RenderBounds.Top + 16);
		var press = Mouse(MouseButton.Left, MouseInputEvent.Down) with { Location = point };
		Require(slot.IsVisible() && !slot.IsDisabled() && slot.HandleMouseInput(press) && slot.HasMouseFocus &&
			issued.Count == 0, $"PowerHouse slot {index} must take the press without issuing a command");
		slot.HandleMouseInput(press with { Event = MouseInputEvent.Up });
		Require(!slot.HasMouseFocus, "The panel must release mouse capture");
		slot.Bounds = bounds;
	}

	void Ground(Actor producer, MouseButton button, CPos cell)
	{
		var view = renderer.Viewport.WorldToViewPx(renderer.ScreenPxPosition(map.CenterOfCell(cell)));
		Require(renderer.Viewport.ViewToWorld(view) == cell, $"Ground click did not round-trip to {cell}");
		var input = Mouse(button, MouseInputEvent.Down) with { Location = view };
		Sync.RunUnsynced(world, () =>
		{
			if (button == MouseButton.Left)
				ClickSlot(1);
			Require(controller.HandleMouseInput(input) && issued.Count == 0, "Ground press must not issue an order");
			Require(controller.HandleMouseInput(input with { Event = MouseInputEvent.Up }) &&
				world.Selection.Actors.SequenceEqual([producer]), "Target release must retain the producer");
		});
		if (button == MouseButton.Left)
		{
			var order = issued.Single();
			Require(order.Subject == producer && order.OrderString == "SetRallyPoint" && !order.Queued &&
				map.CellContaining(order.Target.CenterPosition) == cell, "The explicit slot must issue exactly one aligned rally order");
			issued.Clear();
			producer.ResolveOrder(order);
			Require(producer.Trait<RallyPoint>().Path.SequenceEqual([cell]), "The producer must accept the clicked cell");
		}
		else
			Require(issued.Count == 0, "An ordinary world right-click cannot issue a rally or APM order");
		Console.WriteLine($"RALLY_ORDERS producer={producer.ActorID} button={button} cell={cell} " +
			$"path=[{string.Join(";", producer.Trait<RallyPoint>().Path)}]");
	}

	var alternate = new CPos(18, 16);
	Ground(selected, MouseButton.Right, alternate);
	Require(selected.Trait<RallyPoint>().Path.SequenceEqual([goal]), "Right-click must keep the route set with R");
	Ground(selected, MouseButton.Left, alternate);
	Ground(selected, MouseButton.Left, goal);
	var added = Spawn(PowerHouse, local, 12, 5);
	techTree.Update();
	// The engine registers the indicators at frame end, then updates their positions on the next tick.
	Tick(2);

	void CheckRoutes()
	{
		Require(selected.Trait<RallyPoint>().Path.SequenceEqual([goal]), "The selected PowerHouse must retain its destination");
		Require(sanctuary.Trait<RallyPoint>().Path.SequenceEqual(sanctuaryRoute), "R must leave the existing Sanctuary route intact");
		Require(added.Trait<RallyPoint>().Path.Count == 0, "A new PowerHouse must not inherit a global destination");
	}

	void Train(Actor producer, CPos exit, CPos destination)
	{
		Sync.RunUnsynced(world, () => ClickSlot(0));
		var order = issued.Single();
		Require(order.Subject == producer && order.OrderString == "StartProduction" && order.TargetString == PowerMan &&
			order.ExtraData == 1, "The train slot must issue one PowerMan order to the selected building");
		issued.Clear();
		producer.ResolveOrder(order);
		Tick(1);
		var training = producer.Trait<PwProductionQueue>().CurrentItem();
		Require(training is { Started: true } && training.Item == PowerMan, "PowerHouse must start fighter training");
		Console.WriteLine($"RALLY_ACCEPTED producer={producer.ActorID} order={order.OrderString} unit={training.Item} started={training.Started}");
		Tick(training.RemainingTime + 1);
		var unit = world.Actors.Single(a => a.Owner == local && a.Info.Name == PowerMan);
		Require(unit.Location == exit, $"Expected PowerMan at {exit}, got {unit.Location}");
		for (var tick = 0; tick < 400 && !unit.IsIdle; tick++)
		{
			Tick(1);
			if (exit == destination)
				Require(unit.Location == exit, "The new producer's unit followed another building's route");
		}

		Require(unit.IsIdle && unit.IsInWorld && unit.Location == destination,
			$"PowerMan from {exit} must settle at {destination}, got {unit.Location}");
		Console.WriteLine($"RALLY_POWERMAN producer={producer.ActorID} exit={exit} idle={unit.Location}");
		unit.Dispose();
		Tick(1);
	}

	CheckRoutes();
	var target = map.CenterOfCell(goal);
	Require(RallyMarkers().SequenceEqual([target, target]), "Show only the selected PowerHouse marker");
	Train(selected, new CPos(13, 14), goal);
	world.Selection.Combine(world, [added], false, false);
	Ground(added, MouseButton.Right, goal);
	Require(RallyMarkers().Length == 0, "A new PowerHouse must have no rally marker");
	var newExit = new CPos(13, 5);
	Train(added, newExit, newExit);
	world.Selection.Combine(world, [selected], false, false);
	CheckRoutes();
	added.Dispose();
	Tick(1);
	money.Cash = cash;
	Console.WriteLine("RALLY_NO_GLOBAL_TRANSFER PASS existing=unchanged new=exit");
}

Actor Spawn(string type, Player owner, int x, int y) =>
	world.CreateActor(type, [new OwnerInit(owner), new LocationInit(new CPos(x, y))]);

void Place(Actor builder, Target target) =>
	builder.ResolveOrder(new Order(Builder.OrderID, builder, target, false) { TargetString = "house" });

void Tick(int ticks)
{
	for (var i = 0; i < ticks; i++)
		world.Tick();
}

IEnumerable<string> Names() => queue.AllQueued().Select(item => item.Item);

static void Start(Actor producer, string name, bool priority = false)
{
	var order = Order.StartProduction(producer, name, 1);
	if (priority)
		order.ExtraLocation = new CPos(1, 0);
	producer.ResolveOrder(order);
}

static void Cancel(Actor producer, string name) => producer.ResolveOrder(Order.CancelProduction(producer, name, 1));
static int Health(Actor actor) => actor.Trait<Health>().HP;
static MouseInput Mouse(MouseButton button, MouseInputEvent action) => new(action, button, int2.Zero, int2.Zero, Modifiers.None, 1);

static void Require(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}
