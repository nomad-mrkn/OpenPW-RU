using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using OpenRA;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

var (engine, support, log) = (args[0], args[1], args[2]);
const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
foreach (var field in new[] { "systemSupportPath", "modernUserSupportPath", "legacyUserSupportPath" })
	typeof(Platform).GetField(field, PrivateStatic).SetValue(null, support);

// Share the same assembly instances as the actors and widgets loaded by OpenRA.
var assemblies = (Dictionary<string, Assembly>)typeof(ObjectCreator).GetField("ResolvedAssemblies", PrivateStatic).GetValue(null);
foreach (var assembly in new[] { typeof(ButtonWidget).Assembly, typeof(PwHunter).Assembly })
{
	using var stream = File.OpenRead(assembly.Location);
	assemblies.Add(CryptoUtil.SHA1Hash(stream), assembly);
}

var tick = typeof(Game).GetMethod("LogicTick", PrivateStatic);
var orderManager = typeof(Game).GetField("OrderManager", PrivateStatic);
World CurrentWorld() => ((OrderManager)orderManager.GetValue(null)).World;
typeof(Game).GetMethod("Initialize", PrivateStatic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", "Game.Platform=Null", "Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		$"Engine.EngineDir={engine}", $"Engine.SupportDir={support}",
		$"Engine.ModSearchPaths={Path.Combine(engine, "mods")}", $"Engine.LogDir={log}", $"Engine.ReplayDir={log}",
	])]);

foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", "TRIBE_PRI", "MISSION_01", "STARTGAME_BUTTON" })
	Ui.Root.Get<ButtonWidget>(id).OnClick();

var map = Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == "primitive-01");
WaitFor(() => CurrentWorld()?.Map.Uid == map.Uid && CurrentWorld().WorldTick > 0, "Primitive mission started");
var world = CurrentWorld();
Actor Find(string type) => world.Actors.First(a => a.Owner == world.LocalPlayer && a.Info.Name == type);
var chief = Find("primitive-chief");
var fighter = Find("primitive-powerman");
var chiefHunter = chief.Trait<PwHunter>();
var fighterHunter = fighter.Trait<PwHunter>();
var panel = Ui.Root.Get("COMMAND_PANEL");
var hunt = panel.Get<ButtonWidget>("SLOT_1");
var attack = panel.Get<ButtonWidget>("SLOT_0");

Select(chief, fighter);
Check(!chiefHunter.Hunting && !fighterHunter.Hunting && !hunt.IsHighlighted(), "Hunt starts unarmed");
Press(hunt);
WaitFor(() => chiefHunter.Hunting && fighterHunter.Hunting, "first Hunt click arms both hunters");
Check(hunt.IsHighlighted(), "first Hunt click highlights the button");
Console.WriteLine("First Hunt click arms both hunters");

Press(hunt);
var afterRepeat = world.WorldTick + 12;
WaitFor(() => world.WorldTick >= afterRepeat, "process repeated Hunt click");
Check(chiefHunter.Hunting && fighterHunter.Hunting && hunt.IsHighlighted(), "repeated Hunt click leaves both hunters armed and highlighted");

Select(fighter);
Press(attack);
Check(world.OrderGenerator is PwAttackMoveOrderGenerator && fighterHunter.Hunting, "entering Attack targeting retains Hunt");
var destination = fighter.Location + new CVec(1, 0);
var confirm = new MouseInput(MouseInputEvent.Down, MouseButton.Left, default, default, Modifiers.None, 1);
var groundOrder = Sync.RunUnsynced(world, () => world.OrderGenerator.Order(world, destination, default, confirm).Single());
Check(groundOrder.OrderString == "AttackMove" && groundOrder.GroupedActors.SequenceEqual([fighter]), "ground targeting produces Attack Move for the selected hunter");
world.IssueOrder(groundOrder);
WaitFor(() => !fighterHunter.Hunting, "confirmed Attack Move cancels Hunt");
Check(chiefHunter.Hunting && !hunt.IsHighlighted(), "Attack Move clears the ordered hunter and its highlight only");

Select(chief, fighter);
Press(hunt);
WaitFor(() => fighterHunter.Hunting, "Hunt rearms the hunter after Attack Move");
Check(chiefHunter.Hunting && hunt.IsHighlighted(), "Hunt keeps the already armed hunter armed");

var enemy = world.Players.Single(p => p.InternalName == "Demon");
var mobile = fighter.Trait<Mobile>();
var enemyCell = new[] { new CVec(-4, 0), new CVec(0, -4), new CVec(4, 0), new CVec(0, 4) }
	.Select(offset => fighter.Location + offset).First(cell => world.Map.Contains(cell) && mobile.CanEnterCell(cell));
Actor target = null;
world.AddFrameEndTask(w => target = w.CreateActor("demon-risezombie1", [new OwnerInit(enemy), new LocationInit(enemyCell)]));
WaitFor(() => target?.IsInWorld == true, "hostile Attack target is live");
world.IssueOrder(new Order("Attack", fighter, Target.FromActor(target), false));
WaitFor(() => !fighterHunter.Hunting, "explicit Attack cancels Hunt");
Press(hunt);
WaitFor(() => fighterHunter.Hunting, "Hunt rearms the hunter after Attack");
Check(chiefHunter.Hunting && hunt.IsHighlighted(), "Hunt highlights the rearmed selection");

Game.Disconnect();
Log.Dispose();
Check(!Directory.EnumerateFiles(log, "exception*.log").Any(), "no exception logs");
Console.WriteLine("OPW41_HUNT_REPEAT_FOCUSED PASS");

void Select(params Actor[] actors)
{
	world.Selection.Combine(world, actors, false, false);
	Sync.RunUnsynced(world, Ui.Tick);
}

void Press(ButtonWidget button)
{
	Check(button.IsVisible() && !button.IsDisabled(), $"{button.Id} is visible and enabled");
	var bounds = button.RenderBounds;
	var point = new int2(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
	var input = new DefaultInputHandler(world);
	input.OnMouseInput(new MouseInput(MouseInputEvent.Down, MouseButton.Left, point, default, Modifiers.None, 1));
	Check(button.HasMouseFocus, $"{button.Id} receives the mouse press");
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
