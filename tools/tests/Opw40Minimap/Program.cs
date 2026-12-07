using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.FileFormats;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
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

var installed = new InstalledMods([], [Path.Combine(mods, "minimap")]);
var loaded = (Dictionary<string, Assembly>)typeof(ObjectCreator).GetField("ResolvedAssemblies", PrivateStatic).GetValue(null);
foreach (var assembly in new[] { typeof(RadarWidget).Assembly, typeof(PwMinimapWidget).Assembly })
{
	using var stream = File.OpenRead(assembly.Location);
	loaded.Add(CryptoUtil.SHA1Hash(stream), assembly);
}

File.WriteAllBytes(Path.Combine(mods, "minimap", "tile.png"),
	new Png(Enumerable.Repeat((byte)255, 4 * 32 * 32).ToArray(), SpriteFrameType.Rgba32, 32, 32).Save());
using var mod = Game.ModData = new ModData(installed["minimap"], installed);
ChromeMetrics.Initialize(mod);
Game.Sound.Initialize(mod.SoundLoaders, mod.ModFiles);
FluentProvider.Initialize(mod.Manifest, mod.ModFiles);
Ui.Initialize(mod);

if (args.Length == 4)
{
	CheckP01Terrain(args[3], mods, mod);
	Log.Dispose();
	return;
}

var mapPath = Path.Combine(mods, "minimap", "maps", "fixture");
Directory.CreateDirectory(mapPath);
using var folder = new Folder(mapPath);
using (var template = new Map(mod, mod.DefaultTerrainInfo["TEST"], new Size(68, 68)))
{
	template.SetBounds(new PPos(2, 3), new PPos(65, 66));
	template.Categories = ["Campaign"];
	template.Save(folder);
}

var ground = new CPos(12, 20);
var upland = new CPos(13, 20);
var water = new CPos(14, 20);
var doodad = new CPos(15, 20);
var berry = new CPos(16, 20);
var home = new CPos(20, 20);
var hostile = new CPos(23, 20);
var localMobile = new CPos(26, 20);
var enemyMobile = new CPos(29, 20);
var wildlife = new CPos(32, 20);
var target = new CPos(53, 47);
var terrain = new byte[64 * 64 * 4];
for (var i = 3; i < terrain.Length; i += 4)
	terrain[i] = 255;
Swatch(ground, 74, 81, 16);
Swatch(upland, 49, 52, 8);
Swatch(water, 66, 85, 66);
Swatch(doodad, 74, 89, 24);
Swatch(berry, 74, 81, 16);
Swatch(hostile, 74, 81, 16);
Swatch(wildlife, 74, 81, 16);
folder.Update("map.png", new Png(terrain, SpriteFrameType.Rgba32, 64, 64).Save());
// The preview is synthetic. A terrain.bin entry selects the same terrain-preview path as conversion.
folder.Update("terrain.bin", "PWT1"u8.ToArray());

using var map = new Map(mod, folder);
map.Sequences.LoadSprites();
mod.MapCache.LoadMaps(mod);
using var manager = new OrderManager(new EchoConnection());
var world = (World)Activator.CreateInstance(typeof(World), PrivateInstance, null, [map, mod, manager, WorldType.Regular], null);
var local = AddPlayer("Local", Color.FromArgb(0xffe02020));
var remote = AddPlayer("Remote", Color.FromArgb(0xff20c020));
var neutral = AddPlayer("Creeps", Color.White, true);
world.SetPlayers([local, remote, neutral], local);
var renderer = (WorldRenderer)Activator.CreateInstance(typeof(WorldRenderer), PrivateInstance, null, [mod, world], null);
world.LoadComplete(renderer);
world.Tick();

Actor Spawn(string type, Player owner, CPos cell) =>
	world.CreateActor(type, [new OwnerInit(owner), new LocationInit(cell)]);

Spawn("doodad", neutral, doodad);
Spawn("bush", neutral, berry);
Spawn("house", local, home);
var enemyHouse = Spawn("house", remote, hostile);
var scout = Spawn("unit", local, localMobile);
var warrior = Spawn("unit", local, localMobile + new CVec(0, 3));
var enemy = Spawn("unit", remote, enemyMobile);
Spawn("unit", neutral, wildlife);

var ui = mod.WidgetLoader.LoadWidget(new WidgetArgs
{
	{ "modData", mod }, { "world", world }, { "worldRenderer", renderer },
}, Ui.Root, "MINIMAP_FIXTURE");
var radar = ui.Get<RadarWidget>("RADAR");
var minimap = radar.Get<PwMinimapWidget>("PW_MINIMAP");
var overlay = ui.Get<ExposureRadarWidget>("EXPOSURE_RADAR");
var shroud = local.Shroud;
var projection = map.ProjectedCells.Where(c => c.V >= 19 && c.V <= 24).Append((PPos)target.ToMPos(map)).ToArray();
Check(radar.ColorFog == 0, "HUD delegates fog brightness for its radar instance");
for (var i = 0; i <= radar.AnimationLength; i++)
	radar.TickOuter();
var rect = minimap.EventBounds;
Check(rect.X == 339 && rect.Y >= 450 && rect.Width == 118 && rect.Height == 118, "Map fits the existing 118 x 127 radar aperture");
Check(Ink(ground) == 0xff000000, "Unexplored ground is black");

shroud.AddSource("recon", Shroud.SourceType.Visibility, projection);
Refresh();
Pixel(ground, 74, 81, 16, "ground");
Pixel(upland, 49, 52, 8, "upland overlay");
Pixel(water, 66, 85, 66, "shore water");
Pixel(doodad, 74, 89, 24, "doodad uses terrain");
Pixel(berry, 16, 146, 255, "berry blue");
Pixel(home, 0, 190, 16, "local building dark green");
Pixel(hostile, 239, 56, 33, "hostile building red-orange");
Pixel(hostile + new CVec(1, 0), 239, 56, 33, "hostile footprint spans its occupied cells");
Stamp(localMobile, 0, 251, 16, "local mobile bright green");
Stamp(enemyMobile, 239, 81, 41, "hostile mobile red-orange");
Stamp(wildlife, 132, 134, 132, "wildlife gray");

shroud.RemoveSource("recon");
Refresh();
Pixel(ground, 33, 40, 8, "ground in fog");
Pixel(upland, 24, 24, 0, "upland overlay in fog");
Pixel(water, 33, 40, 33, "shore in fog");
Pixel(doodad, 33, 44, 8, "doodad terrain in fog");
Pixel(berry, 33, 40, 8, "berry retains engine visibility rule in fog");
Pixel(hostile, 115, 28, 16, "remembered hostile footprint");
Pixel(wildlife, 33, 40, 8, "hidden mobile leaves terrain only");
enemyHouse.Dispose();
Refresh();
Pixel(hostile, 115, 28, 16, "destruction in fog preserves the last seen footprint");
shroud.AddSource("return", Shroud.SourceType.Visibility, projection);
Refresh();
Pixel(hostile, 74, 81, 16, "reveal clears the stale footprint");
Console.WriteLine("Palette: shroud, surveyed terrain, fog channels, berry, doodad, building memory and 2x2 mobiles");

var spriteRenderer = Game.Renderer.SpriteRenderer;
var vertexCount = Field<SpriteRenderer>("vertexCount");
var vertices = Field<SpriteRenderer>("vertices");
var worldTick = typeof(World).GetProperty(nameof(World.WorldTick));
var drawAttackMarkers = typeof(ExposureRadarWidget).GetMethod("DrawAttackMarkers", PrivateInstance,
	[typeof(Rectangle), typeof(float), typeof(long)]);
const long markerEndpoint = 5683 * TimeSpan.TicksPerMillisecond;
var start = world.WorldTick;
scout.InflictDamage(enemy, new Damage(1));
Check(RingVertices(0, 3, 25).Length == 48, "Damage starts a three-outline radar blink");
RingVertices(1, 3, 25);
RingVertices(2, 3, 23);
RingVertices(4, 3, 21);
RingVertices(6, 3, 19);
RingVertices(8, 3, 17);
RingVertices(10, 3, 15);
RingVertices(12, 2, 13);
RingVertices(14, 1, 11);
RingVertices(16, 3, 25);
for (var phase = 9; phase < 80; phase++)
{
	var frame = phase % 8;
	RingVertices(phase * 2, Math.Min(3, 8 - frame), 25 - 2 * frame);
}

RingVertices(160, 1, 11);
RingVertices(160, 0, 0, markerEndpoint + 1);
RingVertices(161, 0, 0);
worldTick.SetValue(world, start);
Console.WriteLine("Attack blink: damage-triggered geometry, inks, eight-phase wrap and retirement");

var pending = (List<Order>)Field<OrderManager>("localOrders").GetValue(manager);
foreach (var selection in new[] { new[] { scout }, new[] { scout, warrior } })
{
	world.Selection.Combine(world, selection, false, false);
	renderer.Viewport.Center(map.CenterOfCell(localMobile));
	var before = renderer.Viewport.CenterLocation;
	pending.Clear();
	Click(MouseButton.Left);
	Check(pending.Count == 0 && renderer.Viewport.CenterLocation != before
		&& map.CellContaining(renderer.Viewport.CenterPosition) == target && world.OrderGenerator is PwUnitOrderGenerator,
		$"Default left pans from {before} to {target}: got {renderer.Viewport.CenterLocation}, "
		+ $"cell {map.CellContaining(renderer.Viewport.CenterPosition)}, {pending.Count} orders");

	renderer.Viewport.Center(map.CenterOfCell(localMobile));
	before = renderer.Viewport.CenterLocation;
	Click(MouseButton.Right);
	var move = pending.Where(o => o.OrderString == "Move").ToArray();
	Check(move.Select(o => o.Subject).SequenceEqual(selection) && move.All(TargetsCell) && pending.Count == selection.Length + 1,
		"Default right queues a real cell-targeted Move for each selected unit");
	Check(renderer.Viewport.CenterLocation == before && world.OrderGenerator is PwUnitOrderGenerator, "Move preserves camera and mode");
	pending.Clear();

	ArmAttack();
	Click(MouseButton.Left);
	var attack = pending.Single();
	Check(attack.OrderString == "AttackMove" && attack.GroupedActors.SequenceEqual(selection) && TargetsCell(attack)
		&& world.OrderGenerator is PwUnitOrderGenerator && renderer.Viewport.CenterLocation == before,
		"Attack left queues the grouped cell-targeted AttackMove and leaves targeting mode");
	pending.Clear();

	ArmAttack();
	Click(MouseButton.Right);
	Check(pending.Count == 0 && world.OrderGenerator is PwUnitOrderGenerator
		&& renderer.Viewport.CenterLocation == before && world.Selection.Actors.SequenceEqual(selection),
		"Attack right cancels without moving, changing selection or issuing orders");
	Console.WriteLine($"Orders: four click cases with {selection.Length} selected");

	void ArmAttack() => Sync.RunUnsynced(world, () => world.OrderGenerator = new PwAttackMoveOrderGenerator(world, selection));
}

Log.Dispose();
Console.WriteLine("OPW40_MINIMAP_FOCUSED PASS");

void Swatch(CPos cell, byte r, byte g, byte b)
{
	var offset = 4 * ((cell.Y - 3) * 64 + cell.X - 2);
	(terrain[offset], terrain[offset + 1], terrain[offset + 2]) = (r, g, b);
}

Player AddPlayer(string name, Color color, bool nonCombatant = false) =>
	new(world, null, new PlayerReference { Name = name, Faction = "primitive", Color = color, NonCombatant = nonCombatant }, world.SharedRandom);

void Refresh()
{
	world.Tick();
	radar.TickOuter();
}

uint Ink(CPos cell)
{
	var sheet = (Sheet)Field<RadarWidget>("radarSheet").GetValue(radar);
	return BitConverter.ToUInt32(sheet.GetData(), 4 * ((cell.Y + map.MapSize.Height) * sheet.Size.Width + cell.X));
}

void Pixel(CPos cell, int r, int g, int b, string label)
{
	var actual = Ink(cell);
	var expected = Color.FromArgb(r, g, b).ToArgb();
	Check(actual == expected, $"{label}: expected {expected:x8}, got {actual:x8}");
}

void Stamp(CPos cell, int r, int g, int b, string label)
{
	for (var y = 0; y < 2; y++)
		for (var x = 0; x < 2; x++)
			Pixel(cell + new CVec(x, y), r, g, b, label);
}

Vertex[] RingVertices(int age, int rings, int width, long? presentationTime = null)
{
	Game.Renderer.Flush();
	worldTick.SetValue(world, start + age);
	var mapRect = (Rectangle)Field<RadarWidget>("mapRect").GetValue(radar);
	var pixel = (float)Field<RadarWidget>("previewScale").GetValue(radar);
	drawAttackMarkers.Invoke(overlay, [mapRect, pixel, presentationTime ?? age * markerEndpoint / 160]);
	var count = (int)vertexCount.GetValue(spriteRenderer);
	Check(count == rings * 16, $"Blink age {age} emits the expected number of outlines");
	var drawn = ((Vertex[])vertices.GetValue(spriteRenderer)).Take(count).ToArray();
	if (rings == 0)
		return drawn;

	var center = (rect.Location + new int2((int)((localMobile.X - 2) * pixel), (int)((localMobile.Y - 3) * pixel))).ToVector2();
	center += new System.Numerics.Vector2(0.5f);
	var inks = new[] { Color.FromArgb(156, 4, 0), Color.Red, Color.FromArgb(255, 97, 8) };
	for (var i = 0; i < rings; i++)
	{
		var ring = drawn.Skip(16 * i).Take(16).ToArray();
		var half = (width - 2 * i) / 2f;
		Check(Math.Abs(ring.Min(v => v.X) - (center.X - half)) < 0.01f
			&& Math.Abs(ring.Max(v => v.X) - (center.X + half)) < 0.01f
			&& Math.Abs(ring.Min(v => v.Y) - (center.Y - half)) < 0.01f
			&& Math.Abs(ring.Max(v => v.Y) - (center.Y + half)) < 0.01f,
			$"Blink age {age}, ring {i}: expected center {center} and half-width {half}, got "
			+ $"({ring.Min(v => v.X)}, {ring.Min(v => v.Y)}) to ({ring.Max(v => v.X)}, {ring.Max(v => v.Y)})");
		var ink = inks[i].ToVector4();
		Check(ring.All(v => v.S == ink.X && v.T == ink.Y && v.U == ink.Z && v.V == ink.W), "Blink inks match RGB565 swatches");
	}

	return drawn;
}

void Click(MouseButton button)
{
	var position = rect.Location + new int2((int)Math.Round((target.X - 2 + 0.5f) * rect.Width / 64),
		(int)Math.Round((target.Y - 3 + 0.5f) * rect.Height / 64));
	var before = pending.Count;
	Send(MouseInputEvent.Down);
	Check(pending.Count == before, "Press alone queues no order");
	Send(MouseInputEvent.Up);

	void Send(MouseInputEvent evt)
	{
		var mi = new MouseInput(evt, button, position, int2.Zero, Modifiers.None, 1);
		Check(Sync.RunUnsynced(world, () => Ui.HandleInput(mi)), $"HUD handles {button} {evt}");
	}
}

bool TargetsCell(Order order) => order.Target.Type == TargetType.Terrain && order.Target.CenterPosition == map.CenterOfCell(target);

static FieldInfo Field<T>(string name) => typeof(T).GetField(name, PrivateInstance);

static void Check(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}
