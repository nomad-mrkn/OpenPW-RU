using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Traits.Render;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

Console.OutputEncoding = Encoding.UTF8;
var (engine, modPaths, support, log) = (args[0], args[1], args[2], args[3]);
var size = args.Length > 4 ? args[4] : "800,600";
const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
foreach (var field in new[] { "systemSupportPath", "modernUserSupportPath", "legacyUserSupportPath" })
	typeof(Platform).GetField(field, PrivateStatic).SetValue(null, support);

var tick = typeof(Game).GetMethod("LogicTick", PrivateStatic);
var draw = typeof(Game).GetMethod("RenderTick", PrivateStatic);
var orderManager = typeof(Game).GetField("OrderManager", PrivateStatic);
// Use the same assembly instances for engine-created traits and the probe's typed assertions.
var loaded = (Dictionary<string, Assembly>)typeof(ObjectCreator).GetField("ResolvedAssemblies", PrivateStatic).GetValue(null);
foreach (var assembly in new[] { typeof(ProductionQueue).Assembly, typeof(PwMana).Assembly })
{
	using var stream = File.OpenRead(assembly.Location);
	loaded.Add(CryptoUtil.SHA1Hash(stream), assembly);
}

World CurrentWorld() => ((OrderManager)orderManager.GetValue(null)).World;
typeof(Game).GetMethod("Initialize", PrivateStatic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", "Game.Platform=Null", "Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		"Graphics.Mode=Windowed", "Graphics.UIScale=1",
		$"Graphics.WindowedSize={size}",
		$"Engine.EngineDir={engine}", $"Engine.SupportDir={support}", $"Engine.ModSearchPaths={modPaths}",
		$"Engine.LogDir={log}", $"Engine.ReplayDir={log}",
	])]);

foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", "TRIBE_PRI", "MISSION_01", "STARTGAME_BUTTON" })
	Ui.Root.Get<ButtonWidget>(id).OnClick();

var mission = Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == "primitive-01");
WaitFor(() => CurrentWorld()?.Map.Uid == mission.Uid && CurrentWorld().WorldTick > 0, "Primitive Stage I loads headlessly");
var world = CurrentWorld();
var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", PrivateStatic).GetValue(null);
var hud = Ui.Root.Get<InterfaceBarWidget>("INTERFACE_BAR");
var selection = Ui.Root.Get("SELECTION_PANEL");
var commands = Ui.Root.Get("COMMAND_PANEL");
var slots = Enumerable.Range(0, 16).Select(i => commands.Get<SlotButtonWidget>($"SLOT_{i}")).ToArray();
var training = Ui.Root.Get("TRAINING_PANEL");
var group = Enumerable.Range(0, 24).Select(i => selection.Get<ButtonWidget>($"UNIT_{i}")).ToArray();
var chief = Find("primitive-chief");
var fighter = Find("primitive-powerman");
var secondFighter = world.Actors.First(a => a != fighter && a.Owner == world.LocalPlayer && a.Info.Name == fighter.Info.Name);
var builder = Find("primitive-buildman");
var house = Find("primitive-house");
var producer = Find("primitive-sanctuary");

Select();
CheckEmpty();
Check(hud.SelectionArea.Right < hud.RadarArea.Left && hud.RadarArea.Right < hud.CommandArea.Left,
	"Selection, radar and orders occupy separate columns");
Check(Ui.Root.Get("RADAR").Bounds.ToRectangle() == hud.RadarArea, "Radar uses the HUD aperture");
Check(slots.Take(8).All(s => s.Bounds.Y == slots[0].Bounds.Y) &&
	slots.Skip(8).All(s => s.Bounds.Y == slots[8].Bounds.Y) && slots[8].Bounds.Y > slots[0].Bounds.Y,
	"The 16 published command slots retain two aligned rows");
for (var i = 0; i < 8; i++)
	Check(slots[i].Bounds.X == slots[i + 8].Bounds.X && (i == 0 || slots[i - 1].RenderBounds.Right <= slots[i].RenderBounds.Left),
		"Command cells align by column and do not overlap");
Console.WriteLine("Empty HUD, fixed controls, radar aperture and 16 command bounds");

world.Selection.SetRollover([chief]);
CheckWorldCue(chief, false);
world.Selection.SetRollover([]);
Select(chief);
CheckCoreCommands();
Check(slots[5].IsVisible() && slots[5].IsDisabled(), "Chief's locked ability remains in its published slot");
CheckWorldCue(chief, true);
Badge(selection, chief.Trait<PwLevels>().Level + 1);
var health = chief.Trait<IHealth>();
var mana = chief.Trait<PwMana>();
var healthWidth = selection.Get("HEALTH_FILL").Bounds.Width;
var manaWidth = selection.Get("MANA_FILL").Bounds.Width;
CheckStats("label-stat-hp", "hp", health.HP, health.MaxHP);
CheckStats("label-stat-mana", "mana", mana.Mana, mana.Max);
Check(selection.Get("MANA_BACK").IsVisible() && manaWidth > 0, "A caster has a visible, filled mana track");
chief.InflictDamage(chief, new Damage(15));
Check(mana.Spend(mana.Mana / 2), "Spend part of the caster's mana");
TickUi();
Check(selection.Get("HEALTH_FILL").Bounds.Width < healthWidth && selection.Get("MANA_FILL").Bounds.Width < manaWidth,
	"Both resource fills update after live state changes");
CheckStats("label-stat-hp", "hp", health.HP, health.MaxHP);
CheckStats("label-stat-mana", "mana", mana.Mana, mana.Max);
Check(mana.Spend(mana.Mana), "Spend the remaining mana");
TickUi();
Check(selection.Get("MANA_BACK").IsVisible() && selection.Get("MANA_FILL").Bounds.Width == 0,
	"A caster with empty mana still has its mana track");
CheckStats("label-stat-mana", "mana", 0, mana.Max);

renderer.Viewport.Center(world.Map.CenterOfCell(new CPos(48, 48)));
var beforeCenter = renderer.Viewport.CenterLocation;
Press(selection.Get<ButtonWidget>("PORTRAIT_BUTTON"));
Check(world.Selection.Actors.Single() == chief && renderer.Viewport.CenterLocation != beforeCenter,
	"Clicking a single portrait centers the camera and preserves selection");
draw.Invoke(null, null);
Console.WriteLine("Caster portrait, center click, full/partial/empty mana, damage and world ring");

Select(fighter);
CheckCoreCommands();
Check(!selection.Get("MANA_BACK").IsVisible() && !selection.Get("MANA_FILL").IsVisible(), "Fighter has no mana track");
CheckWorldCue(fighter, true);
Game.Settings.Game.StatusBars = StatusBarsType.DamageShow;
world.Selection.SetRollover([chief]);
CheckWorldCue(chief, false);
Game.Settings.Game.StatusBars = StatusBarsType.AlwaysShow;
CheckWorldCue(chief, false);
Game.Settings.Game.StatusBars = StatusBarsType.Standard;
world.Selection.SetRollover([]);
Press(slots[0]);
Check(world.OrderGenerator.GetType().Name == "PwAttackMoveOrderGenerator", "Attack enters its published targeting mode");
Press(slots[2]);
Check(world.OrderGenerator.GetType().Name == "PatrolOrderGenerator", "Patrol enters its published targeting mode");
Press(commands.Get<ButtonWidget>("GUARD_POSITION"));
Check(world.OrderGenerator.GetType().Name != "PatrolOrderGenerator", "Guard clears pending patrol targeting");

Select(fighter, secondFighter);
CheckWorldCue(fighter, true);
CheckWorldCue(secondFighter, true);
Badge(group[0], 1);
Badge(group[1], 1);
Select(fighter, chief);
Check(group.Take(2).All(w => w.IsVisible()) && !group[2].IsVisible() && !selection.Get("PORTRAIT").IsVisible(),
	"Two portraits replace the single card");
CheckCoreCommands();
Check(!slots[5].IsVisible(), "The single-caster ability clears on group selection");
CheckWorldCue(fighter, true);
CheckWorldCue(chief, true);
var groupActors = world.Selection.Actors.ToArray();
for (var i = 0; i < groupActors.Length; i++)
{
	var actor = groupActors[i];
	Badge(group[i], actor.Trait<PwLevels>().Level + 1);
	Check(group[i].Get("HP").IsVisible() && group[i].Get("MANA_BACK").IsVisible() == (actor == chief),
		"Group tracks distinguish the caster from the fighter");
}

var fighterLevels = fighter.Trait<PwLevels>();
var levelBefore = fighterLevels.Level;
fighterLevels.GiveExperience(fighterLevels.ExperiencePerLevel);
TickUi();
Check(fighterLevels.Level == levelBefore + 1, "The fighter gained a level");
var fighterCard = group[Array.IndexOf(groupActors, fighter)];
Badge(fighterCard, fighterLevels.Level + 1);
Badge(group[Array.IndexOf(groupActors, chief)], chief.Trait<PwLevels>().Level + 1);
var badgePoint = Center(fighterCard.Get("LEVEL_BADGE").RenderBounds);
Press(fighterCard, badgePoint);
Check(world.Selection.Actors.Single() == fighter, "The group portrait remains clickable through its badge");
TickUi();
Badge(selection, fighterLevels.Level + 1);
CheckWorldCue(fighter, true);
CheckWorldCue(chief, false);
Console.WriteLine("Fighter commands, hover suppression, per-actor group badges and tracks, XP refresh and portrait narrowing");

Select(builder);
CheckCoreCommands();
Check(slots[8].IsVisible() && slots[9].IsVisible(), "Builder exposes both published build categories");
Press(slots[8]);
TickUi();
Check(slots.Skip(5).Count(s => s.IsVisible()) == 4, "Base palette has two build choices and two category controls");

Select(house);
Check(selection.Get("PORTRAIT").IsVisible() && selection.Get("HEALTH_BACK").IsVisible(), "House shows portrait and HP");
Check(!selection.Get("LEVEL_BADGE").IsVisible() && !selection.Get("MANA_BACK").IsVisible(), "House has no level or mana");
Check(!ActiveCommands(), "The sampled non-producer House has no commands");
var houseDecorations = house.Trait<PwSelectionDecorations>();
Check(((IRenderAnnotations)houseDecorations).RenderAnnotations(house, renderer).Any(r => r is SelectionBoxAnnotationRenderable),
	"The selected House retains its edge cue");
Check(!((IRender)houseDecorations).Render(house, renderer).Any(), "The House has no unit ring");

Select(producer);
Check(!selection.Get("LEVEL_BADGE").IsVisible() && !selection.Get("MANA_BACK").IsVisible(), "Sanctuary has no level or mana");
Check(slots[0].IsVisible() && !slots[0].IsDisabled() && !training.Get("ICON").IsVisible(),
	"Idle producer shows its available BuildMan command");
Press(slots[0]);
var queue = producer.TraitsImplementing<ProductionQueue>().First(q => q.Enabled);
WaitFor(() => queue.CurrentItem()?.Item == "primitive-buildman" && queue.CurrentItem().Started, "BuildMan training starts");
TickUi();
Check(training.Get("ICON").IsVisible() && training.Get("PROGRESS_BACK").IsVisible(), "Selected producer shows its active item");
var fill = training.Get("PROGRESS_FILL");
var fillBefore = fill.Bounds.Width;
WaitFor(() => { TickUi(); return fill.Bounds.Width > fillBefore; }, "Production progress advances in the selected producer card");
Select(fighter);
Check(!training.Get("ICON").IsVisible() && !fill.IsVisible(), "Leaving the producer clears its activity card");
Select(producer);
Check(training.Get("ICON").IsVisible(), "Reselecting the producer restores active production");
Select();
CheckEmpty();
draw.Invoke(null, null);
Check(!Directory.EnumerateFiles(log, "exception*.log", SearchOption.AllDirectories).Any(), "No exception logs");
Console.WriteLine("Builder category, House edge, Sanctuary commands, live training progress and selection changes");
if (args.Length > 4)
	CheckPlacement();

Console.WriteLine("OPW40_HUD_FOCUSED PASS");
Environment.Exit(0);

void CheckPlacement()
{
	var dimensions = size.Split(',').Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray();
	Check(hud.RenderBounds.Width == dimensions[0] && hud.RenderBounds.Height == dimensions[1],
		$"Requested viewport {size}, received {hud.RenderBounds}");
	var viewport = hud.RenderBounds;
	var shelf = hud.ShelfBounds;
	var raised = hud.RaisedBounds;
	Check(shelf.Left == viewport.Left && shelf.Right == viewport.Right && shelf.Bottom == viewport.Bottom,
		"The painted shelf reaches both viewport edges and the bottom");
	const double heightTolerance = 0.02;
	Check(Math.Abs((double)shelf.Height / viewport.Height - 0.17) <= heightTolerance &&
		Math.Abs((double)raised.Height / viewport.Height - 0.25) <= heightTolerance,
		$"Painted heights match stock within two percentage points at {size}: shelf {shelf.Height}, center {raised.Height}");
	Check(viewport.Contains(raised) && raised.Bottom == shelf.Bottom &&
		Math.Abs(Center(raised).X - Center(viewport).X) <= 1 &&
		raised.Contains(hud.RadarArea) && Math.Abs(Center(hud.RadarArea).X - Center(viewport).X) <= 1 &&
		hud.RadarArea.Top < shelf.Top,
		"The raised minimap is centered and extends above the side shelf");
	Select(chief);
	var portrait = selection.Get("PORTRAIT");
	Check(portrait.IsVisible() && hud.SelectionArea.Contains(portrait.RenderBounds) &&
		shelf.Contains(hud.SelectionArea) && shelf.Contains(hud.CommandArea) && shelf.Contains(hud.ControlsArea) &&
		hud.SelectionArea.Left - viewport.Left <= 16 && viewport.Right - hud.CommandArea.Right <= 16 &&
		hud.SelectionArea.Right < raised.Left && raised.Right < hud.CommandArea.Left &&
		hud.ControlsArea.Bottom < hud.CommandArea.Top,
		"The portrait is anchored at the left and commands and utility controls at the right");
	Check(slots.All(slot => hud.CommandArea.Contains(slot.RenderBounds)), "All command cells fit their well");
	Console.WriteLine($"{size}: shelf {shelf}, raised center {raised}, portrait {portrait.RenderBounds}, commands {hud.CommandArea}, radar {hud.RadarArea}");

	var minimap = Ui.Root.Get<PwMinimapWidget>("PW_MINIMAP");
	var radarBounds = minimap.EventBounds;
	Check(radarBounds.Width > 0 && radarBounds.Height > 0 && hud.RadarArea.Contains(radarBounds),
		"New radar aperture contains the live input bounds");
	var radarPoint = Center(radarBounds);
	renderer.Viewport.Center(chief.CenterPosition);
	var previousCenter = renderer.Viewport.CenterLocation;
	SendRadar(MouseInputEvent.Down, MouseButton.Left);
	Check(minimap.HasMouseFocus && renderer.Viewport.CenterLocation != previousCenter, "Left press routes to the radar and recenters");
	SendRadar(MouseInputEvent.Up, MouseButton.Left);
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", BindingFlags.Instance | BindingFlags.NonPublic)
		.GetValue(orderManager.GetValue(null));
	CheckShell(pending);
	var previousOrders = pending.Count;
	SendRadar(MouseInputEvent.Down, MouseButton.Right);
	Check(minimap.HasMouseFocus && pending.Count == previousOrders, "Right press is captured without issuing an order");
	SendRadar(MouseInputEvent.Up, MouseButton.Right);
	var issued = pending.Skip(previousOrders).ToArray();
	Check(issued.Count(order => order.OrderString == "Move" && order.Subject == chief) == 1 &&
		world.Selection.Actors.SequenceEqual([chief]), "Right release routes a move without changing selection");
	Console.WriteLine($"{size}: live left/right minimap input");

	var chatPanel = Ui.Root.Get("CHAT_PANEL");
	var chatDisplay = chatPanel.Get<TextNotificationsDisplayWidget>("CHAT_DISPLAY");
	var notices = Ui.Root.Get<TextNotificationsDisplayWidget>("TRANSIENTS_DISPLAY");
	var noticeBounds = notices.RenderBounds;
	Check(chatPanel.RenderBounds.Bottom <= raised.Top, "Chat clears the raised minimap shelf");
	Check(hud.RenderBounds.Contains(noticeBounds) && noticeBounds.Bottom < chatPanel.RenderBounds.Top &&
		noticeBounds.Top > hud.RenderBounds.Height / 3 && noticeBounds.Left >= hud.RenderBounds.Width / 3 - 1 &&
		noticeBounds.Left < hud.RenderBounds.Width / 2 && notices.DisplayDurationMs == 4000 && notices.LogLength == 5,
		"Action notices have a dedicated playfield anchor clear of chat, with the original lifetime and stack");
	const string ChatLine = "HUD placement chat probe";
	TextNotificationsManager.AddChatLine(-1, "Probe", ChatLine);
	Check(HasLine(chatDisplay, ChatLine), "A chat line still routes to chat");
	var attacker = world.Players.First(player => world.LocalPlayer.RelationshipWith(player) == PlayerRelationship.Enemy).PlayerActor;
	chief.InflictDamage(attacker, new Damage(1));
	CheckNotice(FluentProvider.GetMessage("notification-under-attack"));
	var builderName = FluentProvider.GetMessage(builder.Info.TraitInfo<TooltipInfo>().Name);
	var completion = FluentProvider.GetMessage("notification-training-completed", "name", builderName);
	var ticksToComplete = queue.CurrentItem().RemainingTime + 100;
	for (var ticks = 0; ticks < ticksToComplete && !HasLine(notices, completion); ticks++)
		world.Tick();
	CheckNotice(completion);
	Check(HasLine(chatDisplay, ChatLine) && !HasLine(notices, ChatLine), "Chat remains separate while both notice kinds are exercised");
	Console.WriteLine($"{size}: attack and training feedback at {noticeBounds}, independently of chat at {chatPanel.RenderBounds}");

	void CheckShell(List<Order> orders)
	{
		var bounds = hud.RenderBounds;
		var shelfTop = shelf.Top;
		var height = bounds.Bottom - shelfTop;
		var ordersBefore = orders.Count;
		foreach (var x in new[] { bounds.Left, bounds.Right - 1 })
		{
			var top = new int2(x, shelfTop);
			var bottom = new int2(x, bounds.Bottom - 1);
			Check(hud.EventBoundsContains(top) && hud.EventBoundsContains(bottom),
				$"HUD shell covers the top and bottom of the edge at x={x}");
			foreach (var (button, point) in new[] { (MouseButton.Left, top), (MouseButton.Right, bottom) })
			{
				foreach (var evt in new[] { MouseInputEvent.Down, MouseInputEvent.Up })
				{
					var input = new MouseInput(evt, button, point, int2.Zero, Modifiers.None, 1);
					Check(Sync.RunUnsynced(world, () => Ui.HandleInput(input)), $"HUD edge handles {button} {evt} at {point}");
				}
			}
		}

		Check(!hud.EventBoundsContains(new int2(bounds.Left, shelfTop - 1)) &&
			!hud.EventBoundsContains(new int2(bounds.Right - 1, shelfTop - 1)) &&
			!hud.EventBoundsContains(new int2(bounds.Left - 1, shelfTop)) &&
			!hud.EventBoundsContains(new int2(bounds.Right, shelfTop)) &&
			!hud.EventBoundsContains(new int2(bounds.Left, bounds.Bottom)),
			"HUD hit bounds stop at the shell perimeter");
		Check(hud.EventBoundsContains(new int2(raised.Left, raised.Top)) &&
			!hud.EventBoundsContains(new int2(raised.Left - 1, raised.Top)) &&
			!hud.EventBoundsContains(new int2(raised.Right, raised.Top)) &&
			!hud.EventBoundsContains(new int2(raised.Left, raised.Top - 1)),
			"HUD hit bounds follow the raised center above the shelf");
		Check(orders.Count == ordersBefore && world.Selection.Actors.SequenceEqual([chief]),
			"Shell edges preserve selection and send no world orders");
		Console.WriteLine($"{size}: full-width shell ({bounds.Left},{shelfTop},{bounds.Width},{height}) captures both edges");
	}

	void SendRadar(MouseInputEvent evt, MouseButton button)
	{
		var input = new MouseInput(evt, button, radarPoint, int2.Zero, Modifiers.None, 1);
		Check(Sync.RunUnsynced(world, () => Ui.HandleInput(input)), $"Live radar handles {button} {evt}");
	}

	void CheckNotice(string text)
	{
		var label = notices.Children.Select(line => line.Get<LabelWidget>("TEXT")).SingleOrDefault(label => label.GetText() == text);
		Check(label != null && label.IsVisible() && noticeBounds.Contains(label.RenderBounds) &&
			!HasLine(chatDisplay, text) && notices.RenderBounds == noticeBounds, $"Feedback displays only at the notice anchor: {text}");
	}
}

static bool HasLine(Widget display, string text) => display.Children.Any(line => line.Get<LabelWidget>("TEXT").GetText() == text);

Actor Find(string type) => world.Actors.First(a => a.Owner == world.LocalPlayer && a.Info.Name == type);

bool ActiveCommands() => slots.Any(s => s.IsVisible()) || commands.Get("UNIT_POSITION_COMMANDS").IsVisible();

void CheckEmpty()
{
	Check(!selection.Get("PORTRAIT").IsVisible() && !selection.Get("LEVEL_BADGE").IsVisible() &&
		!selection.Get("HEALTH_BACK").IsVisible() && !selection.Get("MANA_BACK").IsVisible() &&
		group.All(w => !w.IsVisible()) && !ActiveCommands() && !training.Get("ICON").IsVisible(), "Empty selection clears HUD data");
	Check(new[] { "OPTIONS_BUTTON", "ALLIES_BUTTON", "MSG_BUTTON" }.All(id => Ui.Root.Get(id).IsVisible()),
		"Fixed controls remain visible with an empty selection");
}

void CheckCoreCommands()
{
	foreach (var (index, key) in new[] { (0, "label-attack"), (1, "label-hunt-off"), (2, "label-patrol") })
		Check(slots[index].IsVisible() && !slots[index].IsDisabled() &&
			slots[index].GetTooltipText().StartsWith(FluentProvider.GetMessage(key), StringComparison.Ordinal),
			$"Slot {index} exposes {key}");

	foreach (var id in new[] { "GUARD_POSITION", "HOLD_POSITION" })
	{
		var button = commands.Get<ButtonWidget>(id);
		Check(button.Parent.IsVisible() && button.IsVisible() && !button.IsDisabled(), $"{id} is available");
	}
}

void CheckStats(string fluentKey, string valueKey, int value, int max)
{
	var expected = FluentProvider.GetMessage(fluentKey, valueKey, value, "max", max);
	Check(selection.Children.OfType<LabelWithTooltipWidget>().Any(w => w.IsVisible() && w.GetText() == expected),
		$"Selected resource caption shows {expected}");
}

void CheckWorldCue(Actor actor, bool selected)
{
	var trait = actor.Trait<PwSelectionDecorations>();
	var annotations = ((IRenderAnnotations)trait).RenderAnnotations(actor, renderer).ToArray();
	Check(((IRender)trait).Render(actor, renderer).Any(r => r.GetType().Name == "UnitSelectionCue") == selected &&
		annotations.Any(r => r.GetType().Name == "UnitSelectionCue") == selected &&
		!annotations.Any(r => r is SelectionBoxAnnotationRenderable), $"{actor.Info.Name} has only the expected unit cues");
}

static void Badge(Widget parent, int level)
{
	var badge = parent.Get("LEVEL_BADGE");
	Check(badge.IsVisible() && badge.Get<LabelWidget>("VALUE").GetText() == level.ToString(CultureInfo.InvariantCulture),
		$"{parent.Id} shows portrait level {level}");
}

void Select(params Actor[] actors)
{
	world.Selection.Combine(world, actors, false, false);
	TickUi();
}

void TickUi() => Sync.RunUnsynced(world, Ui.Tick);

void Press(ButtonWidget button, int2? position = null)
{
	Check(button.IsVisible() && !button.IsDisabled(), $"{button.Id} visible and enabled");
	var input = new DefaultInputHandler(world);
	var point = position ?? Center(button.RenderBounds);
	input.OnMouseInput(new MouseInput(MouseInputEvent.Down, MouseButton.Left, point, default, Modifiers.None, 1));
	Check(button.HasMouseFocus, $"{button.Id} receives input at {point}");
	input.OnMouseInput(new MouseInput(MouseInputEvent.Up, MouseButton.Left, point, default, Modifiers.None, 1));
}

static int2 Center(Rectangle bounds) => new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);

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

static void Check(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}
