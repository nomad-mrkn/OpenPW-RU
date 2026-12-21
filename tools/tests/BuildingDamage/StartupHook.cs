using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

#pragma warning disable CA1050 // The .NET startup-hook entry point must be in the global namespace.

public static class StartupHook
{
	static readonly FieldInfo Renderer = typeof(Game).GetField("worldRenderer", BindingFlags.Static | BindingFlags.NonPublic);
	static readonly string Output = Environment.GetEnvironmentVariable("OPW41D_TRACE");
	static readonly string Pid = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

	public static void Initialize()
	{
		Game.OnShellmapLoaded += Start;
		Game.AfterGameStart += Observe;
	}

	static void Start()
	{
		Game.OnShellmapLoaded -= Start;
		Game.RunAfterTick(() =>
		{
			var map = Game.ModData.MapCache.Single(m => Path.GetFileName(m.Path) == "primitive-01");
			Game.CreateAndStartLocalServer(map.Uid, [Order.Command($"state {Session.ClientState.Ready}")]);
		});
	}

	static void Require(bool condition, string message)
	{
		if (!condition)
			throw new InvalidOperationException(message);
	}

	internal static string Hash(Sprite sprite)
	{
		var data = sprite.Sheet.GetData();
		var width = sprite.Bounds.Width * 4;
		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		for (var y = sprite.Bounds.Top; y < sprite.Bounds.Bottom; y++)
			hash.AppendData(data, (y * sprite.Sheet.Size.Width + sprite.Bounds.Left) * 4, width);
		return Convert.ToHexStringLower(hash.GetHashAndReset());
	}

	static void Observe()
	{
		var renderer = (WorldRenderer)Renderer.GetValue(null);
		var world = renderer.World;
		if (world.Type != WorldType.Regular)
			return;
		File.WriteAllText(Output + ".started", Pid);

		var actors = world.WorldActor.Trait<SpawnMapActors>().Actors;
		var power = actors["Unit2"];
		var sanctuary = actors["Unit58"];
		var worker = actors["Unit35"];
		var owner = power.Owner;
		owner.Shroud.Disabled = true;
		var constructionInit = Game.ModData.ObjectCreator.FindType("UnderConstructionInit");
		var constructionType = Game.ModData.ObjectCreator.FindType("UnderConstruction");
		var damageType = Game.ModData.ObjectCreator.FindType("PwBuildingDamage");
		var bubble = world.CreateActor("elf-bubble", new TypeDictionary { new OwnerInit(owner), new LocationInit(new CPos(74, 81)) });
		var site = world.CreateActor("primitive-house", new TypeDictionary
		{
			new OwnerInit(owner), new LocationInit(new CPos(78, 81)), Activator.CreateInstance(constructionInit), new HealthInit(1)
		});
		var control = world.CreateActor("primitive-trap", new TypeDictionary { new OwnerInit(owner), new LocationInit(new CPos(81, 81)) });
		Actor Build(string name, int x, int y) => world.CreateActor(name, new TypeDictionary { new OwnerInit(owner), new LocationInit(new CPos(x, y)) });
		(Actor Actor, (int X, int Y, int Family)[] Anchors)[] examples =
		[
			(Build("primitive-house", 65, 73), [(33, 6, 0)]),
			(Build("tyrano-nest", 69, 73), [(53, 35, 2)]),
			(Build("tyrano-eggnest", 79, 71), [(45, 25, 1), (88, 37, 4)]),
			(Build("elf-elftree", 85, 73), [(32, 11, 6)]),
			(Build("elf-skylibrary", 86, 76), [(67, 36, 7), (55, 11, 7)]),
			(Build("elf-skyhall", 81, 85), [(68, 27, 8)]),
			(Build("demon-volcano", 68, 78), [(32, 11, 0)]),
			(Build("demon-demonden", 62, 84), [(48, 66, 0), (100, 106, 3), (153, 77, 0)]),
		];
		renderer.Viewport.Center(world.Map.CenterOfCell(new CPos(75, 79)));

		// P01 uses the placed OBC caps. Maps from the earlier converter use the ruleset caps.
		var powerMax = power.Trait<Health>().MaxHP;
		var sanctuaryMax = sanctuary.Trait<Health>().MaxHP;
		Require((powerMax, sanctuaryMax) is (3000, 5000) or (2500, 4000),
			$"Unexpected P01 PowerHouse and Sanctuary maxima {powerMax}, {sanctuaryMax}");
		Require(bubble.Trait<Health>().MaxHP == 350, "Unexpected Bubble health maximum");
		Console.WriteLine($"Building damage fixture maxima {powerMax}, {sanctuaryMax}, 350");
		var construction = site.TraitsImplementing<object>().Single(t => t.GetType() == constructionType);
		Require(!(bool)constructionType.GetProperty("IsComplete").GetValue(construction) &&
			!control.TraitsImplementing<object>().Any(t => t.GetType() == damageType), "Wrong controls");

		// The first and third states use rounded-down integer quarters for the 350-HP bubble.
		var p = powerMax / 4;
		var s = sanctuaryMax / 4;
		var steps = new (string Name, int Power, int Band, int Bubble, int BubbleBand, int Sanctuary)[]
		{
			("undamaged", powerMax, 0, 350, 0, sanctuaryMax),
			("75-equal", 3 * p, 0, 263, 0, 3 * s),
			("75-below", 3 * p - 1, 1, 262, 1, 3 * s - 1),
			("50-equal", 2 * p, 1, 176, 1, 2 * s),
			("50-below", 2 * p - 1, 2, 175, 2, 2 * s - 1),
			("25-equal", p, 2, 89, 2, s),
			("25-below", p - 1, 3, 88, 3, s - 1),
			("still-burning", p - 1, 3, 88, 3, s - 1),
			("repair-25", p, 2, 89, 2, s),
			("repair-50", 2 * p, 1, 176, 1, 2 * s),
			("repair-75", 3 * p, 0, 263, 0, 3 * s),
			("repair-full", powerMax, 0, 350, 0, sanctuaryMax),
		};
		void SetHP(Actor actor, int hp)
		{
			var health = actor.Trait<Health>();
			if (hp != health.HP)
				health.InflictDamage(actor, worker, new Damage(health.HP - hp), true);
			Require(health.HP == hp, $"{actor.Info.Name} did not reach {hp} HP");
		}

		var damageFrames = world.WorldActor.TraitsImplementing<object>().Single(t => t.GetType().Name == "PwBuildingDamageFrames");
		var getFrame = damageFrames.GetType().GetMethod("GetFrame", BindingFlags.Instance | BindingFlags.NonPublic);
		var phaseTicks = damageType.GetField("phaseTicks", BindingFlags.Instance | BindingFlags.NonPublic);
		var previous = new Dictionary<Actor, (int Tick, int Phase)>();


		object Sample(Actor actor, int hp, int band, params (int X, int Y, int Family)[] anchors)
		{
			Require(actor.Trait<Health>().HP == hp && !world.FogObscures(actor), $"{actor.Info.Name} changed or became hidden");
			var body = actor.Trait<RenderSprites>().Render(actor, renderer).OfType<SpriteRenderable>().ToArray();
			var damage = actor.TraitsImplementing<object>().SingleOrDefault(t => t.GetType() == damageType);
			var fires = damage == null ? [] : ((IRender)damage).Render(actor, renderer).ToArray();
			var darken = actor.Info.Name.StartsWith("demon-") || actor.Info.Name.StartsWith("tyrano-");
			Require(fires.Length == (band == 0 ? 0 : anchors.Length), $"{actor.Info.Name} at {hp} HP drew {fires.Length} passes");
			Require(body.Length > 0, $"{actor.Info.Name} lost its body sprite");
			var origin = renderer.ScreenPxPosition(world.Map.CenterOfCell(actor.Location) - new WVec(512, 512, 0));
			var samples = new List<object>();
			var clock = damage == null ? -1 : (int)phaseTicks.GetValue(damage);
			if (damage != null)
			{
				if (previous.TryGetValue(actor, out var prior))
					Require(clock == (prior.Phase + world.WorldTick - prior.Tick) % 42, $"{actor.Info.Name} reset its phase");
				previous[actor] = (world.WorldTick, clock);
			}

			for (var i = 0; i < fires.Length; i++)
			{
				var fire = fires[i];
				var offset = renderer.ScreenPxPosition(fire.Pos) - origin;
				var (x, y, family) = anchors[i];
				Require((offset.X, offset.Y) == (x, y), $"Wrong fire placement or order for {actor.Info.Name}");
				var phase = clock / 2;
				var member = 41 + 64 * family + 21 * (band - 1) + phase;
				var native = getFrame.Invoke(damageFrames, [family, band, phase]);
				var nativeFrame = fire.GetType().GetProperty("Frame").GetValue(fire);
				var sprite = (Sprite)native.GetType().GetProperty("Sprite").GetValue(native);
				Require(ReferenceEquals(nativeFrame, native) && (bool)fire.GetType().GetProperty("Darken").GetValue(fire) == darken,
					$"Wrong native frame or blitter for {actor.Info.Name}");
				var point = renderer.Viewport.WorldToViewPx(renderer.ScreenPxPosition(fire.Pos));
				var bounds = fire.PrepareRender(renderer).ScreenBounds(renderer);
				var topLeft = renderer.Viewport.WorldToViewPx(bounds.Location);
				samples.Add(new { family, band, phase, member, mode = darken ? 6 : 4,
					anchor = new[] { x, y }, point = new[] { point.X, point.Y }, size = new[] { bounds.Width, bounds.Height },
					offset = new[] { topLeft.X - point.X, topLeft.Y - point.Y }, bgra = Hash(sprite) });
			}
			var pointInWindow = renderer.Viewport.WorldToViewPx(renderer.ScreenPxPosition(actor.CenterPosition));
			var originInWindow = renderer.Viewport.WorldToViewPx(origin);
			return new { hp, band, count = samples.Count, body = body.Length, clock, point = new[] { pointInWindow.X, pointInWindow.Y },
				origin = new[] { originInWindow.X, originInWindow.Y }, fires = samples };
		}

		SetHP(worker, 5);
		SetHP(control, 1);
		var index = 0;
		var tick = -1;
		var started = false;
		var ready = false;
		var captureAt = -1;
		void Finish()
		{
			var fixtures = new NativeAppearanceProbe.Fixture[]
			{
				new(power, 100, [1, 3]),
				new(sanctuary, 96, [1, 3]),
				new(examples.Single(e => e.Actor.Info.Name == "tyrano-nest").Actor, 130, [2]),
				new(examples.Single(e => e.Actor.Info.Name == "elf-elftree").Actor, 114, [6]),
				new(examples.Single(e => e.Actor.Info.Name == "demon-volcano").Actor, 147, [0]),
			};
			void Complete() => File.WriteAllText(Output + ".complete", Pid);
			world.AddFrameEndTask(w => w.Add(new NativeAppearanceProbe(fixtures, damageType, SetHP, Complete,
				Path.Combine(Path.GetDirectoryName(Output), "paired"))));
		}

		void Tick()
		{
			if (world.Disposing)
				return;
			if (!ready && Ui.Root.Children.Any(w => w.GetType().Name == "PwBriefingWidget"))
			{
				File.WriteAllText(Output + ".ready", Pid);
				ready = true;
			}
			if (world.WorldTick > 900)
				throw new TimeoutException("Building damage capture gate expired");
			var step = steps[index];
			if (!started)
			{
				SetHP(power, step.Power);
				SetHP(bubble, step.Bubble);
			SetHP(sanctuary, step.Sanctuary);
				foreach (var (actor, _) in examples)
				{
					var max = actor.Trait<Health>().MaxHP;
					var band = step.Band;
					SetHP(actor, band == 0 ? max : max - band * (max / 4) - 1);
				}
				tick = world.WorldTick;
				started = true;
			}
			else if (tick >= 0 && world.WorldTick - tick >= (step.Name == "still-burning" ? 24 : 8))
			{
				var record = new
				{
					step.Name, pid = Environment.ProcessId, tick = world.WorldTick,
					power = Sample(power, step.Power, step.Band, (99, 68, 1), (53, 43, 3)),
					sanctuary = Sample(sanctuary, step.Sanctuary, step.Band, (59, 93, 1), (112, 73, 3)),
					bubble = Sample(bubble, step.Bubble, step.BubbleBand, (32, -6, 5)),
					families = examples.ToDictionary(e => e.Actor.Info.Name,
						e => Sample(e.Actor, e.Actor.Trait<Health>().HP, step.Band, e.Anchors)),
					worker = Sample(worker, 5, 0), site = Sample(site, site.Trait<Health>().HP, 0),
					trap = Sample(control, 1, 0),
				};
				File.AppendAllText(Output, JsonSerializer.Serialize(record) + "\n");
				tick = -1;
				captureAt = Game.RenderFrame + 2;
			}
			else if (captureAt >= 0 && Game.RenderFrame >= captureAt)
			{
				Game.Renderer.SaveScreenshot(Path.Combine(Path.GetDirectoryName(Output), step.Name + ".png"));
				captureAt = -1;
			}
			else if (tick < 0 && File.Exists(Output + "." + step.Name))
			{
				started = false;
				if (++index == steps.Length)
				{
					Finish();
					return;
				}
			}
			Game.RunAfterDelay(10, Tick);
		}
		Game.RunAfterDelay(10, Tick);
	}
}
