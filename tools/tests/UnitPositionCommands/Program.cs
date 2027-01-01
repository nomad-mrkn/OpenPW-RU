using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using OpenRA;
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
typeof(Game).GetMethod("Initialize", PrivateStatic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", "Game.Platform=Null", "Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		$"Engine.EngineDir={engine}", $"Engine.SupportDir={support}", $"Engine.ModSearchPaths={modSearchPaths}",
		$"Engine.LogDir={log}", $"Engine.ReplayDir={log}",
	])]);


foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", selectionLifetime ? "TRIBE_DEMON" : "TRIBE_PRI", "STARTGAME_BUTTON" })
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
if (args.Skip(4).Contains("--spell-hotkeys", StringComparer.Ordinal))
{
	CheckSpellHotkeys();
	Finish();
	Console.WriteLine("OPW59_SPELL_HOTKEYS PASS");
	Environment.Exit(0);
}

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
	&& !panel.Get("SLOT_5").IsVisible(), "single fighter shows Attack, Hunt, Patrol, Guard and Hold without Share meat");
Check(panel.Get("SLOT_2").RenderBounds.Right <= guard.RenderBounds.Left && guard.RenderBounds.Right <= hold.RenderBounds.Left
	&& guard.RenderBounds.Top == hold.RenderBounds.Top, "Guard and Hold follow Patrol in screen order");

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
Press(panel.Get("SLOT_0"));
Check(world.OrderGenerator.GetType().Name == "PwAttackMoveOrderGenerator", "Attack awaits a target during movement");
Press(hold);
Check(world.OrderGenerator.GetType().Name == "PwUnitOrderGenerator", "Hold clears pending Attack targeting");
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
WaitFor(() => hunter.Hunting && !Holding(fighter), "Hunt remains armed and releases Hold");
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
CheckWorkerSpacing();

Game.Disconnect();
Ui.ResetAll();
Game.LoadShellMap();
foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", "TRIBE_DEMON", "STARTGAME_BUTTON" })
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

void CheckSpellHotkeys()
{
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", BindingFlags.Instance | BindingFlags.NonPublic)
		.GetValue(orderManager.GetValue(null));
	var location = Find("primitive-powerman").Location;
	bool PressKey(Keycode key) => Sync.RunUnsynced(world, () =>
	{
		var handled = Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = key });
		Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Up, Key = key });
		return handled;
	});

	foreach (var (type, key, spell) in new[]
	{
		("elf-blueelf", Keycode.D, "drop-stone"),
		("elf-whiteelf", Keycode.S, "shield"),
		("elf-redelf", Keycode.B, "thunder-bolt"),
		("elf-ranger", Keycode.T, "teleport"),
		("elf-unicorn", Keycode.C, "cure"),
		("demon-warlock", Keycode.Q, "quake"),
		("demon-warlock", Keycode.X, "noxious-gas"),
		("demon-warlock", Keycode.U, "suicide"),
		("demon-devil", Keycode.R, "rise-death")
	})
	{
		var caster = world.CreateActor(type, [new OwnerInit(world.LocalPlayer), new LocationInit(location)]);
		if (spell == "drop-stone")
		{
			Select(caster);
			var before = pending.Count;
			Check(PressKey(key) && pending.Count == before + 1 && pending[before].Subject == caster &&
				pending[before].OrderString == "PwGuard", "D guards a Blue Elf before learning Drop stone");
		}

		if (spell is "shield" or "thunder-bolt" or "quake" or "drop-stone")
		{
			dynamic levels = Trait(caster, "PwLevels");
			levels.GiveExperience(levels.ExperiencePerLevel);
		}

		if (type.StartsWith("elf-", StringComparison.Ordinal))
		{
			dynamic mana = Trait(caster, "PwMana");
			mana.Give(mana.Max);
		}

		Select(caster);
		var start = pending.Count;
		Check(PressKey(key), $"{type} handles {key} for {spell}");
		Check(world.Selection.Actors.SequenceEqual([caster]), $"{key} preserves the caster selection");
		if (spell == "suicide")
			Check(pending.Count == start + 1 && pending[start].Subject == caster &&
				pending[start].OrderString == "PwSpell" && pending[start].TargetString == spell, $"{key} orders {spell}");
		else
		{
			var generator = world.OrderGenerator;
			const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
			Check(pending.Count == start && generator.GetType().Name == "AbilityOrderGenerator" &&
				(Actor)generator.GetType().GetField("caster", Fields).GetValue(generator) == caster &&
				(string)generator.GetType().GetField("targetString", Fields).GetValue(generator) == spell,
				$"{key} targets {spell} on {type} without issuing other orders");
			Sync.RunUnsynced(world, () => world.CancelInputMode());
		}

		if (spell == "drop-stone")
		{
			Check(PressKey(Keycode.G) && pending.Count == start + 1 && pending[start].Subject == caster &&
				pending[start].OrderString == "PwGuard", "G still guards a Blue Elf with Drop stone");
			dynamic mana = Trait(caster, "PwMana");
			mana.Spend(mana.Mana);
			Select(caster);
			PressKey(key);
			Check(pending.Count == start + 1 && world.OrderGenerator.GetType().Name != "AbilityOrderGenerator",
				"Insufficient mana does not turn D into Guard");
		}

		if (spell == "cure")
		{
			// Input events can arrive between a selection or mode change and the next Ui.Tick.
			Action toggleCure = ((dynamic)Ui.Root.Get("HEAL_BUTTON")).OnRightClick;
			start = pending.Count;
			world.Selection.Combine(world, [Find("primitive-powerman")], false, false);
			PressKey(key);
			var stale = world.OrderGenerator.GetType().Name == "AbilityOrderGenerator";
			Sync.RunUnsynced(world, toggleCure);
			var staleToggle = pending.Count != start;
			Sync.RunUnsynced(world, () => world.CancelInputMode());
			Select(caster);
			Press(panel.Get("SLOT_0"));
			var patrol = world.OrderGenerator;
			Check(patrol.GetType().Name == "PatrolOrderGenerator", "Unicorn starts Patrol targeting");
			PressKey(key);
			Check(!stale && !staleToggle && world.OrderGenerator == patrol,
				$"Cure before Ui.Tick: stale={stale}, stale toggle={staleToggle}, replaced Patrol={world.OrderGenerator != patrol}");
			Sync.RunUnsynced(world, () => world.CancelInputMode());
			Sync.RunUnsynced(world, toggleCure);
			Check(pending.Count == start + 1 && pending[start].Subject == caster &&
				pending[start].OrderString == "PwSpellAutoCast" && pending[start].ExtraData == 0, "Right-click disables automatic Cure");
		}

		Select();
		start = pending.Count;
		PressKey(key);
		Check(world.OrderGenerator.GetType().Name != "AbilityOrderGenerator" &&
			!pending.Skip(start).Any(o => o.OrderString == "PwSpell"), $"{key} releases {spell} after deselection");
		Console.WriteLine($"{type} {key} {spell} PASS");
	}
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

void CheckWorkerSpacing()
{
	var pair = world.Actors.Where(a => a.Owner == world.LocalPlayer && a.Info.Name == "primitive-buildman" && a != worker)
		.OrderBy(a => a.ActorID).Take(2).ToArray();
	var left = pair[0];
	var right = pair[1];
	dynamic lm = Trait(left, "Mobile");
	dynamic rm = Trait(right, "Mobile");
	var west = new CVec(-1, 0);
	bool Free(CPos cell) => world.Map.Contains(cell) && left.Owner.Shroud.IsExplored(cell) &&
		!world.ActorMap.AnyActorsAt(cell) && lm.CanStayInCell(cell) && lm.CanEnterCell(cell);
	var cells = world.Map.FindTilesInCircle(worker.Location, 10).Where(Free).ToArray();
	var blocked = cells.First(c => world.Map.Contains(c + west) && !lm.CanEnterCell(c + west));
	var clear = cells.First(c => Free(c + west) && Free(c - west));

	void Arrange(CPos cell)
	{
		lm.SetPosition(left, cell, SubCell.First);
		rm.SetPosition(right, cell, world.Map.Grid.DefaultSubCell);
	}

	void OrderPair(CPos cell, bool stop = false, bool queue = false)
	{
		var until = world.WorldTick + 25;
		world.IssueOrder(new Order("Move", left, Target.FromCell(world, cell, SubCell.First), false, [right]));
		if (stop)
			world.IssueOrder(new Order("Stop", left, false));
		if (queue)
			world.IssueOrder(new Order("Move", left, Target.FromCell(world, cell - west), true));
		world.IssueOrder(new Order("Move", right, Target.FromCell(world, cell), false, [left]));
		WaitFor(() => world.WorldTick >= until && left.IsIdle && right.IsIdle, "Worker orders completed");
	}

	Arrange(blocked);
	OrderPair(blocked);
	Check(left.Location == blocked && right.Location == blocked, "Workers stay out of a blocked neighbour");
	Arrange(clear);
	OrderPair(clear, stop: true);
	Check(left.Location == clear && right.Location == clear, "A stopped partner cannot be displaced");
	OrderPair(clear, queue: true);
	Check(left.Location == clear - west && right.Location == clear, "A queued move takes priority over spacing");
	Arrange(clear);
	OrderPair(clear);
	Check(left.Location == clear + west && right.Location == clear, "Overlapping partners separate on clear terrain");
	var center = world.Map.Grid.DefaultSubCell;
	var topRight = (SubCell)2;
	foreach (var (a, b) in new[] { (center, topRight), (topRight, center) })
	{
		lm.SetPosition(left, clear, a);
		rm.SetPosition(right, clear, b);
		OrderPair(clear);
		Check(left.Location == clear + west && right.Location == clear, "Partners separate when one arrives during local movement");
	}

	Console.WriteLine("Worker settlement, blocked cell, Stop and queued movement verified");
}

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
