using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using OpenRA.Activities;
using OpenRA.Network;
using OpenRA.Traits;
using OpenRA.Widgets;

[assembly: AssemblyVersion("1.0.0.0")]
namespace OpenRA;

static class Probe
{
    static readonly string Mode = Environment.GetEnvironmentVariable("PW_MODE");
    static readonly int At = int.Parse(Environment.GetEnvironmentVariable("PW_TICK"));
    static string folder = Environment.GetEnvironmentVariable("PW_OUT");
    static int pauseLoops;
    static bool restarted, resumed;
    static readonly bool CombatMap = Environment.GetEnvironmentVariable("PW_MAP") == "combat-test";
    public static bool Load => Mode.StartsWith("load");
    public static string Save => $"combat-{At}.orasav";

    static void Log(string name, string line) =>
        File.AppendAllText(Path.Combine(folder, name), line + "\n");

    public static void Packet(int client, int frame, OrderPacket orders) =>
        Log("orders", $"{client} {frame} {Convert.ToHexString(orders.Serialize(frame))}");

    public static void Resume(World w)
    {
        if (pauseLoops == 0)
            return;
        if (w.WorldTick != 60 || w.OrderManager.SuggestedTimestep != 0)
            throw new InvalidDataException("Replay advanced while paused");
        if (--pauseLoops == 0)
            Speed(w, w.Timestep, "PLAY");
    }

    static Widget controls;

    static void Speed(World w, int interval, string button = null)
    {
        if (button == null)
            w.ReplayTimestep = interval; // No 4x preset in ReplayControlBarLogic.
        else
        {
            if (controls == null)
            {
                var common = Assembly.Load("OpenRA.Mods.Common");
                controls = new ContainerWidget { Id = "REPLAY_PLAYER" };
                new ContainerWidget().AddChild(controls);
                foreach (var id in new[] { "PAUSE", "PLAY", "SLOW", "REGULAR", "FAST", "MAXIMUM" })
                {
                    var b = (Widget)Activator.CreateInstance(common.GetType("OpenRA.Mods.Common.Widgets.ButtonWidget"), Game.ModData);
                    b.Id = "BUTTON_" + id;
                    controls.AddChild(b);
                }
                Activator.CreateInstance(common.GetType("OpenRA.Mods.Common.Widgets.Logic.ReplayControlBarLogic"),
                    controls, w, w.OrderManager);
            }
            var widget = controls.Get("BUTTON_" + button);
            ((Action)widget.GetType().GetField("OnClick").GetValue(widget))();
        }
        if (w.OrderManager.SuggestedTimestep != interval)
            throw new InvalidDataException("Replay timing ignored");
        Log("speed", $"{w.WorldTick} {interval}");
    }

    // Include private flight counters, positions and targets inherited from Bullet.
    static Dictionary<string, string> Fields(object obj)
    {
        var result = new Dictionary<string, string>();
        for (var t = obj.GetType(); t != null; t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.DeclaredOnly |
                BindingFlags.Public | BindingFlags.NonPublic))
            {
                var v = f.GetValue(obj);
                var key = t.Name + "." + f.Name;
                if (v is Actor a)
                    result[key] = a.ActorID.ToString();
                else if (v is Target target)
                    result[key] = target.Type == TargetType.Actor ? $"actor {target.Actor.ActorID}" : target.ToString();
                else if (v is IEnumerable<Actor> actors)
                    result[key] = string.Join(",", actors.Select(x => x.ActorID).Order());
                else if (v is string or WPos or WVec or WDist or WAngle or CPos or Enum || f.FieldType.IsPrimitive)
                    result[key] = v?.ToString();
                else if (v != null && f.FieldType.Name == "ProjectileArgs")
                    result[key] = JsonSerializer.Serialize(Fields(v));
            }
        return result;
    }

    public static void Tick(World w)
    {
        if (w.Type != WorldType.Regular)
            return;
        var tick = w.WorldTick;
        if (w.Paused)
        {
            if (Load && !resumed)
            {
                // Unpausing alone leaves the options menu intercepting gameplay hotkeys.
                var resume = Ui.Root.Get("INGAME_MENU").Get("RESUME");
                ((Action)resume.GetType().GetField("OnClick").GetValue(resume))();
                resumed = true;
            }
            return;
        }

        if (!CombatMap && tick == 2 && !Load && !w.IsReplay)
        {
            var pair = w.Actors.Where(a => a.Info.Name == "primitive-powerman").Take(2).ToArray();
            w.IssueOrder(new Order("Attack", pair[0], Target.FromActor(pair[1]), false));
        }

        var row = new {
            tick, hash = w.SyncHash(), frame = w.OrderManager.NetFrameNumber,
            loading = w.IsLoadingGameSave, last = w.OrderManager.GameSaveLastFrame,
            actors = w.Actors.Select(a => new {
                id = a.ActorID, type = a.Info.Name, owner = a.Owner?.InternalName,
                pos = a.OccupiesSpace == null ? null : a.CenterPosition.ToString(),
                hp = a.TraitOrDefault<IHealth>()?.HP,
                activity = a.CurrentActivity?.ActivitiesImplementing<Activity>()
                    .Select(x => new { type = x.GetType().Name, state = x.State, fields = Fields(x) })
            }),
            effects = w.Effects.Select(e => new { type = e.GetType().Name, fields = Fields(e) })
        };
        Log("world.jsonl", JsonSerializer.Serialize(row));
        if (tick == At && !Load && !w.IsReplay)
            w.RequestGameSave(Save, false);

        if (Mode == "speed")
        {
            if (tick == 60)
            {
                Speed(w, 0, "PAUSE");
                pauseLoops = 4;
            }
            if (tick == 90)
                Speed(w, (int)Math.Ceiling(w.Timestep / 4.0));
            if (tick == 180)
                Speed(w, w.Timestep, "REGULAR");
        }
        if (Mode == "restart" && tick == 1 && !restarted)
            Speed(w, 1, "MAXIMUM");
        if (tick != (CombatMap ? 75 : 300))
            return;
        if (w.OrderManager.Connection is ReplayConnection replay)
        {
            Log("eof", $"{row.frame - 1} {replay.TickCount} {replay.Verified} {replay.Recorded}");
            if (row.frame - 1 != replay.TickCount || replay.Verified != replay.Recorded || replay.Recorded == 0)
                throw new InvalidDataException("Incomplete replay");
        }
        if (Mode == "restart" && !restarted)
        {
            restarted = true;
            folder = Directory.CreateDirectory(Path.Combine(folder, "back")).FullName;
            Game.RestartGame();
            return;
        }
        Game.EndTest(RunStatus.Success, "Combat complete");
    }
}
