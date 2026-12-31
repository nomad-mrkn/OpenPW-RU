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
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
var (engine, mods, support) = (args[0], args[1], args[2]);
Platform.OverrideEngineDir(engine);
Platform.OverrideSupportDir(support);
Platform.OverrideLogDir(support);
foreach (var channel in new[] { "debug", "perf", "sound" })
	Log.AddChannel(channel, $"{channel}.log");
Game.Settings = new Settings(Path.Combine(support, "settings.yaml"),
	new Arguments(["Game.Platform=Null", "Game.MouseControlStyle=Modern", "Graphics.Mode=Windowed", "Graphics.WindowedSize=800,600"]));
var platformAssembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "OpenRA.Platforms.Null.dll"));
var platform = (IPlatform)Activator.CreateInstance(platformAssembly.GetType("OpenRA.Platforms.Null.NullPlatform", true));
Game.Renderer = new Renderer(platform, Game.Settings.Graphics, 4096);
Game.Sound = new Sound(platform, Game.Settings.Sound);

var fixture = Path.Combine(mods, "minimap");
var installed = new InstalledMods([], [fixture]);
var loaded = (Dictionary<string, Assembly>)typeof(ObjectCreator).GetField("ResolvedAssemblies", PrivateStatic).GetValue(null);
foreach (var assembly in new[] { typeof(AttackBase).Assembly, typeof(PwUnitOrderGenerator).Assembly })
{
	using var stream = File.OpenRead(assembly.Location);
	loaded.Add(CryptoUtil.SHA1Hash(stream), assembly);
}

File.WriteAllBytes(Path.Combine(fixture, "tile.png"),
	new Png(Enumerable.Repeat((byte)255, 4 * 32 * 32).ToArray(), SpriteFrameType.Rgba32, 32, 32).Save());
using var mod = Game.ModData = new ModData(installed["minimap"], installed);
ChromeMetrics.Initialize(mod);
Game.Sound.Initialize(mod.SoundLoaders, mod.ModFiles);
Ui.Initialize(mod);

var mapPath = Path.Combine(fixture, "maps", "fixture");
Directory.CreateDirectory(mapPath);
using var folder = new Folder(mapPath);
using (var template = new Map(mod, mod.DefaultTerrainInfo["TEST"], new Size(38, 38)))
{
	template.SetBounds(new PPos(1, 1), new PPos(36, 36));
	template.Categories = ["Campaign"];
	template.Save(folder);
}

using var map = new Map(mod, folder);
map.Sequences.LoadSprites();
mod.MapCache.LoadMaps(mod);
using var manager = new OrderManager(new EchoConnection());
var world = (World)Activator.CreateInstance(typeof(World), PrivateInstance, null, [map, mod, manager, WorldType.Regular], null);
var local = Player("Local");
var remote = Player("Remote");
var neutral = Player("Nature", true);
world.SetPlayers([local, remote, neutral], local);
using var renderer = (WorldRenderer)Activator.CreateInstance(typeof(WorldRenderer), PrivateInstance, null, [mod, world], null);
renderer.AddPalette("fixture", new ImmutablePalette(Enumerable.Repeat(0xffffffffu, Palette.Size)));
world.LoadComplete(renderer);
var ownMobile = args.Contains("--own-mobile");
var unit = Spawn(ownMobile ? "worker" : "unit", local, new CPos(14, 15));
var partner = Spawn("unit", local, new CPos(14, 16));
var bush = Spawn("bush", neutral, new CPos(16, 15));
var enemy = Spawn("enemy", remote, new CPos(18, 15));
var ground = new CPos(18, 17);
// The headless fixture has no shroud renderer to subscribe to visibility changes.
local.Shroud.OnShroudChanged += _ => { };
local.Shroud.AddSource("recon", Shroud.SourceType.Visibility, map.ProjectedCells.ToArray());
world.Tick();
world.TickRender(renderer);
renderer.Viewport.Center(map.CenterOfCell(new CPos(16, 16)));
var viewport = new PwWorldInteractionControllerWidget(world, renderer);
var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", PrivateInstance).GetValue(manager);
Actor[] selection = [unit, partner];
var bushPoint = Point(bush.CenterPosition);
var enemyPoint = Point(enemy.CenterPosition);
var groundPoint = Point(map.CenterOfCell(ground));

if (ownMobile)
{
	// OPW-46i 4-group. The two workers start one and four columns west of the victim.
	var helper = Spawn("worker", local, new CPos(11, 15));
	var victim = Spawn("worker", local, new CPos(15, 16));
	var opponent = Spawn("worker", remote, new CPos(15, 14));
	var passive = Spawn("passive", local, new CPos(13, 14));
	local.EnemyPlayersMask = remote.PlayerMask;
	remote.EnemyPlayersMask = local.PlayerMask;
	world.Tick();
	world.TickRender(renderer);
	var point = Point(victim.CenterPosition) - new int2(0, 10);
	selection = [unit, helper];
	world.Selection.Combine(world, selection, false, false);
	Click(MouseButton.Right, point);
	Check(pending.All(o => o.OrderString is not ("Attack" or "ForceAttack")), "Contextual input leaves the worker unharmed");
	pending.Clear();

	foreach (var modifiers in new[] { Modifiers.None, Modifiers.Shift, Modifiers.Ctrl, Modifiers.Ctrl | Modifiers.Shift })
	{
		ArmAttack();
		Click(MouseButton.Left, modifiers == Modifiers.None ? groundPoint : point, modifiers);
		var move = pending.Single();
		Check(move.OrderString == (modifiers.HasModifier(Modifiers.Ctrl) ? "AssaultMove" : "AttackMove")
			&& move.Queued == modifiers.HasModifier(Modifiers.Shift) && move.Target.Type == TargetType.Terrain
			&& move.GroupedActors.SequenceEqual(selection), $"Grouped cell order for {modifiers}");
		pending.Clear();
		for (var i = 0; i < 12; i++)
			world.Tick();
	}

	selection = [unit];
	world.Selection.Combine(world, selection, false, false);
	ArmAttack();
	Click(MouseButton.Left, Point(unit.CenterPosition));
	Check(pending.All(o => o.OrderString is not ("Attack" or "ForceAttack")), "A worker cannot attack itself");
	pending.Clear();
	ArmAttack();
	Click(MouseButton.Left, Point(passive.CenterPosition));
	Check(pending.Single().OrderString == "AttackMove", "A friendly unarmed unit keeps the movement order");
	pending.Clear();
	for (var i = 0; i < 12; i++)
		world.Tick();

	selection = [unit, helper];
	world.Selection.Combine(world, selection, false, false);
	foreach (var (target, expected) in new[] { (opponent, "Attack"), (victim, "ForceAttack") })
	{
		ArmAttack();
		var aim = Point(target.CenterPosition) - new int2(0, 10);
		var cursor = viewport.GetCursor(aim);
		Click(MouseButton.Left, aim);
		Check(pending.Count == 2 && pending.Select(o => o.Subject).SequenceEqual(selection)
			&& pending.All(o => o.OrderString == expected && !o.Queued && o.Target.Type == TargetType.Actor
				&& o.Target.Actor == target && o.ExtraLocation == new CPos(0, -10, 2)),
			$"Expected two {expected} orders with click offsets, got {string.Join(", ", pending.Select(o => o.OrderString))}");
		Check(cursor.StartsWith("pw-attack-", StringComparison.Ordinal), $"Attack cursor on worker, got {cursor}");
		pending.Clear();
		world.Tick();
		Check(world.Effects.Count() == 1, "One target confirmation for the group");
		for (var i = 0; i < 11; i++)
			world.Tick();
	}
	Console.WriteLine("OWN_MOBILE PASS");
	Log.Dispose();
	return;
}

foreach (var style in new[] { MouseControlStyle.Modern, MouseControlStyle.Classic })
{
	Game.Settings.Game.MouseControlStyle = style;
	var contextual = style == MouseControlStyle.Modern ? MouseButton.Right : MouseButton.Left;
	world.Selection.Combine(world, selection, false, false);
	Check(viewport.GetCursor(bushPoint) == "harvest", "Berry hover uses the harvest cursor");
	var contextualAttackCursor = AttackCursor(enemyPoint, "pw-attack-");
	Check(contextualAttackCursor == "attackoutsiderange", $"Contextual attack keeps the range cursor, got {contextualAttackCursor}");
	Check(pending.Count == 0 && !world.Effects.Any(), "Hover is presentation only");

	Click(contextual, bushPoint);
	AssertActorOrders("PwGather", bush);
	AssertPulses(bush, Color.FromArgb(75, 205, 252));
	Click(contextual, enemyPoint);
	AssertActorOrders("Attack", enemy);
	AssertPulses(enemy, Color.FromArgb(255, 102, 72));

	ArmAttack();
	Check(AttackCursor(enemyPoint, "pw-attack-") == "attackoutsiderange", "Armed attack branches to the actor cursor");
	Check(AttackCursor(groundPoint, "pw-attackmove-") == "attackmove", "Armed attack keeps its ground cursor");
	Click(MouseButton.Right, enemyPoint);
	world.Tick();
	Check(pending.Count == 0 && !world.Effects.Any() && world.OrderGenerator is PwUnitOrderGenerator,
		"Cancel leaves the mode without an order or pulse");

	ArmAttack();
	Click(MouseButton.Left, enemyPoint, Modifiers.Ctrl | Modifiers.Shift);
	var assault = pending.Single();
	Check(assault.OrderString == "AssaultMove" && assault.Queued && assault.GroupedActors.SequenceEqual(selection)
		&& assault.Target.Type == TargetType.Terrain && assault.Target.CenterPosition == enemy.CenterPosition
		&& world.OrderGenerator is PwAttackMoveOrderGenerator,
		"Control-Shift confirm preserves the queued grouped cell order");
	pending.Clear();
	AssertPulses(enemy, Color.FromArgb(255, 102, 72));

	Click(MouseButton.Left, groundPoint);
	var attackMove = pending.Single();
	Check(attackMove.OrderString == "AttackMove" && !attackMove.Queued && attackMove.GroupedActors.SequenceEqual(selection)
		&& attackMove.Target.CenterPosition == map.CenterOfCell(ground) && world.OrderGenerator is PwUnitOrderGenerator,
		"Ground confirm keeps the unqueued grouped move and leaves the mode");
	pending.Clear();
	world.Tick();
	Check(!world.Effects.Any(), "Ground confirm produces no actor feedback");

	Click(contextual, groundPoint);
	Check(pending.Count(o => o.OrderString == "Move" && o.Target.Type == TargetType.Terrain) == 2,
		"Contextual ground click moves both selected actors");
	pending.Clear();
	world.Tick();
	Check(!world.Effects.Any(), "Contextual ground click produces no actor feedback");

	ArmAttack();
	var offViewport = Sync.RunUnsynced(world, () => world.OrderGenerator.Order(world, enemy.Location,
		renderer.ScreenPxPosition(enemy.CenterPosition),
		new MouseInput(MouseInputEvent.Up, MouseButton.Left, enemyPoint, int2.Zero, Modifiers.None, 1)).Single());
	world.Tick();
	Check(offViewport.OrderString == "AttackMove" && offViewport.Target.Type == TargetType.Terrain && !world.Effects.Any(),
		"Cell-only input can still dispatch AttackMove without an actor overlay");
}

var third = Spawn("unit", local, new CPos(13, 16));
var west = ground + new CVec(-1, 0);
var north = ground + new CVec(0, -1);
AssertMoveSlots([partner, unit, third], [ground, north, west]);
AssertMoveSlots([third, unit, partner], [west, north, ground], Modifiers.Shift);
AssertMoveSlots([unit], [ground]);
Spawn("unit", local, west);
world.Tick();
AssertMoveSlots([partner, unit], [ground, north]);
AssertMoveSlots([partner, unit, third], [ground + new CVec(1, 0), north, ground]);
Actor[] workers = [unit, partner, third, Spawn("unit", local, new CPos(13, 15)), Spawn("unit", local, new CPos(12, 15))];
world.Tick();
world.TickRender(renderer);
foreach (var style in new[] { MouseControlStyle.Modern, MouseControlStyle.OtherRTS, MouseControlStyle.Classic })
{
	Game.Settings.Game.MouseControlStyle = style;
	foreach (var cell in new[] { ground, new CPos(11, 18) })
	{
		Drag(new CPos(11, 14), new CPos(15, 17));
		Check(world.Selection.Actors.ToHashSet().SetEquals(workers), $"{style}: drag selects five workers");
		var point = Point(map.CenterOfCell(cell));
		var hash = world.Selection.Hash;
		Click(MouseButton.Left, point);
		Check(world.Selection.Hash == hash && world.Selection.Actors.ToHashSet().SetEquals(workers),
			$"{style}: empty click at {cell} leaves five workers selected, got {world.Selection.Actors.Count}");
		if (style != MouseControlStyle.Classic)
		{
			Check(pending.Count == 0, $"{style}: selection click issues no order");
			Click(MouseButton.Right, point);
		}

		var moves = pending.Where(o => o.OrderString == "Move").ToArray();
		Check(moves.Length == 5 && moves.Select(o => o.Subject).ToHashSet().SetEquals(workers),
			$"{style}: all five workers receive the contextual move");
		pending.Clear();
	}
}

Game.Settings.Game.MouseControlStyle = MouseControlStyle.Modern;
Click(MouseButton.Left, Point(partner.CenterPosition));
Check(world.Selection.Actors.Single() == partner, "Clicking a unit replaces the group");
Drag(new CPos(19, 18), new CPos(21, 20));
Check(world.Selection.Actors.Count == 0, "Dragging an empty rectangle still clears the selection");
var house = Spawn("house", local, new CPos(20, 15));
world.Tick();
world.TickRender(renderer);
Click(MouseButton.Left, Point(house.CenterPosition));
Check(world.Selection.Actors.Single() == house, "The building can be selected");
Click(MouseButton.Left, bushPoint);
Check(world.Selection.Actors.Single() == house, "Clicking a berry bush keeps the building selected");
Click(MouseButton.Left, groundPoint);
Check(world.Selection.Actors.Count == 0, "An empty click still deselects a lone building");
Console.WriteLine("EMPTY_CLICK PASS");
world.Selection.Combine(world, selection, false, false);

void Drag(CPos start, CPos end)
{
	void Send(MouseInputEvent evt, CPos cell) =>
		Sync.RunUnsynced(world, () => viewport.HandleMouseInput(new MouseInput(evt, MouseButton.Left,
			Point(map.CenterOfCell(cell)), int2.Zero, Modifiers.None, 1)));

	Send(MouseInputEvent.Down, start);
	Send(MouseInputEvent.Move, end);
	Send(MouseInputEvent.Up, end);
}

void AssertMoveSlots(Actor[] subjects, CPos[] expected, Modifiers modifiers = Modifiers.None)
{
	world.Selection.Combine(world, subjects, false, false);
	Click(Game.Settings.Game.MouseControlStyle == MouseControlStyle.Modern ? MouseButton.Right : MouseButton.Left, groundPoint, modifiers);
	var moves = pending.Skip(1).ToArray();
	Check(pending[0].OrderString == "CreateGroup" && pending[0].ExtraActors.SequenceEqual(subjects)
		&& moves.Select(o => o.Subject).SequenceEqual(subjects)
		&& moves.All(o => o.OrderString == "Move" && o.Queued == modifiers.HasModifier(Modifiers.Shift))
		&& moves.All(o => o.ExtraData == (subjects.Length > 1 ? PwGroupMove.OwnSpot : 0))
		&& moves.Select(o => map.CellContaining(o.Target.CenterPosition)).SequenceEqual(expected),
		"Ground orders reserve reachable cells in stable slots and preserve the queue flag");
	pending.Clear();
}

local.Shroud.RemoveSource("recon");
world.Tick();
ArmAttack();
Check(AttackCursor(enemyPoint, "pw-attackmove-") == "attackmove", "An actor under fog doesn't reveal itself through the cursor");
Click(MouseButton.Left, enemyPoint);
world.Tick();
Check(pending.Single().OrderString == "AttackMove" && !world.Effects.Any(), "An actor under fog doesn't flash");
Log.Dispose();
Console.WriteLine("OPW41_TARGET_FEEDBACK_FOCUSED PASS");

Player Player(string name, bool nonCombatant = false) =>
	new(world, null, new PlayerReference { Name = name, Faction = "primitive", Color = Color.White, NonCombatant = nonCombatant }, world.SharedRandom);
Actor Spawn(string type, Player owner, CPos cell) => world.CreateActor(type, new TypeDictionary { new OwnerInit(owner), new LocationInit(cell) });
string AttackCursor(int2 point, string prefix)
{
	var frame = viewport.GetCursor(point);
	Check(Enumerable.Range(0, 8).Any(i => frame == prefix + i), $"Unexpected animated cursor {frame}");
	return (string)typeof(PwWorldInteractionControllerWidget).GetField("previousCursor", PrivateInstance).GetValue(viewport);
}

int2 Point(WPos position) => renderer.Viewport.WorldToViewPx(renderer.ScreenPxPosition(position));
void ArmAttack() => Sync.RunUnsynced(world, () => world.OrderGenerator = new PwAttackMoveOrderGenerator(world, selection));

void Click(MouseButton button, int2 position, Modifiers modifiers = Modifiers.None)
{
	var before = pending.Count;
	Send(MouseInputEvent.Down);
	Check(pending.Count == before && !world.Effects.Any(), "Mouse down alone has no order or pulse");
	Send(MouseInputEvent.Up);

	void Send(MouseInputEvent evt) =>
		Sync.RunUnsynced(world, () => viewport.HandleMouseInput(new MouseInput(evt, button, position, int2.Zero, modifiers, 1)));
}

void AssertActorOrders(string order, Actor target)
{
	var actorOrders = pending.Where(o => o.OrderString == order).ToArray();
	Check(pending.Count == 3 && pending[0].OrderString == "CreateGroup"
		&& actorOrders.Select(o => o.Subject).SequenceEqual(selection)
		&& actorOrders.All(o => !o.Queued && o.Target.Type == TargetType.Actor && o.Target.Actor == target),
		$"{order} preserves both subjects and the actor target");
	pending.Clear();
}

void AssertPulses(Actor actor, Color color)
{
	world.Tick();
	var effect = world.Effects.Single();
	for (var tick = 0; tick <= 10; tick++)
	{
		var overlay = effect.Render(renderer).OfType<SpriteRenderable>().ToArray();
		if (tick is < 4 or >= 7 and < 10)
			Check(overlay.Length == 1 && overlay[0].Pos == actor.CenterPosition && overlay[0].Tint == color.ToVector3()
				&& overlay[0].TintModifiers.HasFlag(TintModifiers.ReplaceColor), $"Overlay target and ink at tick {tick}");
		else
			Check(overlay.Length == 0, $"No overlay at tick {tick}");

		if (tick < 10)
			world.Tick();
	}

	Check(!world.Effects.Any(), "Both pulses expire");
}

static void Check(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}
