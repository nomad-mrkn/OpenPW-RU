// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw;
using OpenRA.Mods.Pw.Effects;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

#pragma warning disable CA1050 // .NET startup hooks require a type in the global namespace.
// Run on converted campaign missions and test fixtures with Game.Platform=Null.
public static class StartupHook
{
	const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

	public static void Initialize() => Game.AfterGameStart += Probe;

	// Null textures discard uploaded pixels. Restrict the content mount during construction
	// so another faction's sheet or the opposite outcome cannot satisfy a presence check.
	sealed class OutcomePackage(IReadOnlyPackage source, string expected) : IReadOnlyPackage
	{
		public string Name => source.Name;
		public IEnumerable<string> Contents => source.Contents.Where(Allowed);
		public bool Opened { get; private set; }
		bool Allowed(string path) => !path.StartsWith("chrome/result-", StringComparison.Ordinal) || path == expected;
		public bool Contains(string path) => Allowed(path) && source.Contains(path);
		public Stream GetStream(string path)
		{
			if (!Allowed(path))
				throw new InvalidOperationException($"Requested {path}, expected {expected}.");

			var stream = source.GetStream(path);
			Opened |= path == expected && stream != null;
			return stream;
		}

		public IReadOnlyPackage OpenPackage(string path, FileSystem context) => source.OpenPackage(path, context);
		public void Dispose() { }
	}

	static PwEndScreenWidget OpenResult(World world, string collection, string path, out bool hasSheet)
	{
		var mounts = (Dictionary<string, IReadOnlyPackage>)typeof(FileSystem)
			.GetField("explicitMounts", Hidden).GetValue(Game.ModData.DefaultFileSystem);
		var source = mounts["content"];
		var filter = new OutcomePackage(source, path);
		mounts["content"] = filter;
		try
		{
			var widget = new PwEndScreenWidget(world, collection, 0);
			hasSheet = typeof(PwEndScreenWidget).GetField("resultSheet", Hidden).GetValue(widget) != null;
			if (filter.Opened != source.Contains(path) || hasSheet != filter.Opened)
				throw new InvalidOperationException($"Unexpected outcome sheet selection for {path}.");

			return widget;
		}
		finally
		{
			mounts["content"] = source;
		}
	}

	// Use the already checked victory snapshot as the starting ledger. Exercise the event handlers
	// before setting a win state because the engine ignores kills after a player leaves the match.
	static void ExerciseStatistics(World world, Dictionary<Player, long[]> expected)
	{
		var demon = world.LocalPlayer;
		var primitive = expected.Keys.Single(p => p.InternalName == "Primitive");
		Actor[] Actors(Player owner, string name) =>
			world.Actors.Where(a => a.Owner == owner && a.Info.Name == name).ToArray();
		static int Cost(Actor actor) => actor.Info.TraitInfo<ValuedInfo>().Cost;

		// Dispatch production notifications without waiting for a build queue or a worker.
		static void Complete(Actor actor, string kind)
		{
			var notify = typeof(PwCompletionIndicators).GetMethod("NotifyCompleted", BindingFlags.NonPublic | BindingFlags.Static);
			notify.Invoke(null, [actor, actor.Info, Enum.Parse(notify.GetParameters()[2].ParameterType, kind)]);
		}

		var tomb = world.CreateActor("demon-tomb", [new OwnerInit(demon), new LocationInit(new CPos(70, 70))]);
		var worker = world.CreateActor("primitive-buildman", [new OwnerInit(primitive), new LocationInit(new CPos(68, 70))]);
		Complete(tomb, "Construction");
		Complete(worker, "Training");

		var sanctuary = Actors(primitive, "primitive-sanctuary").Single();
		var resources = primitive.PlayerActor.Trait<PlayerResources>();
		resources.GiveCash(101);
		var before = resources.Cash;
		const int berries = 37;
		var info = worker.Info.TraitInfo<BerryGathererInfo>();
		var flight = new BerryFlight(world, sanctuary.CenterPosition, sanctuary, primitive, berries,
			info.FlightImage, info.FlightSequence, info.FlightPalette, info.FlightSpeed);
		world.Add(flight);
		flight.Tick(world);
		if (!flight.IsComplete || resources.Cash != before + berries)
			throw new InvalidOperationException("Berry delivery failed.");

		var phantom = Actors(demon, "demon-phantom").Single();
		var giant = Actors(primitive, "primitive-giant").Single();
		var creeps = world.Players.Single(p => p.NonCombatant && p.InternalName == "Creeps");
		var grazer = Actors(creeps, "wild-galimimus").First();
		var rawKills = demon.PlayerActor.Trait<PlayerStatistics>().UnitsKilled;
		var rawDeaths = creeps.PlayerActor.Trait<PlayerStatistics>().UnitsDead;
		grazer.Kill(phantom);
		if (!grazer.IsDead || creeps.PlayerActor.Trait<PlayerStatistics>().UnitsDead != rawDeaths + 1 ||
			demon.PlayerActor.Trait<PlayerStatistics>().UnitsKilled != rawKills || Cost(phantom) <= 0)
			throw new InvalidOperationException("Expected one wildlife death without a base engine kill.");

		foreach (var victim in Actors(primitive, "primitive-powerman").Take(4).Concat(Actors(primitive, "primitive-house").Take(3)))
			victim.Kill(phantom);
		foreach (var victim in Actors(demon, "demon-skeleton").Take(2))
			victim.Kill(giant);
		tomb.Kill(giant);

		// Combat credit uses the attacker's cost for each kill, including buildings.
		void Add(Player player, long[] delta)
		{
			var values = expected[player];
			for (var i = 0; i < values.Length; i++)
				values[i] += delta[i];
		}

		Add(primitive, [1, 2, 4, 0, 3, 1, berries, Cost(worker) + 3L * Cost(giant) + berries]);
		Add(demon, [0, 5, 2, 1, 1, 3, 0, Cost(tomb) + 8L * Cost(phantom)]);
	}

	static long[] StartingValues(World world, Player player)
	{
		var actors = world.Actors.Where(a => a.Owner == player && a.Info.HasTraitInfo<UpdatesPlayerStatisticsInfo>()).ToArray();
		var buildings = actors.Where(a => a.Info.HasTraitInfo<BuildingInfo>() &&
			a.TraitOrDefault<UnderConstruction>()?.IsComplete != false).ToArray();
		var units = actors.Where(a => !a.Info.HasTraitInfo<BuildingInfo>() && a.Info.HasTraitInfo<IPositionableInfo>()).ToArray();
		var total = buildings.Concat(units).Sum(a => (long)(a.Info.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0));
		return [units.Length, 0, 0, buildings.Length, 0, 0, 0, total];
	}

	static void CheckInput(PwEndScreenWidget widget, bool table, Keycode? closeKey, MenuButtonWidget button, bool menuOpen)
	{
		var clicks = 0;
		button.OnClick = () => clicks++;
		widget.Tick();
		Game.Renderer.BeginUI();
		widget.Draw();
		Game.Renderer.EndFrame(null);

		void Check(bool handled, string action, bool closed = false)
		{
			if (!handled || widget.HasKeyboardFocus == closed || Ui.Root.Children.Contains(widget) == closed ||
				clicks != (closed && !menuOpen ? 1 : 0) || (closed && widget.HasMouseFocus))
				throw new InvalidOperationException($"{action}: handled={handled}, attached={Ui.Root.Children.Contains(widget)}, focus={widget.HasKeyboardFocus}, clicks={clicks}.");
		}

		Check(true, "Initial focus");
		// Freeze the engine clock so even a slow host can exercise the exact 799/800 ms boundary.
		var clock = (Stopwatch)typeof(Game).GetField("Stopwatch", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
		var shownAt = typeof(PwEndScreenWidget).GetField("shownAt", Hidden);
		clock.Stop();
		try
		{
			void Age(int ms) => shownAt.SetValue(widget, Game.RunTime - ms);
			Age(799);
			if (closeKey is Keycode key)
			{
				bool Send(KeyInputEvent type, bool repeat = false) =>
					Ui.HandleKeyPress(new KeyInput { Key = key, Event = type, IsRepeat = repeat });
				Check(Send(KeyInputEvent.Down), $"Premature {key}");
				Age(800);
				Check(Send(KeyInputEvent.Down, true), $"Repeated {key}");
				Check(Send(KeyInputEvent.Up), $"Released {key}");
				Check(Send(KeyInputEvent.Down), $"Fresh {key}", true);
				Console.WriteLine($"Input passed: {key}, 799 ms press, 800 ms repeat, release and fresh press, menuOpen={menuOpen}.");
				return;
			}

			var rect = (Rectangle)typeof(PwEndScreenWidget).GetField("continueButton", Hidden).GetValue(widget);
			var outside = new int2(4, 4);
			var inside = table ? new int2(rect.X + rect.Width / 2, rect.Y + rect.Height / 2) : outside;
			void Mouse(MouseInputEvent type, int2 point, MouseButton which = MouseButton.Left, bool closed = false) =>
				Check(Ui.HandleInput(new MouseInput(type, which, point, default, Modifiers.None, 1)), $"{which} {type} at {point}", closed);

			if (table)
			{
				Mouse(MouseInputEvent.Down, inside);
				Age(800);
				Mouse(MouseInputEvent.Up, inside);
				Mouse(MouseInputEvent.Up, inside);
				Mouse(MouseInputEvent.Down, outside);
				Mouse(MouseInputEvent.Up, inside);
				Mouse(MouseInputEvent.Down, inside);
				Mouse(MouseInputEvent.Up, outside);
				Mouse(MouseInputEvent.Up, inside);
				foreach (var other in new[] { MouseButton.Right, MouseButton.Middle })
				{
					Mouse(MouseInputEvent.Down, inside, other);
					Mouse(MouseInputEvent.Up, inside, other);
					Mouse(MouseInputEvent.Down, inside);
					Mouse(MouseInputEvent.Up, inside, other);
					Mouse(MouseInputEvent.Up, inside);
				}
			}

			Age(800);
			Mouse(MouseInputEvent.Down, inside);
			Mouse(MouseInputEvent.Up, inside, closed: true);
			Console.WriteLine($"Input passed: {(table ? "Continue" : "click anywhere")}, menuOpen={menuOpen}.");
		}
		finally
		{
			clock.Start();
		}
	}

	static void Probe()
	{
		var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
		var world = renderer.World;
		if (world.Type != WorldType.Regular)
			return;

		if (!Game.IsHeadless || world.WorldTick != 0 || world.LocalPlayer == null)
			throw new InvalidOperationException("Expected a local headless mission at tick 0.");

		var map = Path.GetFileName(world.Map.Package.Name);
		var campaign = !world.Map.Categories.Contains("Test");
		var locale = ((PwFileSystemLoader)Game.ModData.FileSystemLoader).UiLocale;
		var sheets = 0;
		var players = world.Players.Where(p => !p.NonCombatant).ToArray();
		if (map == "demon-01" && players.Length != 4)
			throw new InvalidOperationException("Expected the human and three campaign opponents.");

		// The Null platform may have no in-game chrome. Observe the normal menu action on close.
		if (Ui.Root.GetOrNull("MENU_ROOT") == null)
			Ui.Root.AddChild(new ContainerWidget { Id = "MENU_ROOT" });
		if (Ui.Root.GetOrNull("OPTIONS_BUTTON") == null)
			Ui.Root.AddChild(new MenuButtonWidget(Game.ModData, world) { Id = "OPTIONS_BUTTON" });

		var button = Ui.Root.Get<MenuButtonWidget>("OPTIONS_BUTTON");
		var menu = Ui.Root.Get("MENU_ROOT");
		var originalClick = button.OnClick;
		var local = world.LocalPlayer;
		var originalState = local.WinState;
		var stats = local.PlayerActor.Trait<PlayerStatistics>();
		var initial = (stats.UnitsKilled, stats.UnitsDead, stats.BuildingsDead, stats.BuildingsKilled);
		var events = map == "demon-01";
		var ledger = players.ToDictionary(player => player, player => StartingValues(world, player));
		try
		{
			foreach (var outcome in new[] { WinState.Won, WinState.Lost })
			{
				var checkEvents = events && outcome == WinState.Lost;
				if (checkEvents)
				{
					local.WinState = originalState;
					ExerciseStatistics(world, ledger);
				}

				local.WinState = outcome;
				// Distinct values catch swapped columns that would all read zero at tick 0.
				if (!events && outcome == WinState.Lost)
				{
					(stats.UnitsKilled, stats.UnitsDead, stats.BuildingsDead, stats.BuildingsKilled) = (2, 3, 5, 7);
					var values = ledger[local];
					(values[1], values[2], values[4], values[5]) = (2, 3, 5, 7);
				}

				var collection = outcome == WinState.Won ? $"end-{local.Faction.InternalName}" : "end-defeat";
				var suffix = outcome == WinState.Won ? "win" : "def";
				var file = $"chrome/result-{local.Faction.InternalName}-{suffix}.png";
				var hasSheet = false;
				var widget = campaign ? OpenResult(world, collection, file, out hasSheet) : new PwEndScreenWidget(world, collection, 0);
				Ui.Root.AddChild(widget);
				(string Name, Sprite Race, long[] Values)[] Scores() => ((string Name, Sprite Race, long[] Values)[])typeof(PwEndScreenWidget)
					.GetField("scores", Hidden).GetValue(widget);
				var rows = Scores();
				if (campaign ? rows?.Length != players.Length : rows != null)
					throw new InvalidOperationException($"{map} {outcome}: unexpected results ({rows?.Length ?? 0} rows).");

				if (campaign)
				{
					var key = outcome == WinState.Won ? "options-winstate.victory" : "options-winstate.defeat";
					if ((string)typeof(PwEndScreenWidget).GetField("result", Hidden).GetValue(widget) != FluentProvider.GetMessage(key))
						throw new InvalidOperationException("The outcome label does not match the local player.");

					if (hasSheet)
						sheets++;

					foreach (var player in players)
					{
						var row = rows.Single(r => r.Name == player.ResolvedPlayerName);
						var expected = ledger[player];
						if (row.Race == null || !row.Values.SequenceEqual(expected))
							throw new InvalidOperationException($"{map} {row.Name}: got {string.Join(",", row.Values)}, expected {string.Join(",", expected)}.");
						if (checkEvents)
							Console.WriteLine($"Campaign events {player.InternalName}: {string.Join(",", row.Values)}");
					}

					if (outcome == WinState.Won && rows[0].Name != local.ResolvedPlayerName)
						throw new InvalidOperationException("The winner must lead the table.");
					if (checkEvents && !rows.Select(r => r.Values[7]).SequenceEqual(ledger.Values.Select(v => v[7]).OrderDescending()))
						throw new InvalidOperationException("Defeat rows must rank Primitive ahead of Demon by total score.");

					if (events)
					{
						var kills = stats.UnitsKilled;
						stats.UnitsKilled++;
						widget.Tick();
						Game.Renderer.BeginUI();
						widget.Draw();
						Game.Renderer.EndFrame(null);
						if (!Scores().Single(r => r.Name == local.ResolvedPlayerName).Values.SequenceEqual(ledger[local]))
							throw new InvalidOperationException("The open result table changed after a later kill.");
						stats.UnitsKilled = kills;
						Console.WriteLine($"Frozen results passed: {outcome}, {file}, loaded={hasSheet}.");
					}
				}

				// The engine can open the game-over menu before the player dismisses the table.
				var open = outcome == WinState.Lost ? new ContainerWidget() : null;
				if (open != null)
					menu.AddChild(open);
				if (events)
					foreach (var closeKey in new[] { Keycode.RETURN, Keycode.SPACE, Keycode.ESCAPE })
					{
						CheckInput(widget, campaign, closeKey, button, open != null);
						widget = new PwEndScreenWidget(world, collection, 0);
						Ui.Root.AddChild(widget);
					}

				CheckInput(widget, campaign, null, button, open != null);
				if (!Game.IsCurrentWorld(world) || (open != null && !menu.Children.Contains(open)))
					throw new InvalidOperationException("Closing the screen must return to the in-game mission menu.");
				if (open != null)
					menu.RemoveChild(open);
			}
		}
		finally
		{
			local.WinState = originalState;
			(stats.UnitsKilled, stats.UnitsDead, stats.BuildingsDead, stats.BuildingsKilled) = initial;
			button.OnClick = originalClick;
		}

		Console.WriteLine($"Campaign results passed for {map} ({locale}): victory and defeat, rows={(campaign ? players.Length : 0)}, sheets={sheets}.");
		Game.Exit();
	}
}
