using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

Console.OutputEncoding = Encoding.UTF8;
var (engine, modSearchPaths, support, log) = (args[0], args[1], args[2], args[3]);
var selectionLifetime = args.Skip(4).Contains("--selection-lifetime", StringComparer.Ordinal);
const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
foreach (var field in new[] { "systemSupportPath", "modernUserSupportPath", "legacyUserSupportPath" })
	typeof(Platform).GetField(field, PrivateStatic).SetValue(null, support);
var tick = typeof(Game).GetMethod("LogicTick", PrivateStatic);
var orderManager = typeof(Game).GetField("OrderManager", PrivateStatic);
var localOrders = typeof(OrderManager).GetField("localOrders", BindingFlags.Instance | BindingFlags.NonPublic);
typeof(Game).GetMethod("Initialize", PrivateStatic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", "Game.Platform=Null", "Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		$"Engine.EngineDir={engine}", $"Engine.SupportDir={support}", $"Engine.ModSearchPaths={modSearchPaths}",
		$"Engine.LogDir={log}", $"Engine.ReplayDir={log}",
	])]);


foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", selectionLifetime ? "TRIBE_DEMON" : "TRIBE_PRI", "MISSION_01", "STARTGAME_BUTTON" })
	Click(Ui.Root.Get(id));

var mission = selectionLifetime ? "demon-01" : "primitive-01";
var map = Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == mission);
World CurrentWorld() => ((OrderManager)orderManager.GetValue(null)).World;
WaitFor(() => CurrentWorld()?.Map.Uid == map.Uid && CurrentWorld().WorldTick > 0, selectionLifetime ? "Demon mission started" : "Primitive mission started");
var world = CurrentWorld();
var input = new DefaultInputHandler(world);
var panel = Ui.Root.Get("COMMAND_PANEL");
var guard = panel.Get("SLOT_4");
var hold = panel.Get("SLOT_3");
WaitFor(() => !hold.IsVisible(), "empty selection hides Orders");

Actor Find(string type) => world.Actors.First(a => a.Owner == world.LocalPlayer && a.Info.Name == type);
if (selectionLifetime)
{
	CheckSelectionLifetime();
	Finish();
	Console.WriteLine("OPW34_SELECTION_LIFETIME PASS");
	Environment.Exit(0);
}

var worker = Find("primitive-buildman");
var fighter = Find("primitive-powerman");
var chief = Find("primitive-chief");
var building = Find("primitive-sanctuary");
int VisibleSlots() => panel.Children.Count(w => w.Id.StartsWith("SLOT_", StringComparison.Ordinal) && w.IsVisible());
Select(building);
WaitFor(() => !hold.IsVisible() && VisibleSlots() > 0, "building panel retains production");
Select(worker);
WaitFor(() => hold.IsVisible(), "worker has Guard and Hold");
Check(VisibleSlots() > 0, "worker retains build choices");
Select(chief);
WaitFor(() => hold.IsVisible(), "Chief has Guard and Hold");
Select(fighter);
// OPW-36 PowerMan has five commands. Share meat requires multiple eligible units.
WaitFor(() => VisibleSlots() == 5 && Enumerable.Range(0, 5).All(i => panel.Get($"SLOT_{i}").IsVisible())
	&& !panel.Get("SLOT_5").IsVisible(), "single fighter shows Attack, Hunt, Patrol, Hold and Guard without Share meat");
Check(hold.IsVisible(), "fighter shows Guard and Hold");

Press(panel.Get("SLOT_0"));
Check(world.OrderGenerator.GetType().Name == "PwAttackMoveOrderGenerator", "Attack still targets the map");
Press(panel.Get("SLOT_2"));
Check(world.OrderGenerator.GetType().Name == "PatrolOrderGenerator", "Patrol still targets the map");
Press(guard);
Check(world.OrderGenerator.GetType().Name == "PwUnitOrderGenerator", "Guard clears pending Patrol targeting");
WaitFor(() => Guarding(fighter) && ((dynamic)guard).IsHighlighted(), "Guard applies without a target");

dynamic autoTarget = Trait(fighter, "AutoTarget");
dynamic hunter = Trait(fighter, "PwHunter");
string originalStance = autoTarget.Stance.ToString();
dynamic mobile = Trait(fighter, "Mobile");
var origin = fighter.CenterPosition;
var destination = new[] { new CVec(-7, 0), new CVec(0, -7), new CVec(0, 7), new CVec(7, 0) }
	.Select(d => fighter.Location + d).First(c => world.Map.Contains(c) && mobile.CanEnterCell(c));
Move();
WaitFor(() => fighter.CenterPosition != origin, "fighter began moving");
Press(hold);
WaitFor(() => Holding(fighter), "Hold button order executed");
Check(autoTarget.Stance.ToString() == "Defend" && !autoTarget.AllowMove && ((dynamic)hold).IsHighlighted(), "Hold uses stationary auto-targeting");
var hunt = panel.Get("SLOT_1");
Press(hunt);
WaitFor(() => hunter.Hunting && !Holding(fighter), "Hunt releases Hold");
Press(hold);
WaitFor(() => Holding(fighter), "Hold stops the hunting fighter");
var settleTick = world.WorldTick + 5;
WaitFor(() => world.WorldTick >= settleTick, "settle after interrupting movement");
var heldPosition = fighter.CenterPosition;
var heldUntil = world.WorldTick + 12;
WaitFor(() => world.WorldTick >= heldUntil, "advance held actor");
Check(fighter.CenterPosition == heldPosition, "held actor stays in place");

Press(hold);
Press(guard);
WaitFor(() => Guarding(fighter) && !Holding(fighter), "Guard releases Hold without a target");
Check(hunter.Hunting && autoTarget.AllowMove && ((dynamic)guard).IsHighlighted(), "Guard permits pursuit and retains Hunt");
Press(hunt);
var afterRepeat = world.WorldTick + 12;
WaitFor(() => world.WorldTick >= afterRepeat, "process repeated Hunt click");
Check(hunter.Hunting && ((dynamic)hunt).IsHighlighted(), "repeat Hunt click leaves the fighter armed and highlighted");

Press(panel.Get("SLOT_0"));
Check(world.OrderGenerator.GetType().Name == "PwAttackMoveOrderGenerator" && hunter.Hunting,
	"entering Attack targeting retains Hunt");
var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", PrivateStatic).GetValue(null);
var attackCell = fighter.Location;
var attackPosition = world.Map.CenterOfCell(attackCell);
renderer.Viewport.Center(attackPosition);
var click = renderer.Viewport.WorldToViewPx(renderer.ScreenPxPosition(attackPosition));
Check(renderer.Viewport.ViewToWorld(click) == attackCell, "Attack click targets the fighter's current cell");

var orders = (List<Order>)localOrders.GetValue(orderManager.GetValue(null));
var beforeAttack = orders.Count;
input.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.None, click, default, Modifiers.None, 0));
input.OnMouseInput(new MouseInput(MouseInputEvent.Down, MouseButton.Left, click, default, Modifiers.None, 1));
input.OnMouseInput(new MouseInput(MouseInputEvent.Up, MouseButton.Left, click, default, Modifiers.None, 1));
var accepted = orders.Skip(beforeAttack).ToArray();
Check(accepted.Length == 1 && accepted[0].OrderString == "AttackMove"
	&& accepted[0].GroupedActors.SequenceEqual([fighter]), "map click issues Attack Move only for the selected fighter");
WaitFor(() => !hunter.Hunting, "accepted Attack Move clears Hunt for movement check");
Check(!((dynamic)hunt).IsHighlighted(), "Attack Move clears the Hunt highlight");
Console.WriteLine("OPW41_HUNT_WAVE2_INPUT PASS");
Console.WriteLine("OPW34_OPW36_COMMAND_GRID PASS");

Select(fighter, worker);

Press(hold);
WaitFor(() => Holding(fighter) && Holding(worker), "mixed selection receives Hold");
var beforeMove = fighter.CenterPosition;
Move();
WaitFor(() => !Holding(fighter) && fighter.CenterPosition != beforeMove, "ordinary move releases Hold and moves fighter");
Check(Holding(worker) && autoTarget.Stance.ToString() == originalStance, "move only releases the actor ordered to move");
Press(guard);
WaitFor(() => Guarding(fighter) && Guarding(worker) && ((dynamic)guard).IsHighlighted(),
	"the moving fighter and holding worker both enter Guard");
Console.WriteLine("OPW34_GUARD_TARGETING PASS");
CheckGuard();

Game.Disconnect();
Ui.ResetAll();
Game.LoadShellMap();
foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", "TRIBE_DEMON", "MISSION_01", "STARTGAME_BUTTON" })
	Click(Ui.Root.Get(id));

var demonMap = Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == "demon-01");
WaitFor(() => CurrentWorld()?.Map.Uid == demonMap.Uid && CurrentWorld().WorldTick > 0, "Demon mission started");
world = CurrentWorld();
input = new DefaultInputHandler(world);
panel = Ui.Root.Get("COMMAND_PANEL");
guard = panel.Get("SLOT_4");
hold = panel.Get("SLOT_3");
foreach (var type in new[] { "demon-devil", "demon-skeleton", "demon-risezombie1" })
{
	var actor = Find(type);
	Select(actor);
	WaitFor(() => hold.IsVisible() && VisibleSlots() >= 3, $"{type} shows position, attack, patrol and hunt commands");

	dynamic demonTarget = Trait(actor, "AutoTarget");
	Press(hold);
	WaitFor(() => Holding(actor), $"{type} executes Hold");
	Check(!demonTarget.AllowMove && ((dynamic)hold).IsHighlighted(), $"{type} uses stationary auto-targeting");
	Press(guard);
	WaitFor(() => Guarding(actor) && !Holding(actor) && demonTarget.AllowMove && ((dynamic)guard).IsHighlighted(),
		$"{type} releases Hold and guards without a target");
}
Console.WriteLine("OPW34_DEMON_POSITION_COMMANDS PASS");

Finish();
Console.WriteLine("OPW34_POSITION_COMMANDS_FOCUSED PASS");
Environment.Exit(0);

void CheckGuard()
{
	Select(chief);
	dynamic mover = Trait(chief, "Mobile");
	dynamic mana = Trait(chief, "PwMana");
	mana.SetShare(0, 75);
	foreach (var key in new Keycode?[] { Keycode.G, Keycode.D, null })
	{
		var start = chief.CenterPosition;
		var goal = new[] { new CVec(-8, 0), new CVec(0, -8), new CVec(0, 8), new CVec(8, 0) }
			.Select(offset => chief.Location + offset).First(c => world.Map.Contains(c) && mover.CanEnterCell(c));
		world.IssueOrder(new Order("Move", chief, Target.FromCell(world, goal), false));
		WaitFor(() => !Guarding(chief) && chief.CenterPosition != start, "Chief starts moving and releases Guard");
		if (key.HasValue)
		{
			var down = new KeyInput { Event = KeyInputEvent.Down, Key = key.Value, MultiTapCount = 1 };
			Check(Sync.RunUnsynced(world, () => Ui.HandleKeyPress(down)), $"Guard key {key} handled");
			Sync.RunUnsynced(world, () => Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Up, Key = key.Value }));
		}
		else
			Press(guard);

		WaitFor(() => Guarding(chief) && chief.IsIdle && ((dynamic)guard).IsHighlighted(), "Guard stops and highlights");
		var stopped = chief.CenterPosition;
		int before = mana.Mana;
		WaitFor(() => mana.Mana >= before + 2, "Chief regenerates mana during Guard");
		Check(chief.Location != goal && chief.CenterPosition == stopped && Guarding(chief), "Chief stays short of the Move goal");
		Console.WriteLine($"Guard {key?.ToString() ?? "button"} at {stopped}, mana {before} to {mana.Mana}");
	}

	bool Free(CPos c) => world.Map.Contains(c) && !world.ActorMap.AnyActorsAt(c) && mover.CanEnterCell(c);
	var cell = world.Map.FindTilesInCircle(chief.Location, 10).First(c => Free(c) && Free(c + new CVec(0, 1))
		&& Free(c + new CVec(1, 0)) && Free(c + new CVec(1, 1)));
	var tower = world.CreateActor("primitive-stonetower", [new OwnerInit(world.LocalPlayer), new LocationInit(cell)]);
	Select(tower);
	dynamic detector = Trait(tower, "DetectCloaked");
	dynamic upgrades = Trait(world.LocalPlayer.PlayerActor, "PwUpgrades");
	const string detection = "primitive-upgrade-stonetower-detection-1";
	foreach (var researched in new[] { false, true })
	{
		if (researched)
			upgrades.Complete(world.Map.Rules.Actors[detection]);
		WaitFor(() => upgrades.IsResearched(detection) == researched && detector.IsTraitDisabled != researched,
			$"Tower detection active={researched}");
		Select(tower);
		Check(VisibleSlots() == 2, "Stone Tower has two commands");
		Press(panel.Get("SLOT_6"));
		Check(world.OrderGenerator.GetType().Name == "DefenseAttackOrderGenerator", "Tower Attack targets the map");
		Press(panel.Get("SLOT_7"));
		Check(world.OrderGenerator.GetType().Name == "PwUnitOrderGenerator", "Tower Guard cancels Attack targeting");
		WaitFor(() => Guarding(tower) && ((dynamic)panel.Get("SLOT_7")).IsHighlighted(), "Tower guards without a target");
	}

	Console.WriteLine("FIX06_GUARD PASS");
}

void CheckSelectionLifetime()
{
	// Observe submitted orders before the order manager sends or discards them.
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", BindingFlags.Instance | BindingFlags.NonPublic)
		.GetValue(orderManager.GetValue(null));
	// This is the delegate invoked by ButtonWidget.Draw.
	bool Highlighted() => ((dynamic)hold).IsHighlighted();
	void CheckHold(params Actor[] actors)
	{
		var start = pending.Count;
		Press(hold);
		var issued = pending.Skip(start).ToArray();
		Check(issued.Length == actors.Length && issued.All(o => o.OrderString == "PwHold" && !o.Queued)
			&& issued.Select(o => o.Subject).ToHashSet().SetEquals(actors), "Hold targets the selected live actors");
	}

	var devil = Find("demon-devil");
	var skeleton = Find("demon-skeleton");
	Select(devil);
	CheckHold(devil);
	WaitFor(() => Holding(devil), "the live Devil executes Hold");
	Select(devil, skeleton);
	Check(!Highlighted(), "one holding unit does not highlight Hold for two live units");
	CheckHold(devil, skeleton);
	WaitFor(() => Holding(skeleton), "the live Skeleton executes Hold");
	Check(Highlighted(), "all holding units highlight Hold");
	var start = pending.Count;
	Press(guard);
	var orders = pending.Skip(start).ToArray();
	Check(orders.Length == 2 && orders.All(o => o.OrderString == "PwGuard" && !o.Queued)
		&& orders.Select(o => o.Subject).ToHashSet().SetEquals([devil, skeleton]), "Guard targets both selected actors");
	WaitFor(() => Guarding(devil) && Guarding(skeleton) && !Highlighted() && ((dynamic)guard).IsHighlighted(),
		"Guard replaces the Hold highlight");
	var zombie = Find("demon-risezombie1");
	Select(zombie);
	zombie.Dispose();
	world.Tick();
	Select();
	Check(!hold.IsVisible() && !guard.IsVisible(), "empty selection hides the integrated Orders slots");
}

void Finish()
{
	Game.Disconnect();
	Log.Dispose();
	Check(!Directory.EnumerateFiles(log, "exception*.log", SearchOption.AllDirectories).Any(), "no exception logs in the focused run");
}

void Move() => world.IssueOrder(new Order("Move", fighter, Target.FromCell(world, destination), false));

void Press(Widget button)
{
	Check(button.IsVisible() && !((dynamic)button).IsDisabled(), $"{button.Id} visible and enabled");
	var bounds = button.RenderBounds;
	var point = new int2(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
	input.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.None, point, default, Modifiers.None, 0));
	input.OnMouseInput(new MouseInput(MouseInputEvent.Down, MouseButton.Left, point, default, Modifiers.None, 1));
	if (!button.HasMouseFocus)
	{
		for (var node = button; node != null; node = node.Parent)
			Console.WriteLine($"{node.Id}: {node.EventBounds} visible={node.IsVisible()} contains={node.EventBoundsContains(point)}");
		Console.WriteLine($"Root children: {string.Join(", ", Ui.Root.Children.Select(w => $"{w.Id}={w.IsVisible()}"))}, focus={Ui.MouseFocusWidget?.Id}");
	}
	Check(button.HasMouseFocus, $"{button.Id} can be clicked at {point} (under mouse: {Ui.MouseOverWidget?.Id})");
	input.OnMouseInput(new MouseInput(MouseInputEvent.Up, MouseButton.Left, point, default, Modifiers.None, 1));
}

void Select(params Actor[] actors)
{
	world.Selection.Combine(world, actors, false, false);
	Sync.RunUnsynced(world, Ui.Tick);
}

// OpenRA loads mod assemblies in their own context. Inspect the active instances.
static object Trait(Actor actor, string type) => actor.TraitsImplementing<object>().Single(t => t.GetType().Name == type);
static bool Guarding(Actor actor) => ((dynamic)Trait(actor, "PwHold")).Guarding;
static bool Holding(Actor actor) => (bool)Trait(actor, "PwHold").GetType()
	.GetMethod("IsHolding", BindingFlags.Public | BindingFlags.Static).Invoke(null, [actor]);

void WaitFor(Func<bool> ready, string condition)
{
	var timer = Stopwatch.StartNew();
	while (!ready() && timer.Elapsed < TimeSpan.FromSeconds(10))
	{
		tick.Invoke(null, null);
		Thread.Sleep(10);
	}

	Check(ready(), condition);
}

static void Click(Widget button)
{
	dynamic control = button;
	Check(button.IsVisible() && !control.IsDisabled(), $"{button.Id} visible and enabled");
	control.OnClick();
}

static void Check(bool success, string condition)
{
	if (!success)
		throw new InvalidOperationException(condition);
}
