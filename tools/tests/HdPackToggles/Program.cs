using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Primitives;
using OpenRA.Support;
using OpenRA.Widgets;

var (checkout, fixture, installed) = (args[0], args[1], args[2]);
Log.AddChannel("debug", null);

const string Unit = "units/primitive-soldier.png";
const string Building = "units/primitive-house.png";
const string Doodad = "objects/doodad-jungle-00.png";
const string Effect = "effects/weapon-poison-arrow.png";
const string Portrait = "chrome/portraits.png";
const string LargePortrait = "chrome/portraits-large.png";
const string OtherChrome = "chrome/briefing.png";
const string Oversized = "units/wild-picatyrano.png";
var controls = new Dictionary<string, string>
{
	["HD_UNITS"] = Unit, ["HD_BUILDINGS"] = Building, ["HD_DOODADS"] = Doodad, ["HD_PORTRAITS"] = Portrait
};
var indexed = PngBytes(4, 4, 0, new() { ["Frame[0]"] = "1,1,2,2;1,-2" });
var uniform = PngBytes(4, 4, 0, new() { ["FrameSize"] = "2,2", ["FrameAmount"] = "4" });
var hd = PngBytes(16, 16, 64);
var paths = new[] { Unit, Building, Doodad, Effect, Portrait, LargePortrait, OtherChrome, Oversized };
var input = paths.ToDictionary(p => p, p => p == Portrait || p == LargePortrait ? uniform : indexed);
foreach (var path in paths)
	Write(Path.Combine(fixture, "hd", path), hd);
var manifest = JsonSerializer.SerializeToUtf8Bytes(new
{
	assets = paths.Select(path => new { path, input_sha256 = Hash(input[path]), sha256 = Hash(hd) })
});
var pins = JsonSerializer.SerializeToUtf8Bytes(new
{
	records = paths.Select(path => new
	{
		path, sha256 = Hash(input[path]), png_layout = input[path] == uniform ? "uniform-frames" : "indexed-frames",
		width = path == Oversized ? 8192 : 4, height = path == Oversized ? 8192 : 4
	})
});
Write(Path.Combine(fixture, "hd", "manifest.json"), manifest);
Write(Path.Combine(fixture, "player-opw24-png-inputs.json"), pins);

Require(PwHdSettings.PackRoot(fixture, null) == Path.Combine(fixture, "Content", "pw-hd"), "Default install location");
Require(PwHdSettings.PackRoot(fixture, installed) == installed, "Environment location override");
Require(PwHdPack.TryOpen(fixture, Hash(pins), Hash(pins)) == null, "Rejected manifest digest");
Require(PwHdPack.TryOpen(fixture, Hash(manifest), Hash(manifest)) == null, "Rejected input list digest");
var partial = Path.Combine(fixture, "partial");
Write(Path.Combine(partial, "hd", "manifest.json"), manifest);
Require(PwHdPack.TryOpen(partial, Hash(manifest), Hash(pins)) == null, "Partial install rejected");
Write(Path.Combine(partial, "player-opw24-png-inputs.json"), pins);
var metadataOnly = new PwPngSheetLoader(new(() => PwHdPack.TryOpen(partial, Hash(manifest), Hash(pins))), new PwHdSettings(), false);
Require(metadataOnly.AvailableCategories == PwHdCategory.None, "Metadata-only install has no available categories");
Write(Path.Combine(partial, "hd", Building), hd);
var buildingsOnly = new PwPngSheetLoader(new(() => PwHdPack.TryOpen(partial, Hash(manifest), Hash(pins))), new PwHdSettings(), true);
var partialPanel = BuildPanel();
PwHdSettingsLogic.BindPanel(partialPanel, buildingsOnly, new PwHdSettings(), new GraphicSettings());
Require(!partialPanel.Get<CheckboxWidget>("HD_BUILDINGS").IsDisabled() && partialPanel.Get<CheckboxWidget>("HD_UNITS").IsDisabled(), "Partial payload UI availability");
var openSettings = new PwHdSettings { Mode = PwHdMode.Enabled };
var absent = new PwPngSheetLoader(new(() => PwHdPack.TryOpen(Path.Combine(fixture, "absent"))), openSettings, false);
Require(Route(absent, Unit) == 1f, "Absent pack falls back to standard art");
var absentPanel = BuildPanel();
var absentGraphics = new GraphicSettings();
var absentApply = PwHdSettingsLogic.BindPanel(absentPanel, absent, openSettings, absentGraphics);
Require(absentPanel.Children.OfType<CheckboxWidget>().All(w => w.IsDisabled() && !w.IsChecked()), "Absent controls disabled");
Require(absentPanel.Get("HD_PACK_UNAVAILABLE").IsVisible() && !absentPanel.Get("HD_PACK_RESTART").IsVisible(), "Absent note");
PwHdSettingsLogic.Reset(absent, openSettings, absentGraphics);
Require(!absentApply() && openSettings.Mode == PwHdMode.Enabled, "Absent preferences retained");

var settingsFile = Path.Combine(fixture, "settings.yaml");
var settings = new Settings(settingsFile, new Arguments());
var preference = PwHdSettings.Current(settings);
var startup = Loader(preference);
Require(paths.All(p => Route(startup, p) == 1f), "Initially off with an installed pack");
Require(Route(Loader(new PwHdSettings(), true), Unit) == 0.5f, "Existing environment opt-in");
Require(Route(Loader(new PwHdSettings { Mode = PwHdMode.Disabled }, true), Unit) == 1f, "Explicit off overrides environment opt-in");
var panel = BuildPanel();
var apply = PwHdSettingsLogic.BindPanel(panel, startup, preference, settings.Graphics);
var global = panel.Get<CheckboxWidget>("HD_ENABLED");
Require(!global.IsDisabled() && !global.IsChecked() && controls.Keys.All(id => panel.Get<CheckboxWidget>(id).IsDisabled()), "Installed/off controls");
Require(!apply() && panel.Get("HD_PACK_RESTART").IsVisible() && !panel.Get("HD_PACK_UNAVAILABLE").IsVisible(), "Installed restart guidance");
global.OnClick();
Require(global.IsChecked() && settings.Graphics.HighResolutionWorldRendering && apply(), "Enable requests restart and compositor");
Require(controls.Keys.All(id => !panel.Get<CheckboxWidget>(id).IsDisabled() && panel.Get<CheckboxWidget>(id).IsChecked()), "Installed/on controls");
Require(Route(startup, Unit) == 1f, "Changing the option does not change the running loader");
settings.Save();
var saved = new Settings(settingsFile, new Arguments());
var savedPreferences = PwHdSettings.Current(saved);
var restarted = Loader(savedPreferences, startupCompositorEnabled: saved.Graphics.HighResolutionWorldRendering);
Require(saved.Graphics.HighResolutionWorldRendering && paths.Except([OtherChrome, Oversized]).All(p => Route(restarted, p) == 0.5f), "Saved on at next startup");
Require(Route(restarted, OtherChrome) == 1f && Route(restarted, Oversized) == 1f, "Unrelated chrome and memory cap");
Require(Route(restarted, Unit, PngBytes(4, 4, 1)) == 1f, "Converted PNG digest fallback");
var output = Path.Combine(fixture, "hd", Doodad);
File.Delete(output);
Require(Route(restarted, Doodad) == 1f, "Missing output fallback");
Write(output, indexed);
Require(Route(restarted, Doodad) == 1f, "Output digest fallback");
Write(output, hd);

var portrait = Frames(restarted, "content|" + LargePortrait, uniform);
Require(portrait.Length == 4 && portrait[0].Size == new Size(4, 4) && portrait[0].TextureScale == 0.5f, "Portrait logical geometry");
Require(portrait.Select(f => f.Data[0]).SequenceEqual(new byte[] { 64, 72, 144, 152 }), "Uniform frame row and column sampling");
var unit = Frames(restarted, "content|" + Unit, indexed).Single();
Require(unit.Size == new Size(4, 4) && unit.Offset.X == 1 && unit.Offset.Y == -2, "Indexed frame logical geometry and offset");

var activePanel = BuildPanel();
var activeApply = PwHdSettingsLogic.BindPanel(activePanel, restarted, savedPreferences, saved.Graphics);
foreach (var (id, path) in controls)
{
	var box = activePanel.Get<CheckboxWidget>(id);
	box.OnClick();
	Require(!box.IsChecked() && activeApply() && Route(restarted, path) == 0.5f, $"{id} waits for restart");
	var next = Loader(savedPreferences);
	Require(Route(next, path) == 1f && controls.Values.Where(p => p != path).All(p => Route(next, p) == 0.5f), $"{id} routes independently");
	Require(Route(next, LargePortrait) == (id == "HD_PORTRAITS" ? 1f : 0.5f) && Route(next, Effect) == 0.5f, $"{id} secondary routes");
	box.OnClick();
	Require(!activeApply(), $"{id} reverting restores the original selection");
}
activePanel.Get<CheckboxWidget>("HD_BUILDINGS").OnClick();
saved.Save();
var mixed = new Settings(settingsFile, new Arguments());
Require(Route(Loader(PwHdSettings.Current(mixed)), Building) == 1f, "Category survives settings reload");
activePanel.Get<CheckboxWidget>("HD_ENABLED").OnClick();
Require(!saved.Graphics.HighResolutionWorldRendering && activeApply(), "Global off disables the compositor on restart");
saved.Save();
var off = new Settings(settingsFile, new Arguments());
Require(paths.All(p => Route(Loader(PwHdSettings.Current(off)), p) == 1f), "Saved global off takes effect at startup");
PwHdSettingsLogic.Reset(restarted, savedPreferences, saved.Graphics);
Require(savedPreferences.Mode == PwHdMode.Legacy && savedPreferences.Buildings, "Reset restores defaults");

Environment.SetEnvironmentVariable("OPENPW_HD_PACK", installed);
Platform.OverrideSupportDir(fixture);
Game.Settings = new Settings(settingsFile, new Arguments());
var production = new PwPngSheetLoader();
Require(production.LegacyOptIn && production.StartupCategories == PwHdCategory.None &&
	production.AvailableCategories.HasFlag(PwHdCategory.Portraits) && Route(production, Unit) == 1f, "Production constructor uses saved off and installed release metadata");
Game.Settings = new Settings(settingsFile, new Arguments("HdPack.Mode=Enabled", "HdPack.Units=False"));
production = new PwPngSheetLoader();
Require(production.StartupCategories.HasFlag(PwHdCategory.Effects) &&
	(production.StartupCategories & (PwHdCategory.Units | PwHdCategory.Buildings)) == PwHdCategory.None,
	"Production constructor applies startup arguments and retains the saved building choice");

var pinned = PwHdPack.TryOpen(installed) ?? throw new InvalidOperationException("Installed input pair failed the release pins");
var counts = pinned.Entries.Values.GroupBy(e => e.Category).ToDictionary(g => g.Key, g => g.Count());
Require(counts.Count == 5 && counts[PwHdCategory.Units] == 61 && counts[PwHdCategory.Buildings] == 44 &&
	counts[PwHdCategory.Doodads] == 44 && counts[PwHdCategory.Portraits] == 2 && counts[PwHdCategory.Effects] == 57, "Release category eligibility");
foreach (var path in new[] { Portrait, LargePortrait })
{
	Require(pinned.TryResolve(path, out var file, out var pin) && pin.Uniform, $"Release portrait pin {path}");
	var header = new byte[26];
	using var stream = File.OpenRead(file);
	stream.ReadExactly(header);
	Require(BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16)) == pin.Size.Width &&
		BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20)) == pin.Size.Height && header[24] == 8 && header[25] == 6, $"Release portrait IHDR {path}");
}

var sequences = Path.Combine(checkout, "mods", "pw", "sequences");
var known = new[] { "demon", "elf", "primitive", "tyrano", "wild" }
	.SelectMany(race => MiniYaml.FromFile(Path.Combine(sequences, race + ".yaml")))
	.ToDictionary(node => node.Value.NodeWithKey("Defaults").Value.NodeWithKey("Filename").Value.Value,
		node => int.Parse(node.Value.NodeWithKey("icon").Value.NodeWithKey("Start").Value.Value, CultureInfo.InvariantCulture));
using var releaseInputs = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(installed, "player-opw24-png-inputs.json")));
var releasePaths = releaseInputs.RootElement.GetProperty("records").EnumerateArray().Select(p => p.GetProperty("path").GetString()).ToHashSet();
Require(known.Count == 119 && releasePaths.Where(p => p.StartsWith("units/", StringComparison.Ordinal)).ToHashSet().SetEquals(known.Keys), "Released actor sheet inventory");
foreach (var (path, slot) in known)
	Require(PwHdPack.Category(path) == (slot >= 96 ? PwHdCategory.Buildings : PwHdCategory.Units), $"CHR category {path}");
var objects = MiniYaml.FromFile(Path.Combine(sequences, "objects.yaml")).SelectMany(actor => actor.Value.Nodes)
	.SelectMany(seq => seq.Value.Nodes).Where(field => field.Key == "Filename" && field.Value.Value.StartsWith("objects/", StringComparison.Ordinal))
	.Select(field => field.Value.Value).ToHashSet();
Require(objects.Count == 44 && releasePaths.Where(p => p.StartsWith("objects/", StringComparison.Ordinal)).ToHashSet().SetEquals(objects), "Released object sheet inventory");
var missing = releasePaths.Where(p => PwHdPack.Category(p) != PwHdCategory.None && !pinned.Entries.ContainsKey(p)).Order(StringComparer.Ordinal).ToArray();
Require(missing.Length == 14 && missing.All(p => PwHdPack.Category(p) == PwHdCategory.Units), "Only 14 oversized unit sheets excluded");
foreach (var (category, count) in counts.OrderBy(p => p.Key))
	Console.WriteLine($"{category}: {count}");
Console.WriteLine($"Size cap: {string.Join(", ", missing)}");
Log.Dispose();
Console.WriteLine("OPW40_HD_PACK_TOGGLES_FOCUSED PASS");

PwPngSheetLoader Loader(PwHdSettings config, bool legacyOptIn = false, bool startupCompositorEnabled = false) =>
	new(new(() => PwHdPack.TryOpen(fixture, Hash(manifest), Hash(pins))), config, legacyOptIn, startupCompositorEnabled);

float Route(PwPngSheetLoader loader, string path, byte[] bytes = null) => Frames(loader, path, bytes ?? input[path])[0].TextureScale;

static ISpriteFrame[] Frames(PwPngSheetLoader loader, string path, byte[] bytes)
{
	using var stream = new MemoryStream(bytes);
	Require(loader.TryParseSprite(stream, path, out var frames, out _), $"Authored sheet {path} parsed");
	return frames;
}

Widget BuildPanel()
{
	var layout = MiniYaml.FromFile(Path.Combine(checkout, "mods", "pw", "chrome", "layouts", "settings-hd.yaml")).Single();
	var panel = new ContainerWidget();
	foreach (var node in layout.Value.NodeWithKey("Children").Value.Nodes)
	{
		var key = node.Key.Split('@');
		// Exercise the engine widget delegates without a renderer or any input sent to the desktop.
		var widget = key[0] == "Checkbox" ? (Widget)RuntimeHelpers.GetUninitializedObject(typeof(CheckboxWidget)) : new ContainerWidget();
		if (widget is CheckboxWidget)
			typeof(Widget).GetField(nameof(Widget.Children)).SetValue(widget, new List<Widget>());
		widget.Id = key[1];
		panel.AddChild(widget);
	}
	return panel;
}

static void Require(bool result, string message)
{
	if (!result)
		throw new InvalidOperationException(message);
}

static byte[] PngBytes(int width, int height, int phase, Dictionary<string, string> metadata = null)
{
	var pixels = new byte[width * height * 4];
	for (var y = 0; y < height; y++)
		for (var x = 0; x < width; x++)
		{
			var i = (y * width + x) * 4;
			pixels[i] = (byte)(phase + x + 10 * y);
			pixels[i + 3] = 255;
		}
	return new Png(pixels, SpriteFrameType.Rgba32, width, height, embeddedData: metadata).Save();
}

static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

static void Write(string path, byte[] bytes)
{
	Directory.CreateDirectory(Path.GetDirectoryName(path));
	File.WriteAllBytes(path, bytes);
}
