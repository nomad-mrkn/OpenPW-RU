using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.FileSystem;
using OpenRA.Graphics;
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
Game.Settings = new Settings(Path.Combine(support, "settings.yaml"), new Arguments(["Game.Platform=Null"]));
var platformAssembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "OpenRA.Platforms.Null.dll"));
var platform = (IPlatform)Activator.CreateInstance(platformAssembly.GetType("OpenRA.Platforms.Null.NullPlatform", true));
using var graphics = Game.Renderer = new Renderer(platform, Game.Settings.Graphics, 256);
Game.Sound = new Sound(platform, Game.Settings.Sound);

var fixture = Path.Combine(modsPath, "fixture");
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
Console.WriteLine("OPW41_CONSTRUCTION_ORDERS_FOCUSED PASS");
Console.WriteLine("OPW41_CONSTRUCTION_PANEL_CANCEL PASS");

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
		Require(order.Subject == factory && order.OrderString == "CancelProduction" && order.ExtraData == 1,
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
	ApplyPanelAction(cancel.OnClick);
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
	panel.Tick();
	var pending = widget.Children.OfType<SlotButtonWidget>().Single(s => s.Visible && s.Get<LabelWidget>("PROGRESS").GetText() == "#1");
	ApplyPanelAction(pending.OnRightClick);
	Require(money.Cash == 500 && money.Resources == 0 && Names().SequenceEqual([ActiveResearch])
		&& queue.CurrentItem() == active && active.RemainingTime == remaining,
		"Targeted right-click refunds pending research and preserves the active item and progress");
	Cancel(factory, ActiveResearch);

	money.Cash = 1400;
	Start(factory, "research-a");
	Start(factory, PendingResearch);
	Start(factory, "research-c");
	Start(factory, "trainee");
	Require(Names().SequenceEqual(["research-a", PendingResearch, "research-c", "trainee"]), "Mixed queue has two pending upgrades and a trainee");
	ApplyPanelAction(CancelButton().OnClick);
	Require(Names().SequenceEqual(["research-a", PendingResearch, "trainee"]), "Shared Cancel removes the latest pending upgrade and leaves training queued");
	Cancel(factory, PendingResearch);
	Cancel(factory, "research-a");
	Cancel(factory, "trainee");
	world.Selection.Remove(factory);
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
