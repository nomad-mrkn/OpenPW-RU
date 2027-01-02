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
using OpenRA.Mods.Pw;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Traits.Render;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Mods.Pw.Widgets.Logic;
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

foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", "TRIBE_PRI", "STARTGAME_BUTTON" })
	Ui.Root.Get<ButtonWidget>(id).OnClick();

var mission = Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == "primitive-01");
// Cold map loading can occupy a single logic tick for more than ten seconds.
WaitFor(() => CurrentWorld()?.Map.Uid == mission.Uid && CurrentWorld().WorldTick > 0,
	"Primitive Stage I loads headlessly", timeoutSeconds: 30);
var world = CurrentWorld();
var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", PrivateStatic).GetValue(null);
var hud = Ui.Root.Get<InterfaceBarWidget>("INTERFACE_BAR");
var selection = Ui.Root.Get("SELECTION_PANEL");
var commands = Ui.Root.Get("COMMAND_PANEL");
// Orders use separate widgets over the action grid, in stock screen order.
var orders = new[] { 0, 1, 2, 4, 3, 5 }.Select(i => commands.Get<SlotButtonWidget>($"SLOT_{i}")).ToArray();
var slots = Enumerable.Range(6, 16).Select(i => commands.Get<SlotButtonWidget>($"SLOT_{i}")).ToArray();
var training = Ui.Root.Get("TRAINING_PANEL");
var group = Enumerable.Range(0, 24).Select(i => selection.Get<ButtonWidget>($"UNIT_{i}")).ToArray();
var chief = Find("primitive-chief");
var fighter = Find("primitive-powerman");
var secondFighter = world.Actors.First(a => a != fighter && a.Owner == world.LocalPlayer && a.Info.Name == fighter.Info.Name);
var builder = Find("primitive-buildman");
var house = Find("primitive-house");
var producer = Find("primitive-sanctuary");

var placements = world.WorldActor.Trait<SpawnMapActors>().Actors;
var heroName = FluentProvider.GetMessage("actor-primitive-jarrmyn.name");
var expectedName = OpenRA.Mods.Pw.PwUiSettings.ResolveLocale() == "ru" ? "Ярмин" : "Jarrmyn";
Check(chief == placements["Unit128"] && heroName == expectedName, "P01 names the placed chief in the active language");
var hero = chief.Trait<PwCampaignHero>();
Check(!hero.IsTraitDisabled && chief.TraitsImplementing<ITooltip>().FirstEnabledTraitOrDefault() == hero,
	"The hovered chief uses the mission tooltip");
foreach (var id in new[] { "Unit128", "Unit2", "Unit37", "Unit56", "Unit58" })
{
	var actor = placements[id];
	var point = renderer.Viewport.WorldToViewPx(renderer.ScreenPxPosition(actor.CenterPosition));
	var top = actor.Trait<ISelectionDecorations>().GetDecorationOrigin(actor, renderer, "Top", int2.Zero);
	Console.WriteLine($"P01 {id} {actor.Info.Name} center {point} top {top} dock {hud.Top}");
	Check(top.X > 0 && top.X < hud.RenderBounds.Width && top.Y > 0 && top.Y < hud.Top &&
		(id == "Unit58" || point.Y < hud.Top), $"{id} appears above the dock at mission start");
}

Select();
CheckEmpty();
CheckHeroLabel();
var idle = Game.ModData.Cursors["pw-idle"];
Check(idle.Start == 64 && idle.Length == 1, "Idle pointer stays on frame 64");
foreach (var name in new[] { "default", "select", "move-minimap", "scroll-l-blocked", "move-blocked" })
{
	var pointer = Game.ModData.Cursors[name];
	Check(pointer.Start == 0 && pointer.Length == 1 && pointer.Hotspot == idle.Hotspot, $"{name} stays on the normal pointer");
}

foreach (var (action, first, count) in new[]
{
	("move", 64, 8), ("attack", 40, 8), ("attackmove", 48, 8), ("ability", 56, 8),
	("capture", 80, 4), ("enter", 92, 4), ("deploy", 96, 4)
})
{
	var sequence = Game.ModData.Cursors[action];
	Check(sequence.Start == first && sequence.Length == count, $"{action} uses its own stock loop");
	for (var frame = 0; frame < count; frame++)
	{
		var cursor = Game.ModData.Cursors[$"pw-{action}-{frame}"];
		Check(cursor.Start == first + frame && cursor.Length == 1 && cursor.Src == idle.Src &&
			cursor.Hotspot == sequence.Hotspot, $"{action} frame {frame} keeps its sequence hotspot");
	}
}

var healCursor = Game.ModData.Cursors["heal"];
Check(healCursor.Start == 56 && healCursor.Length == 8 && healCursor.Src == idle.Src &&
	healCursor.Hotspot == Game.ModData.Cursors["ability"].Hotspot, "heal shares the pink ability loop");
var riseDeathInfo = world.Map.Rules.Actors["demon-devil"].TraitInfos<PwSpellInfo>().Single(s => s.Name == "rise-death");
Check(riseDeathInfo.Target == PwSpellTarget.Ground && riseDeathInfo.Hotkey == "R",
	"Rise death keeps the stock 0x150 place target and 0x158 R hotkey");

if (size == "800,600")
{
	// Null skips the render tick that populates the screen map for mouse hit testing.
	Sync.RunUnsynced(world, () => world.TickRender(renderer));
	foreach (var actor in new[] { builder, chief, fighter, house, producer, Find("primitive-powerhouse") })
	{
		Select(actor);
		CheckSelectionLabels(actor);
	}

	Select();
	// Open ground in the initial P01 view, clear of units and the raised HUD.
	var ground = new int2(645, 226);
	var radarPoint = Center(Ui.Root.Get<PwMinimapWidget>("PW_MINIMAP").EventBounds);
	var idleCursor = Ui.Root.GetCursorOuter(ground);
	var radarCursor = Ui.Root.GetCursorOuter(radarPoint);
	foreach (var actor in new[] { chief, placements["Unit2"] })
	{
		var point = renderer.Viewport.WorldToViewPx(Center(actor.MouseBounds(renderer).BoundingRect));
		var hover = Ui.Root.GetCursorOuter(point);
		Check(hover == "select", $"{actor.Info.Name} at {point} should show select, got {hover}");
	}

	Select(fighter);
	var moveCursor = Ui.Root.GetCursorOuter(ground);
	Check(Ui.Root.GetCursorOuter(radarPoint) != "pw-idle", "Selected fighter retains minimap order feedback");
	Press(orders[0]);
	TickUi();
	var attackCursor = Ui.Root.GetCursorOuter(ground);
	CheckCursorTiming(ground);
	Press(slots[0]);
	Select();
	Console.WriteLine($"P01 ground {idleCursor}, minimap {radarCursor}, move {moveCursor}, Attack {attackCursor}");
	Check(idleCursor == "pw-idle", "Empty ground stays still without a selection");
	Check(radarCursor == "pw-idle", "Idle minimap hover stays still");
	Check(moveCursor == "pw-move-4", "Selected fighter starts halfway through the gold sequence");
	Check(attackCursor == "pw-attack-0", "Attack starts on the first red highlight over open ground");
}

Check(hud.SelectionArea.Right < hud.RadarArea.Left && hud.RadarArea.Right < hud.CommandArea.Left,
	"Selection, radar and orders occupy separate columns");
Check(Ui.Root.Get("RADAR").Bounds.ToRectangle() == hud.RadarArea, "Radar uses the HUD aperture");
Check(slots.Take(8).All(s => s.Bounds.Y == slots[0].Bounds.Y) &&
	slots.Skip(8).All(s => s.Bounds.Y == slots[8].Bounds.Y) && slots[8].Bounds.Y > slots[0].Bounds.Y,
	"The 16 published command slots retain two aligned rows");
Check(orders.All(slot => hud.CommandArea.Contains(slot.RenderBounds)), "All Orders fit their well");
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
CheckHeroLabel();
Check(selection.Get<LabelWithTooltipWidget>("NAME").GetText() == heroName, "Chief has the same personal name in the panel");
Check(selection.Get<LabelWithTooltipWidget>("ATTACK").GetText() == FluentProvider.GetMessage("label-stat-attack", "attack", 80) &&
	selection.Get<LabelWithTooltipWidget>("ARMOR").GetText() == FluentProvider.GetMessage("label-stat-armor", "armor", 40),
	"P01 displays the chief's type attack and armor");
Badge(selection, 2);
var chiefLevels = chief.Trait<PwLevels>();
var levelLabel = selection.Get<LabelWithTooltipWidget>("LEVEL");
var xpLabel = selection.Get<LabelWithTooltipWidget>("EXPERIENCE");
Check(chiefLevels.Experience == 0 && chiefLevels.ExperiencePerLevel == 30, "P01 chief opens with 0/30 experience");
Check(levelLabel.IsVisible() && levelLabel.GetText() == FluentProvider.GetMessage("label-selection-level", "level", 2)
	&& xpLabel.IsVisible() && xpLabel.GetText() == FluentProvider.GetMessage("label-selection-xp", "xp", chiefLevels.Experience, "next", chiefLevels.ExperiencePerLevel),
	"Visible level and XP labels match the selected Chief");
var health = chief.Trait<IHealth>();
Check(health.HP == 300 && health.MaxHP == 300, "P01 chief opens with 300/300 HP");
Console.WriteLine($"P01 {heroName} selected and unselected, level 2, 80/40, 300/300 HP, 0/30 XP");
var mana = chief.Trait<PwMana>();
var portraitBounds = selection.Get("PORTRAIT").RenderBounds;
var healthLabel = selection.Get<LabelWithTooltipWidget>("HEALTH_VALUE");
var manaLabel = selection.Get<LabelWithTooltipWidget>("MANA_VALUE");
Check(healthLabel.RenderBounds.Top >= portraitBounds.Bottom && manaLabel.RenderBounds.Top >= healthLabel.RenderBounds.Bottom &&
	Math.Abs(Center(healthLabel.RenderBounds).X - Center(portraitBounds).X) <= 1 &&
	Math.Abs(Center(manaLabel.RenderBounds).X - Center(portraitBounds).X) <= 1,
	"HP and mana are centered in consecutive rows below the portrait");
Check(healthLabel.GetColor() == Color.FromArgb(0, 255, 0) && manaLabel.GetColor() == Color.FromArgb(0, 255, 255),
	"Full HP is green and mana is cyan");
if (size == "800,600")
	// The asymmetric radar leaves the native left panel at the atlas origin (16, 509).
	Check(selection.RenderBounds == new Rectangle(16, 509, 294, 80) &&
		portraitBounds == new Rectangle(18, 518, 50, 50) && selection.Get("NAME").RenderBounds.Left == 74 &&
		selection.Get("LEVEL").RenderBounds.Left == 78 && selection.Get("EXPERIENCE").RenderBounds.Left == 138,
		"Native portrait, title and stat columns align with the left panel");
CheckStats("label-stat-hp", "hp", health.HP, health.MaxHP);
CheckStats("label-stat-mana", "mana", mana.Mana, mana.Max);
chief.InflictDamage(chief, new Damage(15));
Check(mana.Spend(mana.Mana / 2), "Spend part of the caster's mana");
TickUi();
CheckStats("label-stat-hp", "hp", health.HP, health.MaxHP);
CheckStats("label-stat-mana", "mana", mana.Mana, mana.Max);
Check(mana.Spend(mana.Mana), "Spend the remaining mana");
TickUi();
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
Check(!manaLabel.IsVisible() && !selection.Get("MEAT_ICON").IsVisible(), "Fighter hides mana and empty inventory");
CheckWorldCue(fighter, true);
Game.Settings.Game.StatusBars = StatusBarsType.DamageShow;
world.Selection.SetRollover([chief]);
CheckWorldCue(chief, false);
Game.Settings.Game.StatusBars = StatusBarsType.AlwaysShow;
CheckWorldCue(chief, false);
Game.Settings.Game.StatusBars = StatusBarsType.Standard;
world.Selection.SetRollover([]);
Press(orders[0]);
Check(world.OrderGenerator.GetType().Name == "PwAttackMoveOrderGenerator", "Attack enters its published targeting mode");
TickUi();
Check(orders.All(s => !s.IsVisible()) && slots.Count(s => s.IsVisible()) == 1 &&
	slots[0].GetTooltipText() == FluentProvider.GetMessage("button-cancel"), "Attack targeting only exposes Cancel");
Press(slots[0]);
TickUi();
CheckCoreCommands();
Press(orders[2]);
Check(world.OrderGenerator.GetType().Name == "PatrolOrderGenerator", "Patrol enters its published targeting mode");
Press(orders[3]);
Check(world.OrderGenerator.GetType().Name != "PatrolOrderGenerator", "Guard clears pending patrol targeting");

Select(fighter, secondFighter);
CheckWorldCue(fighter, true);
CheckWorldCue(secondFighter, true);
Badge(group[0], 1);
Badge(group[1], 1);
var eater = fighter.Trait<PwMeatEater>();
var initialMeat = eater.Meat;
eater.Store(1);
TickUi();
CheckCoreCommands();
Check(orders.All(o => o.IsVisible()) && !orders[5].IsDisabled() &&
	orders[5].GetTooltipText() == FluentProvider.GetMessage("label-share-meat") &&
	orders[5].RenderBounds == slots[5].RenderBounds && !slots.Any(s => s.IsVisible()),
	"Two eligible fighters carrying meat show all six Orders with Share meat in cell six");
eater.SetMeat(initialMeat);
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
	Badge(group[i], actor == chief ? 2 : actor.Trait<PwLevels>().Level + 1);
	Check(group[i].Children.Count == 4 && group[i].Get("ICON").IsVisible() &&
		group[i].RenderBounds.Contains(group[i].Get("LEVEL_BADGE").RenderBounds), "Group portrait and badge fit their button");
	var back = group[i].Get("MANA_BACK");
	var manaFill = group[i].Get("MANA");
	Check(back.IsVisible() == (actor == chief) && manaFill.IsVisible() == (actor == chief), "Only the caster shows a mana track");
	if (actor == chief)
		Check(back.RenderBounds.Top >= group[i].Get("ICON").RenderBounds.Bottom && group[i].RenderBounds.Contains(back.RenderBounds)
			&& back.Bounds.Width > 0 && manaFill.Bounds.Width == back.Bounds.Width * mana.Mana / mana.Max,
			"The caster's current mana fits below the portrait");
}

Check(group[0].Bounds.X == group[1].Bounds.X && group[0].RenderBounds.Bottom <= group[1].RenderBounds.Top,
	"Group fills the first column from top to bottom");
if (size == "800,600")
	Check(group[0].Get("ICON").RenderBounds == new Rectangle(14, 513, 38, 38) &&
		group[1].Get("ICON").RenderBounds == new Rectangle(14, 554, 38, 38), "Native group coordinates align with the left panel");

var fighterLevels = fighter.Trait<PwLevels>();
var levelBefore = fighterLevels.Level;
fighterLevels.GiveExperience(fighterLevels.ExperiencePerLevel);
TickUi();
Check(fighterLevels.Level == levelBefore + 1, "The fighter gained a level");
var fighterCard = group[Array.IndexOf(groupActors, fighter)];
Badge(fighterCard, fighterLevels.Level + 1);
Badge(group[Array.IndexOf(groupActors, chief)], 2);
var badgePoint = Center(fighterCard.Get("LEVEL_BADGE").RenderBounds);
Press(fighterCard, badgePoint);
Check(world.Selection.Actors.Single() == fighter, "The group portrait remains clickable through its badge");
TickUi();
Badge(selection, fighterLevels.Level + 1);
CheckWorldCue(fighter, true);
CheckWorldCue(chief, false);
Console.WriteLine("Fighter commands, hover suppression, per-actor group badges and vertical grid, XP refresh and portrait narrowing");

Select(builder);
CheckCoreCommands();
Check(slots.Skip(8).Take(3).All(s => s.IsVisible() && s.Key.GetValue().IsValid()), "Builder exposes all three category keys");
Check(Sync.RunUnsynced(world, () => Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = Keycode.B })),
	"B opens the basic building palette");
TickUi();
Check(orders.All(s => !s.IsVisible()) && slots.Count(s => s.IsVisible()) == 5 &&
	slots[4].GetTooltipText() == FluentProvider.GetMessage("button-cancel"), "Four basic buildings and Return replace orders");
Press(slots[4]);
TickUi();
CheckCoreCommands();

Select(house);
Check(selection.Get("PORTRAIT").IsVisible() && selection.Get("HEALTH_VALUE").IsVisible(), "House shows portrait and HP");
Check(!selection.Get("LEVEL_BADGE").IsVisible() && !selection.Get("MANA_VALUE").IsVisible(), "House has no level or mana");
Check(!ActiveCommands(), "The sampled non-producer House has no commands");
CheckWorldCue(house, true);

Select(producer);
CheckWorldCue(house, false);
CheckWorldCue(producer, true);
var capacity = producer.TraitsImplementing<ProvidesPopulation>().Sum(p => p.Amount);
Check(selection.Get("SUPPLY").IsVisible() && selection.Get<LabelWidget>("SUPPLY").GetText() ==
	FluentProvider.GetMessage("label-selection-supply", "amount", capacity) && !selection.Get("ARMOR").IsVisible(),
	"Finished Sanctuary displays supply without a zero armor row");
Check(!selection.Get("LEVEL_BADGE").IsVisible() && !selection.Get("MANA_VALUE").IsVisible(), "Sanctuary has no level or mana");
Check(slots[0].IsVisible() && !slots[0].IsDisabled() && !training.Get("ICON").IsVisible(),
	"Idle producer shows its available BuildMan command");
Check(slots[0].Key.GetValue().Key == Keycode.B && slots[8].Key.GetValue().Key == Keycode.G &&
	slots[2].IsVisible() && slots[2].GetTooltipText() == FluentProvider.GetMessage("label-primitive-rally"),
	"Sanctuary offers contextual B and G hotkeys and a rally action");
Check(Sync.RunUnsynced(world, () => Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = Keycode.B })),
	"Sanctuary consumes B to start training");
var queue = producer.TraitsImplementing<ProductionQueue>().First(q => q.Enabled);
WaitFor(() => queue.CurrentItem()?.Item == "primitive-buildman" && queue.CurrentItem().Started, "BuildMan training starts");
TickUi();
Check(training.Get("ICON").IsVisible() && training.Get("PROGRESS_BACK").IsVisible(), "Selected producer shows its active item");
Press(slots[0]);
WaitFor(() => queue.AllQueued().Count() == 2, "Second BuildMan joins the queue");
TickUi();
Check(training.Get("NEXT_ICON").IsVisible() && training.Get<LabelWidget>("NEXT_NUMBER").GetText() == "2" &&
	training.Get("NEXT_ICON").RenderBounds.Left >= training.Get("ICON").RenderBounds.Right,
	"The second job gets a numbered portrait beside the first");
if (size == "800,600")
	CheckSelectionLabels(producer);
var cancelJob = slots.Single(s => s.IsVisible() && s.GetTooltipText() == FluentProvider.GetMessage("button-cancel"));
Check(!cancelJob.IsDisabled() && slots[0].OnRightClick == null, "Use the dedicated cancel action for trained units");
Press(cancelJob);
WaitFor(() => queue.AllQueued().Count() == 1, "Second BuildMan is canceled");
TickUi();
Check(!training.Get("NEXT_ICON").IsVisible() && !training.Get("NEXT_NUMBER").IsVisible(), "Pending portrait clears on cancel");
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
Console.WriteLine("Builder category, House and Sanctuary rings, commands, live training progress and selection changes");
if (args.Length > 4)
	CheckPlacement();

var site = world.CreateActor("primitive-house", [new OwnerInit(world.LocalPlayer), new LocationInit(fighter.Location),
	new UnderConstructionInit(), new HealthInit(1)]);
var work = site.Trait<UnderConstruction>();
work.TryAssignBuilder(builder, false);
((ITick)work).Tick(site);
Select(site);
Check(slots[0].IsVisible() && slots[0].Get<SpriteWidget>("ICON").GetSprite() ==
	world.Map.Sequences.GetSequence("command-cancel", "icon").GetSprite(0), "Foundation uses the crossed-circle cancel button");
var progress = selection.Get<SelectionConstructionWidget>("CONSTRUCTION");
Check(progress.IsVisible() && progress.Progress > 0 && progress.Progress == work.Progress &&
	healthLabel.GetColor() == Color.Red && !selection.Get("SUPPLY").IsVisible(), "Construction shows progress and critical HP without supply");
if (size == "800,600")
	Check(progress.RenderBounds == new Rectangle(125, 534, 133, 9), "Native construction track aligns with the left panel");

Select(house);
Check(!progress.IsVisible(), "Construction clears when switching to a completed building");
var wounded = fighter.Trait<IHealth>();
wounded.InflictDamage(fighter, fighter, new Damage(wounded.HP - wounded.MaxHP / 2), true);
Select(fighter);
Check(healthLabel.GetColor() == Color.FromArgb(247, 243, 0), "Half HP is yellow");
fighterLevels.GiveExperience(9 * fighterLevels.ExperiencePerLevel);
TickUi();
var bonus = selection.Get<LabelWidget>("ATTACK_BONUS");
Check(bonus.IsVisible() && bonus.GetText().StartsWith("+", StringComparison.Ordinal) &&
	bonus.RenderBounds.Left >= selection.Get("ATTACK").RenderBounds.Right &&
	bonus.RenderBounds.Right <= selection.Get("ARMOR").RenderBounds.Left, "Earned attack bonus fits between the base stat and armor");
eater.Store(1);
TickUi();
Check(selection.Get("MEAT_BUTTON").IsVisible() && selection.Get("MEAT_ICON").IsVisible(), "Carried meat exposes the drop button");

// OPW-48d: the stock R hotkey on a Devil opens Rise death's ground targeting mode over both ground and units.
var speed = Ui.Root.Get<PwPlayerContainerWidget>("PLAYER_WIDGETS").LogicObjects.OfType<PwLocalSpeedLogic>().Single();
var initialSpeed = speed.CurrentStep;
speed.Select(1);
var devil = world.CreateActor("demon-devil", [new OwnerInit(world.LocalPlayer), new LocationInit(fighter.Location)]);
TickUi();
Select(devil);
var riseSlot = slots.Single(s => s.IsVisible() && s.GetTooltipText().StartsWith(FluentProvider.GetMessage("spell-rise-death", "cost", 100), StringComparison.Ordinal));
Check(riseSlot.Key.GetValue().Key == Keycode.R, "The Devil's spell slot binds the stock R hotkey");
Check(Sync.RunUnsynced(world, () => Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = Keycode.R })),
	"R opens Rise death targeting");
TickUi();
Check(world.OrderGenerator.GetType().Name == "AbilityOrderGenerator", "R enters the ground ability targeter");
renderer.Viewport.Center(world.Map.CenterOfCell(devil.Location));
Sync.RunUnsynced(world, () => world.TickRender(renderer));
var devilPoint = renderer.Viewport.WorldToViewPx(renderer.ScreenPxPosition(devil.CenterPosition));
var nearbyGround = devilPoint + new int2(48, 0);
Check(nearbyGround.Y < hud.Top, "The ability cursor probe stays clear of the HUD");
Check(Ui.Root.GetCursorOuter(devilPoint) == "pw-ability-0", "R over the Devil shows the first pink ability frame");
Check(Ui.Root.GetCursorOuter(nearbyGround) == "pw-ability-0", "R over nearby ground shows the first pink ability frame");
for (var frame = 1; frame <= 8; frame++)
{
	world.Tick();
	world.Tick();
	var expected = $"pw-ability-{frame % 8}";
	Check(Ui.Root.GetCursorOuter(nearbyGround) == expected, $"Rise death loops the pink ability strip at {expected}");
}

Sync.RunUnsynced(world, () => world.CancelInputMode());
TickUi();
speed.Select(initialSpeed);
Select();
CheckEmpty();
CheckProductionKeys();
Console.WriteLine("OPW40_HUD_FOCUSED PASS");
Environment.Exit(0);

void CheckProductionKeys()
{
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", BindingFlags.Instance | BindingFlags.NonPublic)
		.GetValue(orderManager.GetValue(null));
	Actor Spawn(string name) => world.CreateActor(name, [new OwnerInit(world.LocalPlayer), new LocationInit(fighter.Location)]);
	var smith = Spawn("primitive-blacksmith");
	var barracks = Spawn("primitive-soldierhouse");
	var ground = Spawn("primitive-landincreaser");
	var air = Spawn("primitive-skyincreaser");
	var heaven = Spawn("elf-heaven");
	var den = Spawn("demon-demonden");
	var nest = Spawn("tyrano-tyranonest");
	var blueElf = Spawn("elf-blueelf");
	world.Tick();

	void Press(Actor actor, Keycode key, string recipe)
	{
		var before = pending.Count;
		var handled = Sync.RunUnsynced(world, () => Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = key }));
		Check(handled && (recipe == null ? pending.Count == before : pending.Count == before + 1 &&
			pending[^1].Subject == actor && pending[^1].OrderString == "StartProduction" && pending[^1].TargetString == recipe),
			$"{actor.Info.Name} {key} should issue {(recipe ?? "no order")}");
	}

	Select(smith);
	Press(smith, Keycode.S, "primitive-item-shield-of-peace");
	Press(smith, Keycode.F, "primitive-item-fire-arrow");
	Press(smith, Keycode.V, "primitive-item-venom-arrow");
	Press(smith, Keycode.K, "primitive-item-spear-of-justice");
	world.Selection.Combine(world, [barracks], false, false);
	Press(smith, Keycode.S, null);
	TickUi();
	Check(!slots.Any(s => s.IsVisible() && s.Key.GetValue().Key is Keycode.S or Keycode.K),
		"Stage I hides Soldier and Knight hotkeys");

	// Expose both recipes in this probe without changing the mission's rules.
	var recruits = barracks.TraitsImplementing<ProductionQueue>().First(q => q.Enabled);
	recruits.PrerequisitesItemVisible("primitive-soldier");
	recruits.PrerequisitesAvailable("primitive-soldier");
	recruits.PrerequisitesItemVisible("primitive-knight");
	recruits.PrerequisitesUnavailable("primitive-knight");
	TickUi();
	Press(barracks, Keycode.S, "primitive-soldier");
	Press(barracks, Keycode.K, null);
	recruits.PrerequisitesAvailable("primitive-knight");
	Press(barracks, Keycode.K, "primitive-knight");
	Select(ground);
	Press(ground, Keycode.W, "primitive-upgrade-ground-primitive-weapon-1");
	Press(ground, Keycode.A, "primitive-upgrade-ground-primitive-armor-1");
	Press(ground, Keycode.B, "primitive-upgrade-bowmachine-weapon-1");
	Press(ground, Keycode.R, "primitive-upgrade-bowmachine-armor-1");
	Select(air);
	Press(air, Keycode.W, "primitive-upgrade-primitive-air-machine-weapon-1");
	Press(air, Keycode.A, "primitive-upgrade-primitive-air-machine-armor-1");
	Select(heaven);
	Press(heaven, Keycode.W, "elf-wizard");
	Select(den);
	Press(den, Keycode.I, "demon-insect");
	Select(nest);
	Press(nest, Keycode.N, "tyrano-dinos");
	Select(producer);
	Press(producer, Keycode.G, "primitive-upgrade-gathering-amount-1");
	Select(chief);
	Check(slots.Any(s => s.IsVisible() && s.Key.GetValue().Key == Keycode.F), "Chief exposes Fall out on F");
	var keys = Game.ModData.Hotkeys;
	var guard = keys["GuardAlternate"].GetValue();
	Select(blueElf);
	Check(orders.Any(s => s.IsVisible() && s.AlternateKey?.GetValue().Key == Keycode.D) &&
		!slots.Any(s => s.IsVisible() && s.Key.GetValue().Key == Keycode.D),
		"Blue Elf keeps D for Guard while Drop stone remains clickable");
	try
	{
		keys.Set("GuardAlternate", keys["F"].GetValue());
		TickUi();
		Check(slots.Any(s => s.IsVisible() && s.Key.GetValue().Key == Keycode.D), "Rebinding Guard releases D for Drop stone");
		Select(chief);
		Check(orders.Any(s => s.IsVisible() && s.AlternateKey?.GetValue().Key == Keycode.F) &&
			!slots.Any(s => s.IsVisible() && s.Key.GetValue().Key == Keycode.F),
			"A rebound alternate Guard key takes precedence over Fall out");
	}
	finally
	{
		keys.Set("GuardAlternate", guard);
	}

	Select(devil);
	world.Selection.Combine(world, [producer], false, false);
	var mode = world.OrderGenerator;
	Press(devil, Keycode.R, null);
	Check(world.OrderGenerator == mode, "A stale spell key cannot enter targeting after selection changes");
	Console.WriteLine("Production hotkeys, hidden and disabled recipes, stale selection PASS");
}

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
	// OPW-43 and OPW-46a: the 800 x 161 Primitive art has its radar centered at x=387.
	var scale = Math.Min(Math.Max(1f, viewport.Height * 0.21f / 161), viewport.Width / 800f);
	int Pixel(float value) => (int)MathF.Floor(value + 0.5f);
	float ArtX(int native) => viewport.Left + viewport.Width / 2f + (native - 400) * scale;
	int X(int native) => Pixel(ArtX(native));
	int Y(int fromBottom) => Pixel(viewport.Bottom - fromBottom * scale);
	Check(shelf.Top == Y(105) && raised == Rectangle.FromLTRB(X(213), Y(161), X(565), viewport.Bottom),
		$"Primitive shelf and raised art at {size}: shelf {shelf}, center {raised}");
	Check(hud.RadarArea == Rectangle.FromLTRB(X(331), Y(123), X(443), Y(11)),
		$"Primitive radar aperture at {size}: {hud.RadarArea}");
	Select(chief);
	var portrait = selection.Get("PORTRAIT");
	Check(portrait.IsVisible() && hud.SelectionArea.Contains(portrait.RenderBounds) &&
		hud.SelectionArea == Rectangle.FromLTRB(Pixel(viewport.Left + (ArtX(213) - viewport.Left) * 16f / 213), Y(91), X(310), Y(11)) &&
		hud.CommandArea == new Rectangle(X(462), Y(91), Pixel(322 * scale), Y(11) - Y(91)) &&
		hud.ControlsArea == Rectangle.FromLTRB(X(230), Y(136), X(542), Y(104)),
		$"Primitive portrait, commands and controls at {size}: {hud.SelectionArea}, {hud.CommandArea}, {hud.ControlsArea}");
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
	Check(hud.RenderBounds.Contains(noticeBounds) && noticeBounds.Bottom == raised.Top - 4 &&
		noticeBounds.Left == (hud.RenderBounds.Width - noticeBounds.Width) / 2 &&
		notices.DisplayDurationMs == 4000 && notices.LogLength == 5,
		"Action notices share the construction anchor and retain lifetime and stack");
	Check(chatDisplay.RenderBounds.Bottom - chatDisplay.BottomSpacing == hud.RenderBounds.Height / 2 + 32 &&
		chatDisplay.Bounds.Width == 600 && chatDisplay.RenderBounds.Bottom <= noticeBounds.Top,
		"Mission transmissions have two lines below center and clear the notice stack");
	const string ChatLine = "HUD placement chat probe";
	const string MissionLine = "HUD placement mission probe";
	var messages = Ui.Root.Get<TextNotificationsDisplayWidget>("PW_MESSAGE_DISPLAY");
	var echo = FluentProvider.GetMessage("pw-message-prompt") + " " + ChatLine;
	TextNotificationsManager.AddMissionLine("Probe", MissionLine);
	TextNotificationsManager.AddChatLine(-1, "Probe", ChatLine);
	Check(HasLine(messages, echo) && !HasLine(chatDisplay, ChatLine) && HasLine(chatDisplay, MissionLine),
		"Private chat echoes beside the prompt and leaves the mission overlay intact");
	var attacker = world.Players.First(player => world.LocalPlayer.RelationshipWith(player) == PlayerRelationship.Enemy).PlayerActor;
	chief.InflictDamage(attacker, new Damage(1));
	CheckNotice(FluentProvider.GetMessage("notification-under-attack"));
	var builderName = FluentProvider.GetMessage(builder.Info.TraitInfo<TooltipInfo>().Name);
	var completion = FluentProvider.GetMessage("notification-training-completed", "name", builderName);
	var ticksToComplete = queue.CurrentItem().RemainingTime + 100;
	for (var ticks = 0; ticks < ticksToComplete && !HasLine(notices, completion); ticks++)
		world.Tick();
	CheckNotice(completion);
	Check(HasLine(messages, echo) && HasLine(chatDisplay, MissionLine) &&
		!HasLine(notices, ChatLine) && !HasLine(notices, echo) && !HasLine(notices, MissionLine),
		"Private chat and mission transmissions stay separate from both notices");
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
		// bar-primitive's solid-middle starts 12 native pixels below the art.
		var hitTop = Y(149);
		Check(hud.EventBoundsContains(new int2(raised.Left, hitTop)) &&
			hud.EventBoundsContains(new int2(raised.Right - 1, hitTop)) &&
			!hud.EventBoundsContains(new int2(raised.Left - 1, hitTop)) &&
			!hud.EventBoundsContains(new int2(raised.Right, hitTop)) &&
			!hud.EventBoundsContains(new int2(raised.Left, hitTop - 1)),
			"HUD hit bounds follow the solid part of the raised center");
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
			!HasLine(chatDisplay, text) && !HasLine(messages, text) && notices.RenderBounds == noticeBounds,
			$"Feedback displays only at the notice anchor: {text}");
	}
}

static bool HasLine(Widget display, string text) => display.Children.Any(line => line.Get<LabelWidget>("TEXT").GetText() == text);

Actor Find(string type) => world.Actors.First(a => a.Owner == world.LocalPlayer && a.Info.Name == type);

bool ActiveCommands() => orders.Concat(slots).Any(s => s.IsVisible());

void CheckEmpty()
{
	Check(!selection.Get("PORTRAIT").IsVisible() && !selection.Get("LEVEL_BADGE").IsVisible() &&
		!selection.Get("HEALTH_VALUE").IsVisible() && !selection.Get("MANA_VALUE").IsVisible() &&
		group.All(w => !w.IsVisible()) && !ActiveCommands() && !training.Get("ICON").IsVisible(), "Empty selection clears HUD data");
	Check(new[] { "OPTIONS_BUTTON", "ALLIES_BUTTON", "MSG_BUTTON" }.All(id => Ui.Root.Get(id).IsVisible()),
		"Fixed controls remain visible with an empty selection");
}

void CheckCoreCommands()
{
	var keys = new[] { "label-attack", "label-hunt-off", "label-patrol", "label-guard", "label-hold" };
	for (var index = 0; index < keys.Length; index++)
	{
		var button = orders[index];
		Check(button.Parent.IsVisible() && button.IsVisible() && !button.IsDisabled() &&
			button.GetTooltipText().StartsWith(FluentProvider.GetMessage(keys[index]), StringComparison.Ordinal),
			$"Slot {index} exposes {keys[index]}");
		Check(button.RenderBounds == slots[index].RenderBounds && !slots[index].IsVisible(),
			$"Only {keys[index]} occupies cell {index}");
	}
}

void CheckStats(string fluentKey, string valueKey, int value, int max)
{
	var expected = FluentProvider.GetMessage(fluentKey, valueKey, value, "max", max);
	var label = valueKey == "hp" ? healthLabel : manaLabel;
	Check(label.IsVisible() && label.GetText() == $"{value}/{max}" &&
		label.GetTooltipText().StartsWith(expected + "\n", StringComparison.Ordinal),
		$"Selected resource shows numeric value and tooltip for {expected}");
}

void CheckHeroLabel()
{
	var label = ((IRenderAnnotations)hero).RenderAnnotations(chief, renderer).Single();
	var fields = label.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
	T Value<T>() => (T)fields.Single(f => f.FieldType == typeof(T)).GetValue(label);
	Check(label.IsDecoration && label.Pos == chief.CenterPosition && Value<string>() == heroName,
		"World label persists with and without selection");
	var font = Game.Renderer.Fonts["Small"];
	var size = font.Measure(heroName);
	var top = chief.Trait<ISelectionDecorations>().GetDecorationOrigin(chief, renderer, "Top", int2.Zero);
	Check(Value<SpriteFont>() == font && Value<int2>() == top - new int2(size.X / 2, size.Y + 3),
		"The chief's name is centered three pixels above the top anchor");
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

void CheckSelectionLabels(Actor actor)
{
	draw.Invoke(null, null);
	Check(selection.Get("NAME").IsVisible() && selection.Get("HEALTH_VALUE").IsVisible(), $"{actor.Info.Name} shows title and health");
	var labels = selection.Children.OfType<LabelWithTooltipWidget>().Where(label => label.IsVisible()).ToArray();
	foreach (var label in labels)
	{
		var text = label.GetText();
		var bounds = label.RenderBounds;
		var measured = Game.Renderer.Fonts[label.Font].Measure(text);
		Check(!string.IsNullOrWhiteSpace(text) && selection.RenderBounds.Contains(bounds) &&
			measured.X <= bounds.Width && measured.Y <= bounds.Height &&
			!text.EndsWith("…", StringComparison.Ordinal) && !text.EndsWith("...", StringComparison.Ordinal),
			$"{actor.Info.Name} {label.Id} '{text}' ({measured}) must fit {bounds} inside {selection.RenderBounds}");
	}

	Console.WriteLine($"{size} {actor.Info.Name}: {labels.Length} labels inside {selection.RenderBounds}");
}

void Select(params Actor[] actors)
{
	world.Selection.Combine(world, actors, false, false);
	TickUi();
}

void CheckCursorTiming(int2 ground)
{
	var player = Ui.Root.Get<PwPlayerContainerWidget>("PLAYER_WIDGETS");
	var speed = player.LogicObjects.OfType<PwLocalSpeedLogic>().Single();
	var manager = (OrderManager)orderManager.GetValue(null);
	Check(speed.CanChange && manager.SuggestedTimestep == 36, "P01 starts with the private normal clock");
	var initialStep = speed.CurrentStep;

	void Advance(int ticks)
	{
		for (var i = 0; i < ticks; i++)
			world.Tick();
	}

	void Expect(string expected, string context)
	{
		var actual = Ui.Root.GetCursorOuter(ground);
		Check(actual == expected, $"{context} at world tick {world.WorldTick}: expected {expected}, got {actual}");
	}

	foreach (var (step, ms, hold) in new[] { (1, 125, 1), (7, 71, 2), (15, 45, 3) })
	{
		speed.Select(step);
		Check(speed.SelectedStep == step, $"Select {ms} ms");
		var ticks = PwTime.Ticks(hold);
		Press(slots[0]);
		Select(fighter);
		Expect("pw-move-4", "Move resets to gold");
		Advance(3 * ticks);
		Expect("pw-move-7", $"{ms} ms move catches up after three highlights");

		// Switch halfway through an engine pair. The first hold must still be complete.
		if (world.WorldTick % PwTime.TicksPerOriginal == 0)
			world.Tick();
		Press(orders[0]);
		TickUi();
		for (var i = 0; i < 8 * ticks; i++)
		{
			Expect($"pw-attack-{i / ticks}", $"{ms} ms attack hold");
			Expect($"pw-attack-{i / ticks}", "Repeated observation");
			world.Tick();
		}

		Expect("pw-attack-0", $"{ms} ms wrap");
		Advance(6 * ticks - 1);
		Expect("pw-attack-5", $"{ms} ms sparse observation");
		world.SetLocalPauseState(true);
		Advance(3 * ticks);
		Expect("pw-attack-5", "Paused cursor holds");
		world.SetLocalPauseState(false);
		world.Tick();
		Expect("pw-attack-6", "Resume keeps the partial hold");
		Console.WriteLine($"PASS {ms} ms hold ({hold} original ticks), odd switch, wrap, sparse render, pause/resume");
	}

	// A complete highlight and 90 ms of the next one elapse at 45 ms.
	Advance(PwTime.Ticks(5));
	speed.Select(7);
	Advance(PwTime.Ticks(1));
	Expect("pw-attack-0", "Changing speed preserves the partial hold and all unobserved ticks");
	speed.Select(1);
	Advance(PwTime.Ticks(2));
	Expect("pw-attack-2", "Changing speed keeps the current phase");
	Game.PerformDelayedActions();
	// The 125 ms step spans two world ticks, including after a server correction.
	Check(manager.SuggestedTimestep == 63, "P01 starts the 125 ms pair with 63 ms");
	manager.ReceiveTickScale(1f);
	world.Tick();
	Check(manager.SuggestedTimestep == 62, "P01 restores the second 62 ms interval after a late correction without rendering");
	speed.Select(initialStep);
	Console.WriteLine("PASS private speed change without cursor sampling or rendering");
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

void WaitFor(Func<bool> ready, string condition, int timeoutSeconds = 10)
{
	var timer = Stopwatch.StartNew();
	while (!ready() && timer.Elapsed < TimeSpan.FromSeconds(timeoutSeconds))
	{
		tick.Invoke(null, null);
		Thread.Sleep(10);
	}

	Check(ready(), condition);
}

static void Check(bool condition, string message)
{
	if (condition)
		return;

	Console.Error.WriteLine($"OPW40_HUD_FOCUSED FAIL: {message}");
	Console.Error.WriteLine(Environment.StackTrace);
	Environment.Exit(1);
}
