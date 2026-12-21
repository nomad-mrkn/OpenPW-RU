// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;
using OpenRA.Widgets;

// DOTNET_STARTUP_HOOKS, Game.Platform=Null, Launch.Map=primitive-01, Launch.MaxTicks=480.
public static class StartupHook
{
	public static void Initialize() => Game.AfterGameStart += Start;

	// P01 run172, original slots 35, 38 and 55. A point ends each constant-velocity interval,
	// including pauses and the separation after arrival. Coordinates exclude the one-cell border.
	static readonly int2[][] Paths =
	[
		PathPixels((0, 2062, 2645), (16, 2110, 2597), (22, 2140, 2597), (29, 2161, 2576),
			(30, 2161, 2576), (58, 2301, 2576), (63, 2316, 2591), (70, 2351, 2591),
			(71, 2351, 2591), (81, 2381, 2621), (84, 2396, 2621), (85, 2399, 2624),
			(86, 2404, 2624), (100, 2404, 2624), (103, 2404, 2627), (106, 2407, 2630),
			(107, 2411, 2633), (178, 2411, 2633)),
		PathPixels((0, 2062, 2727), (16, 2110, 2679), (20, 2110, 2659), (31, 2143, 2626),
			(41, 2143, 2576), (42, 2143, 2576), (86, 2363, 2576), (87, 2366, 2579),
			(93, 2396, 2579), (100, 2417, 2600), (102, 2425, 2604), (178, 2425, 2604)),
		PathPixels((0, 2150, 2779), (11, 2205, 2779), (20, 2232, 2752), (27, 2267, 2752),
			(37, 2297, 2722), (48, 2352, 2722), (49, 2352, 2722), (55, 2352, 2692),
			(67, 2388, 2656), (73, 2388, 2626), (79, 2406, 2608), (83, 2406, 2608),
			(85, 2408, 2606), (97, 2408, 2606), (99, 2408, 2608), (102, 2405, 2611),
			(105, 2396, 2620), (107, 2388, 2624), (108, 2385, 2627), (178, 2385, 2627))
	];

	static int2[] PathPixels(params (int Step, int X, int Y)[] points)
	{
		var pixels = new int2[points[^1].Step + 1];
		pixels[0] = new int2(points[0].X, points[0].Y);
		for (var i = 1; i < points.Length; i++)
		{
			var (step, x, y) = points[i];
			var start = points[i - 1].Step;
			var delta = new int2(x, y) - pixels[start];
			for (var k = start + 1; k <= step; k++)
				pixels[k] = pixels[start] + delta * (k - start) / (step - start);
		}

		return pixels;
	}

	static void Check(bool ok, string label)
	{
		if (!ok)
			throw new InvalidOperationException("Worker target failed: " + label);
	}

	static void Start()
	{
		var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
		var world = renderer.World;
		if (world.Type != WorldType.Regular)
			return;

		if (!Game.IsHeadless || Path.GetFileName(world.Map.Package.Name) != "primitive-01")
			throw new InvalidOperationException("Expected P01 on the Null platform.");

		const int OrderTick = 57;
		var units = world.WorldActor.Trait<SpawnMapActors>().Actors;
		Actor[] squad = [units["Unit35"], units["Unit38"], units["Unit55"]];
		var legacy = !world.Map.ActorDefinitions.Any(a => a.Value.Nodes.Any(n => n.Key == "PwWorkerPlacement"));
		var previous = -1;
		var clicked = false;
		var clock = new Stopwatch();
		var positions = new WPos[squad.Length];
		var last = new int[squad.Length];
		var elapsed = new long[squad.Length];
		Action checkBusy = null;

		void Sample(int tick)
		{
			var step = (tick - OrderTick) / 2;
			for (var i = 0; i < squad.Length; i++)
			{
				var a = squad[i];
				var sub = a.Trait<Mobile>().ToSubCell;
				var occupants = world.ActorMap.GetActorsAt(a.Location, sub).Where(x => x.IsInWorld && x.TraitOrDefault<Mobile>() != null);
				Check(world.Map.CellContaining(a.CenterPosition) == a.Location && sub >= SubCell.First && occupants.SequenceEqual([a]),
					$"subcell {a.Location}/{sub} for {a} at {tick}");

				if (tick > OrderTick && a.CenterPosition != positions[i])
				{
					last[i] = tick - OrderTick;
					elapsed[i] = clock.ElapsedMilliseconds;
				}

				positions[i] = a.CenterPosition;
				if ((tick - OrderTick) % 2 != 0)
					continue;

				var p = Paths[i][step];
				var expected = new WPos((p.X + 32) * 32, (p.Y + 32) * 32, 0);
				Check(a.CenterPosition == expected, $"{a} at tick {tick}, expected {expected}, got {a.CenterPosition}");
			}
		}

		void Run()
		{
			var tick = world.WorldTick;
			if (tick == previous)
			{
				Game.RunAfterTick(Run);
				return;
			}

			Check(previous < 0 || tick == previous + 1, $"skipped tick before {tick}");
			previous = tick;
			if (tick == 40)
			{
				checkBusy = CheckTargets(world, renderer, legacy);
				if (legacy)
				{
					checkBusy();
					Console.WriteLine("WORKER_WALK SKIP: reconvert P01 to include worker placements.");
					Game.Exit();
					return;
				}

				world.Selection.Clear();
				world.Selection.Combine(world, [squad[1], squad[0], squad[2]], false, false);
			}

			// Frame 19 delivers the right-click at tick 57. The original advances once per two world ticks.
			if (Game.NetFrameNumber == 19 && !clicked)
			{
				clicked = true;
				var screen = renderer.Viewport.WorldToViewPx(new int2(2451, 2656));
				Check(renderer.Viewport.ViewToWorld(screen) == new CPos(76, 83), "click cell");
				foreach (var evt in new[] { MouseInputEvent.Move, MouseInputEvent.Down, MouseInputEvent.Up })
					Ui.HandleInput(new MouseInput(evt, evt == MouseInputEvent.Move ? MouseButton.None : MouseButton.Right,
						screen, int2.Zero, Modifiers.None, 1));
			}

			if (tick == OrderTick)
			{
				Check(clicked && squad.All(a => a.IsIdle) && world.Timestep == 36, "order phase and game speed");
				clock.Start();
			}

			if (tick >= OrderTick)
				Sample(tick);

			if (tick == OrderTick + 1)
				checkBusy();

			if (tick == OrderTick + 2 * (Paths[0].Length - 1))
			{
				Check(squad.All(a => a.IsIdle) && last.SequenceEqual([213, 203, 215]), "settlement time");
				Console.WriteLine("WORKER_WALK PASS: 537 positions, 1071 subcells, slots 35/38/55. " +
					$"Last position changes (ms): {string.Join(",", last.Select(k => k * world.Timestep))} simulation, " +
					$"{string.Join(",", elapsed)} elapsed (uncapped={Game.IsUncapped}).");
				Game.Exit();
				return;
			}

			Game.RunAfterTick(Run);
		}

		Game.RunAfterTick(Run);
	}

	static Action CheckTargets(World world, WorldRenderer renderer, bool legacy)
	{
		var units = world.WorldActor.Trait<SpawnMapActors>().Actors;
		var a = units["Unit55"];
		var b = units["Unit38"];
		var c = units["Unit35"];
		Actor[] trio = [b, c, a];
		var target = world.OrderGenerator.GetType().Assembly.GetType("OpenRA.Mods.Pw.Orders.PwWorkerTarget", true);
		var decode = target.GetMethod("TryDecode", BindingFlags.Static | BindingFlags.NonPublic);
		var expand = target.GetMethod("Expand", BindingFlags.Static | BindingFlags.NonPublic);
		var click = new int2(2451, 2656);
		renderer.Viewport.Center(world.Map.CenterOfCell(new CPos(71, 84)));

		int2? Read(Order order)
		{
			object[] args = [order, null];
			return (bool)decode.Invoke(null, args) ? (int2)args[1] : null;
		}

		// Original positions plus the 32-pixel map border. These exact pixels also exercise the translated pair.
		int2[] starts = [new(2182, 2811), new(2094, 2759), new(2094, 2677)];
		foreach (var (actor, pos) in new[] { a, b, c }.Zip(starts))
		{
			var expected = new WPos(pos.X * 32, pos.Y * 32, 0);
			if (legacy)
				actor.Trait<Mobile>().SetCenterPosition(actor, expected);

			Check(actor.CenterPosition == expected, "starting position of " + actor);
		}

		void Reference(int2 point, int2[] positions, params int2[] expected)
		{
			var actual = (int2[])expand.Invoke(null, [point, positions]);
			Check(actual.SequenceEqual(expected), "positions at " + point);
		}

		Reference(click, starts, new(2434, 2639), new(2456, 2639), new(2434, 2657));
		Reference(new(2463, 2647), starts, new(2446, 2630), new(2468, 2630), new(2446, 2648));
		Reference(new(2421, 2681), starts, new(2404, 2664), new(2426, 2664), new(2404, 2682));
		Reference(new(2476, 2598), starts, new(2459, 2581), new(2481, 2581), new(2459, 2599));
		Reference(new(2141, 2656), starts, new(2124, 2639), new(2146, 2639), new(2124, 2657));
		Reference(new(2081, 2561), starts, new(2064, 2544), new(2086, 2544), new(2064, 2562));
		Reference(click, starts[1..], new(2447, 2690), new(2447, 2608));
		Reference(new(2463, 2647), starts[1..], new(2459, 2681), new(2459, 2599));
		Reference(click, starts[..2], new(2437, 2642), new(2459, 2642));

		Order[] Issue(Actor[] selection, int2 point, Modifiers modifiers = Modifiers.None, CPos? forceCell = null)
		{
			world.Selection.Clear();
			world.Selection.Combine(world, selection, false, false);
			var screen = renderer.Viewport.WorldToViewPx(point);
			var input = new MouseInput(MouseInputEvent.Up, MouseButton.Right, screen, int2.Zero, modifiers, 1);
			var cell = forceCell ?? renderer.Viewport.ViewToWorld(screen);
			return world.OrderGenerator.Order(world, cell, point, input).ToArray();
		}

		Order[] Verified(Actor[] selection, params int2[] expected)
		{
			var orders = Issue(selection, click);
			Check(orders.Length == selection.Length + 1 && orders[0].OrderString == "CreateGroup" &&
				orders[0].ExtraLocation == CPos.Zero && orders[0].ExtraActors.SequenceEqual(selection), "group order");
			var moves = orders.Skip(1).OrderBy(o => o.Subject.ActorID).ToArray();
			for (var i = 0; i < moves.Length; i++)
			{
				var move = moves[i];
				Check(!move.Queued && move.ExtraData == moves[0].Subject.ActorID && move.ExtraLocation.Layer == 1 && Read(move) == expected[i], "rank " + i);
				using var reader = new BinaryReader(new MemoryStream(move.Serialize()));
				var restored = Order.Deserialize(world, reader);
				Check(Read(restored) == expected[i] && restored.Subject == move.Subject && restored.ExtraData == move.ExtraData &&
					restored.Target.CenterPosition == move.Target.CenterPosition &&
					(restored.ExtraActors ?? []).SequenceEqual(move.ExtraActors ?? []) &&
					reader.BaseStream.Position == reader.BaseStream.Length, "wire rank " + i);
			}

			return moves;
		}

		var moves = Verified(trio, new(2434, 2639), new(2456, 2639), new(2434, 2657));
		Verified([a, b, c], new(2434, 2639), new(2456, 2639), new(2434, 2657));
		Verified([c, b], new(2447, 2690), new(2447, 2608));
		Verified([a, b], new(2437, 2642), new(2459, 2642));
		Check(moves[0].ExtraActors.Single() == b && moves[1].ExtraActors.Single() == a && moves[2].ExtraActors == null,
			"shared-cell partners");

		void Fallback(Order[] orders, string label) =>
			Check(orders.All(o => o.ExtraLocation == CPos.Zero && Read(o) == null), label);

		var queued = Issue(trio, click, Modifiers.Shift);
		Check(queued.Length == 4 && queued.Skip(1).All(o => o.Queued), "shift queue");
		Fallback(queued, "queued");
		Fallback(Issue(trio, click, Modifiers.Alt), "force move");
		Fallback(Issue([a], click), "single");
		Fallback(Issue([a, b, units["Unit128"]], click), "mixed");
		Fallback(Issue([a, b, c, units["Unit20"]], click), "four workers");
		Fallback(Issue(trio, new int2(0, 0)), "outside");
		Fallback(Issue(trio, click, forceCell: new CPos(77, 83)), "inconsistent cell");
		Fallback(Issue(trio, new int2(70 * 32 + 16, 83 * 32 + 16)), "building");
		var hidden = world.Map.AllCells.First(cell => world.Map.Contains(cell) && !a.Owner.Shroud.IsVisible(cell));
		Fallback(Issue(trio, new int2(hidden.X * 32 + 16, hidden.Y * 32 + 16)), "fog");

		var tag = moves[0].ExtraLocation;
		var goal = moves[0].Target;
		Check(Read(new Order("Move", a, goal, false) { ExtraLocation = tag }) == null, "missing group");
		Check(Read(new Order("Move", a, goal, false) { ExtraLocation = tag, ExtraData = a.ActorID + 1 }) == null, "invalid group");
		Check(Read(new Order("Stop", a, false) { ExtraLocation = tag, ExtraData = a.ActorID }) == null, "stop");
		Check(Read(new Order("Move", a, goal, true) { ExtraLocation = tag, ExtraData = a.ActorID }) == null, "queued tag");
		Check(Read(new Order("Move", a, Target.FromActor(b), false) { ExtraLocation = tag, ExtraData = a.ActorID }) == null, "actor target");
		Check(Read(new Order("Move", units["Unit128"], goal, false) { ExtraLocation = tag, ExtraData = a.ActorID }) == null, "foreign type");
		foreach (var invalid in new[] { CPos.Zero, new CPos(-4, 7, 2), new CPos(2047, 7, 1), new CPos(-4, -2048, 1) })
			Check(Read(new Order("Move", a, goal, false) { ExtraLocation = invalid, ExtraData = a.ActorID }) == null, "invalid offset " + invalid);

		// On a fresh map the first walking tick supplies the busy actors without altering the idle phase.
		return () =>
		{
			if (legacy)
				a.QueueActivity(new Wait(10));

			Check(!a.IsIdle, "busy control");
			Fallback(Issue(trio, click), "busy unit");
			Console.WriteLine("WORKER_TARGET PASS: 9 reference cases, 4 group orders, 10 wire round trips and negative controls.");
		};
	}
}
