using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using OpenRA;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Radar;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.AssetInstaller;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Widgets;

public static class StartupHook
{
	const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
	static readonly string Output = Environment.GetEnvironmentVariable("OPW_TEAM_TRACE");
	static readonly string Skirmish = Environment.GetEnvironmentVariable("OPW_TEAM_SKIRMISH");

	public static void Initialize()
	{
		Game.AfterGameStart += () =>
		{
			var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			if (renderer.World.Type == WorldType.Regular)
				Game.RunAfterDelay(1300, () => StartCapture(renderer));
			else if (!string.IsNullOrEmpty(Skirmish))
				Game.RunAfterDelay(100, StartSkirmish);
		};
	}

	static void StartSkirmish()
	{
		var map = Game.ModData.MapCache.Single(m => Path.GetFileName(m.Path) == Skirmish);
		Game.CreateAndStartLocalServer(map.Uid,
		[
			Order.Command("slot_bot Multi1 0 easy"),
			Order.Command("faction 0 primitive"),
			Order.Command("faction 1 primitive"),
			Order.Command("color 0 ef881c"),
			Order.Command("color 1 4879da"),
			Order.Command($"state {Session.ClientState.Ready}"),
		]);
	}

	// The mod's widget is loaded in a separate assembly context from this startup hook.
	static Widget Briefing() => Ui.Root.Children.SingleOrDefault(w => w.GetType().Name == "PwBriefingWidget");

	static void StartCapture(WorldRenderer renderer)
	{
		if (!string.IsNullOrEmpty(Skirmish))
		{
			Prepare(renderer);
			return;
		}

		if (Briefing() is not { } briefing)
		{
			Game.RunAfterDelay(200, () => StartCapture(renderer));
			return;
		}

		briefing.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = Keycode.ESCAPE });
		Game.RunAfterDelay(600, () => Prepare(renderer));
	}

	static void Prepare(WorldRenderer renderer)
	{
		var world = renderer.World;
		var campaign = world.Map.Categories.Contains("Campaign");
		Check(campaign == string.IsNullOrEmpty(Skirmish), "expected the requested map category");
		Check(Briefing() == null && !world.Paused, "briefing closed before gameplay capture");

		var local = world.LocalPlayer;
		var remote = world.Players.Single(p => p != local && !p.NonCombatant && !p.Spectating);
		Check(campaign || remote.IsBot, "remote skirmish owner is a lobby bot");
		Check(campaign || (Player.GetColor(local).ToArgb() == 0xffef881cu && Player.GetColor(remote).ToArgb() == 0xff4879dau),
			"skirmish owners have the requested distinct lobby colors");
		local.Shroud.Disabled = true;
		var localUnit = ActorFor(local, false);
		var remoteUnit = ActorFor(remote, false);
		var localBuilding = ActorFor(local, true);
		var remoteBuilding = ActorFor(remote, true);
		// Keep both views and the radar sample on one live campaign tick. Nearby workers
		// can otherwise walk over the skeleton's entire 2x2 marker during the captures.
		var captureTick = world.WorldTick;
		if (campaign)
			world.SetLocalPauseState(true);

		renderer.Viewport.Center(localUnit.CenterPosition);
		Game.RunAfterDelay(600, () =>
		{
			Game.Renderer.SaveScreenshot(Path.Combine(Output, "local.png"));
			renderer.Viewport.Center(remoteUnit.CenterPosition);
			Game.RunAfterDelay(600, () =>
			{
				Game.Renderer.SaveScreenshot(Path.Combine(Output, "remote.png"));
				if (campaign)
				{
					Check(world.WorldTick == captureTick, "campaign views and radar share one tick");
					CheckArchives();
				}

				Capture(renderer, campaign, [localUnit, remoteUnit, localBuilding, remoteBuilding]);
				if (campaign)
					world.SetLocalPauseState(false);
			});
		});

		Actor ActorFor(Player owner, bool building) => world.Actors.First(a =>
			a.Owner == owner && a.IsInWorld && !a.IsDead && a.Info.HasTraitInfo<AppearsOnRadarInfo>()
			&& a.Info.HasTraitInfo<RenderSpritesInfo>() && a.Info.HasTraitInfo<BuildingInfo>() == building
			&& (building || a.Info.HasTraitInfo<MobileInfo>()));
	}

	static void Capture(WorldRenderer renderer, bool campaign, Actor[] actors)
	{
		var minimap = Ui.Root.Get("PW_MINIMAP");
		var radar = (RadarWidget)minimap.Parent;
		var pixels = MemoryMarshal.Cast<byte, uint>(Field<byte[]>(radar, "radarData"));
		var stride = Field<Sheet>(radar, "radarSheet").Size.Width;
		var world = renderer.World;
		var swatches = new List<Swatch>();
		var samples = new List<object>();
		for (var i = 0; i < actors.Length; i++)
		{
			var actor = actors[i];
			var paletteName = "player" + actor.Owner.InternalName;
			var renderable = actor.Trait<RenderSprites>().Render(actor, renderer).OfType<SpriteRenderable>().First();
			Check(renderable.Palette?.Name == paletteName && renderable.Palette.HasColorShift, actor.Info.Name + " actor palette");
			var sprite = Field<Sprite>(renderable, "sprite");
			Check(sprite.Channel == TextureChannel.RGBA, actor.Info.Name + " RGBA sprite");
			var ownerColor = Player.GetColor(actor.Owner);
			var anchor = campaign ? (i % 2 == 0 ? 0xfff7b229u : 0xffef5129u) : ownerColor.ToArgb();
			var checkColor = Color.FromArgb(anchor);
			var shifts = Field<float[]>(Field<HardwarePalette>(renderer, "palette"), "colorShiftBuffer");
			var shift = shifts.Skip(renderable.Palette.TextureIndex * 8).Take(8).ToArray();
			var (r, g, b) = checkColor.ToLinear();
			var (h, s, v) = Color.RgbToHsv(r, g, b);
			Check(MathF.Abs(h - shift[4] - 0.837f) < 0.00001f &&
				MathF.Abs(s - shift[5] - 1) < 0.00001f && MathF.Abs(v - shift[6]) < 0.00001f, actor.Info.Name + " owner color shift");

			var signature = new List<(CPos Cell, Color Color)>();
			actor.Trait<IRadarSignature>().PopulateRadarSignatureCells(actor, signature);
			var building = i >= 2;
			var uv = (building ? signature[0].Cell : world.Map.CellContaining(actor.CenterPosition)).ToMPos(world.Map);
			var ink = pixels[(world.Map.MapSize.Height + uv.V) * stride + uv.U];
			var expected = i % 2 == 0 ? (building ? 0xff00be10u : 0xff00fb10u)
				: campaign ? (building ? 0xffef3821u : 0xffef5129u) : anchor;
			Check(ink == expected, $"{actor.Info.Name} radar marker at {uv}, {ink:x8} expected {expected:x8}");
			samples.Add(new { actor.Info.Name, Owner = actor.Owner.InternalName, SpriteColor = anchor, Ink = ink, Cell = new[] { uv.U, uv.V }, shift });

			// Draw each actual actor sprite with its palette and a control using the same texture.
			swatches.Add(new Swatch(new Sprite(sprite.Sheet, sprite.Bounds, sprite.Channel, sprite.TextureScale), renderable.Palette,
				20 + 300 * i, 30));
		}

		Ui.Root.AddChild(new SwatchWidget(swatches));
		Game.RunAfterDelay(450, () =>
		{
			Game.Renderer.SaveScreenshot(Path.Combine(Output, "swatches.png"));
			File.WriteAllText(Path.Combine(Output, "state.json"), JsonSerializer.Serialize(new
			{
				world.WorldTick, Campaign = campaign, Samples = samples,
				Swatches = swatches.Select(w => new { w.X, w.Y, Width = (int)w.Sprite.Size.X, Height = (int)w.Sprite.Size.Y })
			}));
		});
	}

	static void CheckArchives()
	{
		var sources = Environment.GetEnvironmentVariable("OPW_TEAM_ARCHIVES").Split(Path.PathSeparator);
		var loader = Game.ModData.SpriteLoaders.Single(l => l.GetType().Name == "PwPngSheetLoader");
		CheckArchives(loader, sources);
	}

	internal static void CheckArchives(ISpriteLoader loader, IEnumerable<string> sources)
	{
		foreach (var path in sources)
		{
			var archive = new TrcArchive(path);
			var checkedColors = 0;
			var changed = 0;
			foreach (var entry in archive.Entries)
			{
				var data = archive.Read(entry.Index);
				if (data.Length < ChrFile.RecordSize + 0x400)
					continue;

				var chr = new ChrFile(data);
				var used = chr.Frames.SelectMany(g => g).SelectMany(f => f.Pixels).ToHashSet();
				var frame = new ChrFile.Frame { Width = 256, Height = 1, Pixels = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray() };
				var colors = Units.ConvertPalette(chr.Palette);
				using var sheet = new MemoryStream(Units.Sheet([(frame, false)], colors));
				Check(loader.TryParseSprite(sheet, "units/opw41-probe.png", out var frames, out _), "unit sprite sheet loader");
				var rgba = frames.Single().Data;
				foreach (var i in used)
				{
					var offset = 4 * i;
					var color = Color.FromArgb(rgba[offset + 3], rgba[offset], rgba[offset + 1], rgba[offset + 2]);
					var (r, g, b) = rgba[offset + 3] == 0 ? (0f, 0f, 0f) : color.ToLinear();
					var (h, _, _) = Color.RgbToHsv(r, g, b);
					var remap = i is >= 245 and <= 254;
					Check(remap == (h > 0.834f && h <= 0.846f), $"CHR {entry.Index} palette index {i} classification, hue {h}");
					Check(remap || color == colors[i], $"CHR {entry.Index} palette index {i} preserved");
					checkedColors++;
					if (color != colors[i])
						changed++;
				}
			}

			Check(checkedColors > 10000 && changed > 0, "archive covers normal and previously quantized shades");
			Console.WriteLine($"Checked {checkedColors} used palette entries and {changed} dark ramp entries in {path}");
		}
	}

	static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, Instance).GetValue(instance);

	static void Check(bool condition, string description)
	{
		if (!condition)
			throw new InvalidOperationException(description);
	}

	sealed record Swatch(Sprite Sprite, PaletteReference Palette, int X, int Y);

	sealed class SwatchWidget(List<Swatch> swatches) : Widget
	{
		public override void Draw()
		{
			Game.Renderer.RgbaColorRenderer.FillRect(Vector3.Zero, new Vector3(1280, 410, 0), Color.Black);
			foreach (var swatch in swatches)
			{
				var origin = new Vector3(swatch.X, swatch.Y, 0);
				Game.Renderer.SpriteRenderer.DrawSprite(swatch.Sprite, null, origin);
				Game.Renderer.SpriteRenderer.DrawSprite(swatch.Sprite, swatch.Palette, origin + new Vector3(0, swatch.Sprite.Size.Y, 0));
			}
		}
	}
}
