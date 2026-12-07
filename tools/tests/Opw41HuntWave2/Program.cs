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
var modes = panel.Get("UNIT_POSITION_COMMANDS");
var guard = modes.Get("GUARD_POSITION");
var hold = modes.Get("HOLD_POSITION");
WaitFor(() => !modes.IsVisible(), "empty selection hides position commands");
Check(((dynamic)guard).GetText() == "Охрана" && ((dynamic)hold).GetText() == "Стой", "compact Russian button labels");
Check(((dynamic)hold).GetTooltipDesc() == "Остановиться и атаковать врагов в радиусе атаки до нового приказа.",
	"Russian Hold tooltip description");
Check(((dynamic)hold).GetTooltipText() == "Удерживать позицию", "Russian hold tooltip label");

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
WaitFor(() => !modes.IsVisible() && VisibleSlots() > 0, "building panel retains production");
Select(worker);
WaitFor(() => modes.IsVisible(), "worker has Guard and Hold");
Check(VisibleSlots() > 0, "worker retains build choices");
Select(chief);
WaitFor(() => modes.IsVisible(), "Chief has Guard and Hold");
Select(fighter);
WaitFor(() => VisibleSlots() == 3, "fighter retains Attack, Patrol and Hunt");
Check(modes.IsVisible(), "fighter shows Guard and Hold");
foreach (var (position, cell) in new[] { (guard, panel.Get("SLOT_3")), (hold, panel.Get("SLOT_4")) })
	Check(position.IsVisible() && position.RenderBounds == cell.RenderBounds && !cell.IsVisible(),
		$"{position.Id} occupies {cell.Id}");

Press(panel.Get("SLOT_0"));
Check(world.OrderGenerator.GetType().Name == "PwAttackMoveOrderGenerator", "Attack still targets the map");
Press(panel.Get("SLOT_2"));
Check(world.OrderGenerator.GetType().Name == "PatrolOrderGenerator", "Patrol still targets the map");
Press(guard);
Check(world.OrderGenerator.GetType().Name != "PatrolOrderGenerator", "Guard clears pending map targeting");

dynamic mode = Trait(fighter, "PwPositionMode");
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
WaitFor(() => mode.Holding, "Hold button order executed");
Check(autoTarget.Stance.ToString() == "Defend" && !autoTarget.AllowMove && ((dynamic)hold).IsHighlighted(), "Hold uses stationary auto-targeting");
var hunt = panel.Get("SLOT_1");
Press(hunt);
WaitFor(() => hunter.Hunting, "Hunt remains selectable while held");
var settleTick = world.WorldTick + 5;
WaitFor(() => world.WorldTick >= settleTick, "settle after interrupting movement");
var heldPosition = fighter.CenterPosition;
var heldUntil = world.WorldTick + 12;
WaitFor(() => world.WorldTick >= heldUntil, "advance held actor");
Check(fighter.CenterPosition == heldPosition, "held actor stays in place");

Press(hold);
Press(guard);
WaitFor(() => !mode.Holding, "Guard button order executed");
Check(autoTarget.Stance.ToString() == originalStance && hunter.Hunting, "Guard restores prior stance and retains Hunt");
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
dynamic workerMode = Trait(worker, "PwPositionMode");
Press(hold);
WaitFor(() => mode.Holding && workerMode.Holding, "mixed selection receives Hold");
var beforeMove = fighter.CenterPosition;
Move();
WaitFor(() => !mode.Holding && fighter.CenterPosition != beforeMove, "ordinary move releases Hold and moves fighter");
Check(workerMode.Holding && autoTarget.Stance.ToString() == originalStance, "move only releases the actor ordered to move");
Check(fighter.Location != destination, "fighter is still on the way when Guard is pressed");
Press(guard);
WaitFor(() => !workerMode.Holding, "mixed selection receives Guard");
var guardSettled = world.WorldTick + 5;
WaitFor(() => world.WorldTick >= guardSettled, "settle after Guard cancels movement");
var guardedPosition = fighter.CenterPosition;
var guardUntil = world.WorldTick + 12;
WaitFor(() => world.WorldTick >= guardUntil, "advance actor after Guard");
Check(fighter.CenterPosition == guardedPosition && fighter.Location != destination, "Guard stops an ordinary move");

Select(fighter);
Press(guard);
var enemy = world.Players.Single(p => p.InternalName == "Demon");
var enemyCell = new[] { new CVec(-4, 0), new CVec(0, -4), new CVec(0, 4), new CVec(4, 0) }
	.Select(d => fighter.Location + d).First(c => world.Map.Contains(c) && mobile.CanEnterCell(c));
Actor target = null;
world.AddFrameEndTask(w => target = w.CreateActor("demon-risezombie1", [new OwnerInit(enemy), new LocationInit(enemyCell)]));
WaitFor(() => target != null && fighter.CenterPosition != guardedPosition, "guarding fighter pursues a hostile outside melee range");
WaitFor(() => target.IsDead, "guarding fighter defeats the hostile");
Check(!fighter.IsDead && !mode.Holding, "guarding fighter survives combat");
var combatSettled = world.WorldTick + 10;
WaitFor(() => world.WorldTick >= combatSettled && fighter.IsIdle, "Guard settles after target loss");
var combatPosition = fighter.CenterPosition;
Check(combatPosition != guardedPosition, "Guard settles at the combat position");
var combatUntil = world.WorldTick + 48;
WaitFor(() => world.WorldTick >= combatUntil, "advance Guard after target loss");
Check(fighter.CenterPosition == combatPosition && fighter.IsIdle, "Guard stays at the combat position after target loss");
Console.WriteLine("OPW34_GUARD_TARGET_LOSS PASS");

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
modes = panel.Get("UNIT_POSITION_COMMANDS");
guard = modes.Get("GUARD_POSITION");
hold = modes.Get("HOLD_POSITION");
foreach (var type in new[] { "demon-devil", "demon-skeleton", "demon-risezombie1" })
{
	var actor = Find(type);
	Select(actor);
	WaitFor(() => modes.IsVisible() && VisibleSlots() >= 3, $"{type} shows position, attack, patrol and hunt commands");
	dynamic demonMode = Trait(actor, "PwPositionMode");
	dynamic demonTarget = Trait(actor, "AutoTarget");
	string demonStance = demonTarget.Stance.ToString();
	Press(hold);
	WaitFor(() => demonMode.Holding, $"{type} executes Hold");
	Check(!demonTarget.AllowMove && ((dynamic)hold).IsHighlighted(), $"{type} uses stationary auto-targeting");
	Press(guard);
	WaitFor(() => !demonMode.Holding, $"{type} executes Guard");
	Check(demonTarget.Stance.ToString() == demonStance, $"{type} restores its previous stance");
}
Console.WriteLine("OPW34_DEMON_POSITION_COMMANDS PASS");

Finish();
Console.WriteLine("OPW34_POSITION_COMMANDS_FOCUSED PASS");
Environment.Exit(0);

void CheckSelectionLifetime()
{
	// Observe submitted orders before the order manager sends or discards them.
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", BindingFlags.Instance | BindingFlags.NonPublic)
		.GetValue(orderManager.GetValue(null));
	// This is the delegate invoked by ButtonWidget.Draw.
	bool Highlighted() => ((dynamic)hold).IsHighlighted();
	void CheckOrders(Widget button, string order, params Actor[] actors)
	{
		var start = pending.Count;
		Press(button);
		var issued = pending.Skip(start).ToArray();
		Check(issued.Length == actors.Length && issued.All(o => o.OrderString == order)
			&& issued.Select(o => o.Subject).ToHashSet().SetEquals(actors), $"{order} targets only the expected actors");
	}

	var zombie = Find("demon-risezombie1");
	Select(zombie);
	Check(modes.IsVisible() && !Highlighted(), "the live zombie exposes Hold without highlighting it");
	Press(panel.Get("SLOT_0"));
	var attackMode = world.OrderGenerator;
	Check(attackMode.GetType().Name == "PwAttackMoveOrderGenerator", "Attack enters map targeting");
	zombie.Dispose();
	world.Tick(); // Flush disposal without another Ui.Tick or command panel update.
	Check(zombie.Disposed && !zombie.IsInWorld, "the selected zombie was disposed");
	Check(!Highlighted(), "stale-only selection has no Hold highlight");
	CheckOrders(hold, "PwHoldPosition");
	CheckOrders(guard, "PwGuardPosition");
	Check(world.OrderGenerator == attackMode, "stale-only position commands leave map targeting active");

	var devil = Find("demon-devil");
	var skeleton = Find("demon-skeleton");
	dynamic devilMode = Trait(devil, "PwPositionMode");
	dynamic skeletonMode = Trait(skeleton, "PwPositionMode");
	Select(devil);
	CheckOrders(hold, "PwHoldPosition", devil);
	Check(world.OrderGenerator != attackMode, "Hold for a live actor clears map targeting");
	WaitFor(() => devilMode.Holding, "the live Devil executes Hold");
	Select(devil, skeleton);
	Check(!Highlighted(), "one holding unit does not highlight Hold for two live units");
	CheckOrders(hold, "PwHoldPosition", devil, skeleton);
	WaitFor(() => skeletonMode.Holding, "the live Skeleton executes Hold");
	Check(Highlighted(), "all holding units highlight Hold");

	var secondZombie = Find("demon-risezombie1");
	Select(secondZombie, devil, skeleton);
	Check(!Highlighted(), "a live unheld zombie clears the aggregate highlight");
	secondZombie.Dispose();
	world.Tick();
	Check(secondZombie.Disposed && Highlighted(), "the aggregate highlight ignores the disposed zombie");
	CheckOrders(hold, "PwHoldPosition", devil, skeleton);
	CheckOrders(guard, "PwGuardPosition", devil, skeleton);

	var newOwner = world.Players.Single(p => p.InternalName == "Elf");
	skeleton.ChangeOwner(newOwner);
	world.Tick();
	Check(skeleton.IsInWorld && !skeleton.IsDead && skeleton.Owner == newOwner && !skeletonMode.Holding,
		"the Skeleton is alive and no longer owned or holding");
	Check(Highlighted(), "the aggregate highlight ignores the transferred Skeleton");
	CheckOrders(hold, "PwHoldPosition", devil);
	CheckOrders(guard, "PwGuardPosition", devil);
	WaitFor(() => !devilMode.Holding, "the live Devil executes Guard");
	Check(!Highlighted(), "Guard clears the Hold highlight");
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
