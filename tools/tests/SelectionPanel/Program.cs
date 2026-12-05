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
const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
foreach (var field in new[] { "systemSupportPath", "modernUserSupportPath", "legacyUserSupportPath" })
	typeof(Platform).GetField(field, PrivateStatic).SetValue(null, support);
var tick = typeof(Game).GetMethod("LogicTick", PrivateStatic);
var orderManager = typeof(Game).GetField("OrderManager", PrivateStatic);
OrderManager Manager() => (OrderManager)orderManager.GetValue(null);
typeof(Game).GetMethod("Initialize", PrivateStatic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", "Game.Platform=Null", "Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		$"Engine.EngineDir={engine}", $"Engine.SupportDir={support}", $"Engine.ModSearchPaths={modSearchPaths}",
		$"Engine.LogDir={log}", $"Engine.ReplayDir={log}",
	])]);

World world = null;
Widget commands = null;
Widget selection = null;
Widget[] cells = null;
Widget guard = null;
Widget hold = null;
const string Attack = "Атаковать";
const string Hunt = "Охота (выкл.)";
const string Patrol = "Патрулировать";
const string Guard = "Охранять";
const string Hold = "Удерживать позицию";
const string Disguise = "Маскировка динозавров";

try
{
	RunChecks();
	Console.WriteLine("OPW36_SELECTION_PANEL_FOCUSED PASS");
	Environment.Exit(0);
}
catch (Exception error)
{
	Console.Error.WriteLine(error);
	Environment.Exit(1);
}

void RunChecks()
{
	StartMission("primitive", "PRI");
	var chief = Find("primitive-chief");
	Select(chief);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, "Радиоактивное заражение");
	Check(!Enabled(5), "Fall out is visible but locked before research");
	var health = chief.Trait<IHealth>();
	var healthFill = selection.Get("HEALTH_FILL");
	var fullBar = healthFill.Bounds.Width;
	var initialHp = health.HP;
	CheckStat("Здоровье", "label-stat-hp", "hp", initialHp, health.MaxHP);
	chief.InflictDamage(chief, new Damage(15));
	UpdatePanel();
	Check(health.HP < initialHp && healthFill.Bounds.Width < fullBar, "The selected Chief's health bar shrinks on damage");
	CheckStat("Здоровье", "label-stat-hp", "hp", health.HP, health.MaxHP);

	dynamic mana = Trait(chief, "PwMana");
	int capacity = mana.Max;
	int previousMana = mana.Mana;
	CheckStat("Мана", "label-stat-mana", "mana", previousMana, capacity);
	Check(mana.Spend(previousMana), "The Chief spends mana through PwMana");
	UpdatePanel();
	CheckStat("Мана", "label-stat-mana", "mana", 0, capacity);
	Console.WriteLine("Primitive health damage and mana spending refreshed the selected actor");

	Select(Find("primitive-powerman"));
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold);
	CheckNoMana();
	Press(cells[0]);
	Check(world.OrderGenerator.GetType().Name == "PwAttackMoveOrderGenerator", "Attack still targets the map");
	Press(cells[2]);
	Check(world.OrderGenerator.GetType().Name == "PatrolOrderGenerator", "Patrol still targets the map");
	Press(guard);
	Check(world.OrderGenerator.GetType().Name != "PatrolOrderGenerator", "Guard clears pending map targeting");

	var builder = Find("primitive-buildman");
	Select(builder);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, null, null, null, "Базовые здания", "Военные здания");
	CheckNoMana();
	Press(cells[8]);
	UpdatePanel();
	Check(OccupiedBuildChoices() == 2, "Base buildings opens the economy choices");
	var availableBuild = cells.Skip(5).FirstOrDefault(w => w.IsVisible() && w != cells[8] && w != cells[9]
		&& !((dynamic)w).IsDisabled());
	Check(availableBuild != null, "An available economy building remains buildable");
	Press(availableBuild);
	Check(world.OrderGenerator.GetType().Name == "BuildAtCellOrderGenerator", "The chosen building enters placement mode");
	Press(cells[9]);
	UpdatePanel();
	Check(OccupiedBuildChoices() == 8, "War buildings exposes every remaining BuildMan choice");
	Press(cells[9]);
	UpdatePanel();
	Check(OccupiedBuildChoices() == 0, "The open category toggles closed");
	Select(Find("primitive-sanctuary"));
	Check(cells.Any(w => w.IsVisible()) && !guard.Parent.IsVisible(), "Buildings retain the production palette");

	StartMission("elf", "ELF");
	var white = Find("elf-whiteelf");
	Select(white);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, "Щит", "Массовый щит");
	Check(!Enabled(5) && !Enabled(6), "Both WhiteElf spells are visible while level-locked");
	CheckStat("Мана", "label-stat-mana", "mana", 100, 100);
	dynamic levels = Trait(white, "PwLevels");
	levels.GiveExperience((int)levels.ExperiencePerLevel);
	UpdatePanel();
	Check(Enabled(5) && !Enabled(6), "Internal level 1 unlocks Shield first");
	levels.GiveExperience(2 * (int)levels.ExperiencePerLevel);
	UpdatePanel();
	Check(Enabled(5) && Enabled(6), "Internal level 3 unlocks Mass temper");
	Press(cells[5]);
	Check(world.OrderGenerator.GetType().Name == "AbilityOrderGenerator", "Shield retains unit targeting");
	Sync.RunUnsynced(world, world.CancelInputMode);

	var red = Find("elf-redelf");
	Select(red);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, "Молния");
	Check(!Enabled(5), "Thunder bolt is visible while level-locked");
	levels = Trait(red, "PwLevels");
	levels.GiveExperience((int)levels.ExperiencePerLevel);
	UpdatePanel();
	Check(Enabled(5), "Internal level 1 unlocks Thunder bolt");

	// Use the live PwMana trait with a zero-capacity rule value. Restore the shared actor info immediately.
	var redMana = Trait(red, "PwMana");
	var manaInfo = redMana.GetType().GetField("info", PrivateInstance).GetValue(redMana);
	var maxField = manaInfo.GetType().GetField("Max");
	var configuredMax = (int)maxField.GetValue(manaInfo);
	try
	{
		maxField.SetValue(manaInfo, 0);
		Check(((dynamic)redMana).Max == 0, "The test actor has a mana trait with zero capacity");
		UpdatePanel();
		CheckNoMana();
	}
	finally
	{
		maxField.SetValue(manaInfo, configuredMax);
	}

	StartMission("tyrano", "TYR");
	Select(Find("tyrano-masos"));
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold);
	CheckNoMana();
	Select(Find("tyrano-velocis"));
	CheckGrid(Attack, Hunt, Patrol, null, null, Disguise);
	CheckNoMana();
	Select(Find("tyrano-dilophos"));
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, Disguise);
	Check(!Enabled(5), "Disguise is visible but locked before research");
	CheckNoMana();

	StartMission("demon", "DEMON");
	Select(Find("demon-skeleton"));
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold);
	CheckStat("Очки убийств", "label-stat-kp", "hp", world.Selection.Actors.Single().Trait<IHealth>().HP,
		world.Selection.Actors.Single().Trait<IHealth>().MaxHP);
	CheckNoMana();
	var zombie = Find("demon-risezombie1");
	Select(zombie);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold);
	CheckNoMana();
	Press(hold);
	dynamic position = Trait(zombie, "PwPositionMode");
	WaitFor(() => position.Holding, "Hold executes through the position control in its new cell");
	Check(((dynamic)hold).IsHighlighted(), "Hold shows the active position mode");
	Press(cells[0]);
	var targeting = world.OrderGenerator;
	zombie.Dispose();
	world.Tick();
	Check(zombie.Disposed && !((dynamic)hold).IsHighlighted(), "Hold ignores a disposed actor before the next panel tick");
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", PrivateInstance).GetValue(Manager());
	var orderCount = pending.Count;
	Press(guard);
	Press(hold);
	Check(pending.Count == orderCount && world.OrderGenerator == targeting, "Stale Guard and Hold keep pending targeting and submit no order");
	Select();
	CheckGrid();
	CheckNoMana();
	Check(!selection.Get("HEALTH_FILL").IsVisible(), "Empty selection hides the health bar");

	Game.Disconnect();
	Log.Dispose();
	Check(!Directory.EnumerateFiles(log, "exception*.log", SearchOption.AllDirectories).Any(), "No exception logs");
}

void StartMission(string mission, string tribe)
{
	if (world != null)
	{
		Game.Disconnect();
		Ui.ResetAll();
		Game.LoadShellMap();
	}

	foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", $"TRIBE_{tribe}", "MISSION_01", "STARTGAME_BUTTON" })
	{
		dynamic button = Ui.Root.Get(id);
		Check(button.IsVisible() && !button.IsDisabled(), $"{id} is available");
		button.OnClick();
	}

	var map = Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == $"{mission}-01");
	WaitFor(() => Manager().World?.Map.Uid == map.Uid && Manager().World.WorldTick > 0, $"{mission} mission starts");
	world = Manager().World;
	commands = Ui.Root.Get("COMMAND_PANEL");
	selection = Ui.Root.Get("SELECTION_PANEL");
	cells = Enumerable.Range(0, 16).Select(i => commands.Get($"SLOT_{i}")).ToArray();
	guard = commands.Get("GUARD_POSITION");
	hold = commands.Get("HOLD_POSITION");
}

void CheckGrid(params string[] labels)
{
	Check(cells.Take(8).All(w => w.RenderBounds.Top == cells[0].RenderBounds.Top)
		&& cells.Skip(8).All(w => w.RenderBounds.Top == cells[8].RenderBounds.Top)
		&& cells[8].RenderBounds.Top > cells[0].RenderBounds.Top, "The command grid has two rows of eight");
	for (var i = 0; i < 8; i++)
	{
		Check(cells[i].RenderBounds.Left == cells[i + 8].RenderBounds.Left
			&& (i == 0 || cells[i].RenderBounds.Left >= cells[i - 1].RenderBounds.Right), $"Column {i + 1} aligns without overlap");
	}

	foreach (var (position, cell) in new[] { (guard, cells[3]), (hold, cells[4]) })
	{
		if (PositionVisible(position))
			Check(position.RenderBounds == cell.RenderBounds && !cell.IsVisible(), $"{position.Id} occupies its grid cell");
	}

	for (var index = 0; index < cells.Length; index++)
	{
		var control = index == 3 && PositionVisible(guard) ? guard : index == 4 && PositionVisible(hold) ? hold : cells[index];
		var expected = labels.ElementAtOrDefault(index);
		var actual = control.IsVisible() ? (string)((dynamic)control).GetTooltipText() : null;
		Check(expected == null ? actual == null : actual?.StartsWith(expected, StringComparison.Ordinal) == true,
			$"{world.LocalPlayer.Faction.InternalName}, slot {index + 1}: expected {expected ?? "<empty>"}, found {actual ?? "<empty>"}");
	}

	Console.WriteLine($"{world.LocalPlayer.Faction.InternalName}: {world.Selection.Actors.SingleOrDefault()?.Info.Name ?? "empty"} grid verified");
}

Actor Find(string type) => world.Actors.First(a => a.Owner == world.LocalPlayer && a.Info.Name == type);
static object Trait(Actor actor, string type) => actor.TraitsImplementing<object>().Single(t => t.GetType().Name == type);
static bool PositionVisible(Widget widget) => widget.Parent.IsVisible() && widget.IsVisible();
bool Enabled(int index) => cells[index].IsVisible() && !((dynamic)cells[index]).IsDisabled();
int OccupiedBuildChoices() => cells.Skip(5).Count(w => w.IsVisible()) - 2;
string[] Stats() => selection.Children.Where(w => w.Id.StartsWith("LINE_", StringComparison.Ordinal) && w.IsVisible())
	.Select(w => (string)((dynamic)w).GetText()).ToArray();
void CheckNoMana() => Check(!Stats().Any(s => s.StartsWith("Мана", StringComparison.Ordinal)), "Mana caption is hidden");
void CheckStat(string caption, string key, string amountName, int amount, int max)
{
	var expected = FluentProvider.GetMessage(key, amountName, amount, "max", max);
	Check(expected.StartsWith(caption, StringComparison.Ordinal) && Stats().Contains(expected),
		$"Expected {expected} in {string.Join(", ", Stats())}");
}

void Select(params Actor[] actors)
{
	world.Selection.Combine(world, actors, false, false);
	UpdatePanel();
}

void UpdatePanel() => Sync.RunUnsynced(world, Ui.Tick);

void Press(Widget button)
{
	Check(button.IsVisible() && !((dynamic)button).IsDisabled(), $"{button.Id} visible and enabled");
	var input = new DefaultInputHandler(world);
	var bounds = button.RenderBounds;
	var point = new int2(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
	input.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.None, point, default, Modifiers.None, 0));
	input.OnMouseInput(new MouseInput(MouseInputEvent.Down, MouseButton.Left, point, default, Modifiers.None, 1));
	Check(button.HasMouseFocus, $"{button.Id} receives input at {point}");
	input.OnMouseInput(new MouseInput(MouseInputEvent.Up, MouseButton.Left, point, default, Modifiers.None, 1));
}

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

static void Check(bool success, string condition)
{
	if (!success)
		throw new InvalidOperationException(condition);
}
