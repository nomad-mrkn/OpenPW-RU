using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using OpenRA;
using OpenRA.Network;
using OpenRA.Traits;
using OpenRA.Widgets;

// DOTNET_STARTUP_HOOKS requires this type in the global namespace.
// Samples once per world tick from frame-end tasks and issues real orders through world.IssueOrder,
// so the engine records every order in its replay and replays/order logs stay in the configured folders.
#pragma warning disable CA1050
public static class StartupHook
{
	static bool started;
	static System.Threading.Timer watchdogTimer;
	static string specPath;
	static string outDir;
	static JsonElement spec;
	static string scenario;
	static List<Actor> units = [];
	static int startWorldTick = -1;
	static bool briefingSeen;
	static int initWorldTick = -1;
	static List<string> traceRows = [];
	static List<string> orderRows = [];
	static Dictionary<string, object> meta = new();
	static int clearedActors;

	public static void Initialize()
	{
		specPath = Environment.GetEnvironmentVariable("PW_MOV_SPEC");
		outDir = Environment.GetEnvironmentVariable("PW_MOV_OUT");
		if (string.IsNullOrEmpty(specPath) || string.IsNullOrEmpty(outDir))
			return;

		Game.AfterGameStart += Start;

		File.WriteAllText(Path.Combine(outDir, "init.txt"), "Initialize entered\n");
		var watchdogSeconds = int.TryParse(Environment.GetEnvironmentVariable("PW_MOV_WATCHDOG"), out var ws) ? ws : 240;
		watchdogTimer = new System.Threading.Timer(_ =>
		{
			try
			{
				var om = OrderManager();
				var w = om?.World;
				var lines = new List<string>
				{
					$"started={started} initWorldTick={initWorldTick}",
					$"om null={om == null} localFrame={om?.LocalFrameNumber} netFrame={om?.NetFrameNumber} suggestedTs={om?.SuggestedTimestep}",
					$"world null={w == null} worldTick={w?.WorldTick} paused={w?.Paused} type={w?.Type} disposing={w?.Disposing}",
				};
				File.WriteAllLines(Path.Combine(outDir, "watchdog.txt"), lines);
			}
			catch (Exception ex)
			{
				try { File.WriteAllText(Path.Combine(outDir, "watchdog.txt"), ex.ToString()); } catch { }
			}
			Environment.Exit(42);
		}, null, TimeSpan.FromSeconds(watchdogSeconds), System.Threading.Timeout.InfiniteTimeSpan);
	}

	static OrderManager OrderManager() =>
		(OrderManager)typeof(Game).GetField("OrderManager", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);

	static void Start()
	{
		if (started)
			return;

		var om = OrderManager();
		var world = om?.World;
		if (world == null || world.Type != WorldType.Regular)
			return;

		started = true;
		File.AppendAllText(Path.Combine(outDir, "init.txt"), $"Start regular world {world.Map.Package?.Name} at worldTick {world.WorldTick} paused {world.Paused}\n");
		Game.AfterGameStart -= Start;
		spec = JsonDocument.Parse(File.ReadAllText(specPath)).RootElement.Clone();
		scenario = spec.GetProperty("scenario").GetString();
		Directory.CreateDirectory(outDir);
		meta["scenario"] = scenario;
		meta["map"] = world.Map.Package?.Name ?? "";
		meta["map_uid"] = world.Map.Uid;
		meta["locale_env"] = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE") ?? "";
		meta["seed"] = world.LobbyInfo.GlobalSettings.RandomSeed;
		meta["net_frame_interval"] = world.LobbyInfo.GlobalSettings.NetFrameInterval;
		meta["timestep"] = OrderManager().SuggestedTimestep;

		orderRows.Add("world_tick,rel_world_tick,kind,actor_ids,order_string,target_wx,target_wy,target_type,extra_data,target_cell_x,target_cell_y");
		traceRows.Add("world_tick,rel_world_tick,orig_tick,actor_id,type,cell_x,cell_y,pos_x,pos_y,stock_px_x,stock_px_y,is_idle,activity,striding,stride_frame");

		Game.RunAfterTick(() => OnFrame(world));
	}

	static World CurrentWorld() => OrderManager().World;

	static void CloseBriefingIfOpen(World w)
	{
		if (!Ui.Root.Children.Any(c => c.GetType().Name == "PwBriefingWidget"))
			return;

		briefingSeen = true;
		Sync.RunUnsynced(w, () =>
		{
			Ui.HandleKeyPress(new KeyInput { Key = Keycode.ESCAPE, Event = KeyInputEvent.Down });
			Ui.HandleKeyPress(new KeyInput { Key = Keycode.ESCAPE, Event = KeyInputEvent.Up });
		});
	}

	static void OnFrame(World w)
	{
		// Game.RunAfterTick runs once per logic tick via PerformDelayedActions (never in a drain loop),
		// and the queue entry is removed before invocation, so re-queuing runs on the next logic tick.
		if (w == null || w.Disposing)
			return;

		if (w.WorldTick == lastSampledWorldTick)
		{
			Game.RunAfterTick(() => OnFrame(w));
			return;
		}
		lastSampledWorldTick = w.WorldTick;

		try
		{
			CloseBriefingIfOpen(w);

			if (initWorldTick < 0)
			{
				var minInitTick = spec.TryGetProperty("init_world_tick", out var it) ? it.GetInt32() : 10;
				if (w.WorldTick < minInitTick)
				{
					Game.RunAfterTick(() => OnFrame(w));
					return;
				}

				Sync.RunUnsynced(w, () => InitScenario(w));
				initWorldTick = w.WorldTick;
				startWorldTick = w.WorldTick;
			}

			var relW = w.WorldTick - startWorldTick;
			RunScheduled(w, relW);
			Sample(w, relW);

			var durationW = spec.GetProperty("duration_world_ticks").GetInt32();
			if (relW >= durationW)
			{
				Flush(w);
				Game.EndTest(RunStatus.Success, $"MOVEMENT PROBE DONE {scenario} world tick {w.WorldTick}");
				return;
			}

			if (relW % 25 == 0)
				Flush(w);
		}
		catch (Exception e)
		{
			File.WriteAllText(Path.Combine(outDir, "fatal.txt"), e.ToString());
			throw;
		}

		Game.RunAfterTick(() => OnFrame(w));
	}

	static Player PickOwner(World w)
	{
		if (spec.TryGetProperty("owner", out var o))
		{
			var byName = w.Players.FirstOrDefault(p => p.InternalName == o.GetString());
			if (byName != null)
				return byName;
		}
		if (w.LocalPlayer != null && !w.LocalPlayer.NonCombatant)
			return w.LocalPlayer;
		return w.Players.First(p => p.Playable && !p.NonCombatant && !p.IsBot);
	}

	static void InitScenario(World w)
	{
		var owner = PickOwner(w);
		meta["owner"] = owner.InternalName;
		meta["briefing_closed"] = briefingSeen;
		if (spec.TryGetProperty("explore_all", out var ea) && ea.GetBoolean())
			owner.Shroud.ExploreAll();
		units = new List<Actor>();

		// Clear pre-existing mobile actors on skirmish scenarios that spawn their own group.
		if (spec.TryGetProperty("clear_mobile", out var cm) && cm.GetBoolean())
		{
			foreach (var a in w.Actors.ToArray())
				if (a.IsInWorld && a != w.WorldActor && a.TraitsImplementing<object>().Any(t => t.GetType().Name == "Mobile"))
				{
					a.Dispose();
					clearedActors++;
				}
			meta["cleared_mobile_actors"] = clearedActors;
		}

		var mode = spec.GetProperty("setup").GetString();
		if (mode == "named")
		{
			foreach (var u in spec.GetProperty("units").EnumerateArray())
			{
				var cx = u.GetProperty("cell").GetProperty("x").GetInt32();
				var cy = u.GetProperty("cell").GetProperty("y").GetInt32();
				var cell = new CPos(cx, cy);
				var typeName = u.GetProperty("type").GetString();
				var found = w.Actors.FirstOrDefault(a => a.IsInWorld && a.Info.Name == typeName && a.Location == cell && a.Owner == owner)
					?? w.Actors.FirstOrDefault(a => a.IsInWorld && a.Info.Name == typeName && a.Location == cell);
				if (found == null)
					throw new InvalidOperationException($"Named scenario unit not found: {typeName} at {cell}");

				if (u.TryGetProperty("stock_pos", out var sp) && sp.ValueKind == JsonValueKind.Array)
				{
					AlignToStockPixel(w, found, sp[0].GetDouble(), sp[1].GetDouble());
				}
				units.Add(found);
			}
		}
		else if (mode == "spawn")
		{
			var locs = spec.GetProperty("spawn_cells");
			foreach (var item in locs.EnumerateArray())
			{
				var cell = new CPos(item[0].GetInt32(), item[1].GetInt32());
				var type = spec.GetProperty("spawn_type").GetString();
				if (spec.TryGetProperty("spawn_types", out var st))
					type = st.EnumerateArray().Skip(units.Count).First().GetString();
				var a = w.CreateActor(type, [new LocationInit(cell), new OwnerInit(owner), new OpenRA.Mods.Common.FacingInit(WAngle.Zero)]);
				units.Add(a);
			}
		}
		else if (mode == "find")
		{
			var type = spec.GetProperty("spawn_type").GetString();
			var ownerName = spec.GetProperty("owner_name").GetString();
			units = w.Actors.Where(a => a.IsInWorld && a.Info.Name == type && a.Owner.InternalName == ownerName)
				.OrderBy(a => a.ActorID).ToList();
			if (units.Count == 0)
				throw new InvalidOperationException($"find setup found no {type} for {ownerName}");
		}

		meta["units"] = units.Select(a => new
		{
			actor_id = a.ActorID,
			type = a.Info.Name,
			cell_x = a.Location.X,
			cell_y = a.Location.Y,
			pos_x = a.CenterPosition.X,
			pos_y = a.CenterPosition.Y,
		}).ToArray();
	}

	static void AlignToStockPixel(World w, Actor a, double stockX, double stockY)
	{
		// Stock px -> OpenPW world pixels adds the map border in pixels, then WDist = 32 per pixel.
		var borderX = w.Map.Bounds.Left * 32.0;
		var borderY = w.Map.Bounds.Top * 32.0;
		var wpos = new WPos((int)Math.Round((stockX + borderX) * 32), (int)Math.Round((stockY + borderY) * 32), 0);
		dynamic mobile = a.TraitsImplementing<object>().First(t => t.GetType().Name == "Mobile");
		var cell = w.Map.CellContaining(wpos);
		SubCell sub = mobile.ToSubCell;
		mobile.SetLocation(cell, sub, cell, sub);
		mobile.SetCenterPosition(a, wpos);
	}

	static void RunScheduled(World w, int relW)
	{
		foreach (var ev in spec.GetProperty("events").EnumerateArray())
		{
			if (ev.GetProperty("rel_w").GetInt32() != relW)
				continue;

			var kind = ev.GetProperty("kind").GetString();
			if (kind == "gui_right")
			{
				var wx = ev.GetProperty("world_px_x").GetInt32();
				var wy = ev.GetProperty("world_px_y").GetInt32();
				// OpenPW worldPixel is in original pixel units (32 per cell) in the bordered map frame.
				var worldPixel = new int2(wx, wy);
				var cell = w.Map.CellContaining(new WPos(wx * 32, wy * 32, 0));
				Sync.RunUnsynced(w, () =>
				{
					worldSelect(w, units);
					var mi = new MouseInput(MouseInputEvent.Up, MouseButton.Right, worldPixel, worldPixel, Modifiers.None, 1);
					var orders = w.OrderGenerator.Order(w, cell, worldPixel, mi).ToArray();
					LogGivenOrders(w, relW, "gui-given", orders);
					foreach (var o in orders)
						if (o != null)
							w.IssueOrder(o);
					LogIssuedOrders(w, relW, "gui-issued", orders);
				});
			}
			else if (kind == "order_move")
			{
				// Individual Move orders, optionally to an exact pixel position (WDist = 32 * px) or a cell.
				var evUnits = ev.GetProperty("unit_indices").EnumerateArray().Select(x => units[x.GetInt32()]).ToArray();
				foreach (var a in evUnits)
				{
					Target target;
					if (ev.TryGetProperty("px_x", out var px))
					{
						var borderX = w.Map.Bounds.Left * 32;
						var borderY = w.Map.Bounds.Top * 32;
						var wpos = new WPos((px.GetInt32() + borderX) * 32, (ev.GetProperty("px_y").GetInt32() + borderY) * 32, 0);
						target = Target.FromPos(wpos);
					}
					else
					{
						var cell = new CPos(ev.GetProperty("cell_x").GetInt32(), ev.GetProperty("cell_y").GetInt32());
						target = Target.FromCell(w, cell);
					}

					var o = new Order("Move", a, target, false);
					LogIssuedOrders(w, relW, "direct-move", [o]);
					w.IssueOrder(o);
				}
			}
		}
	}

	static void worldSelect(World w, List<Actor> actors) => w.Selection.Combine(w, actors.ToArray(), false, false);

	static void LogGivenOrders(World w, int relW, string kind, Order[] orders) => LogOrders(w, relW, kind, orders);
	static void LogIssuedOrders(World w, int relW, string kind, Order[] orders) => LogOrders(w, relW, kind, orders);

	static void LogOrders(World w, int relW, string kind, IEnumerable<Order> orders)
	{
		var inv = CultureInfo.InvariantCulture;
		foreach (var o in orders)
		{
			if (o == null)
				continue;
			var ids = o.Subject != null ? o.Subject.ActorID.ToString(inv) : "-";
			var pos = o.Target.Type == TargetType.Terrain || o.Target.Type == TargetType.Actor ? o.Target.CenterPosition : WPos.Zero;
			var cell = w.Map.CellContaining(pos);
			orderRows.Add(string.Join(",",
				w.WorldTick.ToString(inv), relW.ToString(inv), kind, ids, o.OrderString,
				pos.X.ToString(inv), pos.Y.ToString(inv), o.Target.Type.ToString(), o.ExtraData.ToString(inv),
				cell.X.ToString(inv), cell.Y.ToString(inv)));
		}
	}

	static int lastSampledWorldTick = -1;

	static void Sample(World w, int relW)
	{
		var inv = CultureInfo.InvariantCulture;
		var bx = w.Map.Bounds.Left * 32;
		var by = w.Map.Bounds.Top * 32;
		foreach (var a in units)
		{
			var pos = a.CenterPosition;
			var cell = a.Location;
			var spx = (pos.X - bx * 32) / 32.0;
			var spy = (pos.Y - by * 32) / 32.0;
			var act = a.CurrentActivity;
			var actName = act == null ? "none" : (act.GetType().DeclaringType?.Name != null ? act.GetType().DeclaringType.Name + "+" : "") + act.GetType().Name;
			var stride = a.TraitsImplementing<object>().FirstOrDefault(t => t.GetType().Name == "PwGroundStride" || t.GetType().Name == "PwAirStride");
			var striding = stride != null && (bool)stride.GetType().GetProperty("Striding").GetValue(stride);
			var sframe = stride != null ? (int)stride.GetType().GetProperty("Frame").GetValue(stride) : -1;
			traceRows.Add(string.Join(",",
				w.WorldTick.ToString(inv), relW.ToString(inv), (relW / 2).ToString(inv),
				a.ActorID.ToString(inv), a.Info.Name,
				cell.X.ToString(inv), cell.Y.ToString(inv),
				pos.X.ToString(inv), pos.Y.ToString(inv),
				spx.ToString("0.###", inv), spy.ToString("0.###", inv),
				a.IsIdle ? "1" : "0", actName, striding ? "1" : "0", sframe.ToString(inv)));
		}
	}

	static void Flush(World w)
	{
		File.WriteAllLines(Path.Combine(outDir, "trace.csv"), traceRows);
		File.WriteAllLines(Path.Combine(outDir, "orders.csv"), orderRows);
		File.WriteAllText(Path.Combine(outDir, "meta.json"), JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }));
	}
}
