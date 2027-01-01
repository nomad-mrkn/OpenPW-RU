using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using OpenRA;
using OpenRA.Network;
using OpenRA.Traits;

const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
var manager = typeof(Game).GetField("OrderManager", Hidden);
var mode = args[0];
var output = args[1];
var file = args[2];
var last = -1;
var saved = false;
var resumed = false;
var held = -1;
typeof(Game).GetMethod("Initialize", Hidden).Invoke(null, [new Arguments(args[3..])]);
if (!Game.IsHeadless)
    throw new InvalidOperationException("Null required");
if (file != "-")
{
    var save = new GameSave(file);
    Console.WriteLine($"INPUT {save.GlobalSettings.Map} {save.LastOrdersFrame} {save.LastSyncFrame} {save.GlobalSettings.RandomSeed}");
    Game.CreateAndStartLocalServer(save.GlobalSettings.Map,
        [Order.FromTargetString("LoadGameSave", Path.GetFileName(file), true), Order.Command($"state {Session.ClientState.Ready}")]);
}
Game.RunAfterTick(Observe);
var result = typeof(Game).GetMethod("Run", Hidden).Invoke(null, null);
Console.WriteLine($"EXIT {result}");
Log.Dispose();
Environment.Exit((int)result);

static string Digest(string data) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
static string Details(Actor a)
{
    var pos = a.OccupiesSpace == null ? "-" : a.CenterPosition.ToString();
    return $"{a.ActorID}|{a.Info.Name}|{a.Owner?.InternalName}|{pos}|{a.TraitOrDefault<IHealth>()?.HP}|{a.CurrentActivity?.GetType().Name}";
}

static string Economy(Player p)
{
    var traits = p.PlayerActor.TraitsImplementing<ISync>().Where(t => t.GetType().Name == "PlayerResources");
    return p.InternalName + "|" + p.WinState + "|" + string.Join(",", traits.Select(t => string.Join(",", new[]{"Cash","Resources","ResourceCapacity","Earned","Spent"}.Select(n => n+"="+t.GetType().GetField(n).GetValue(t)))));
}

void Observe()
{
    Game.RunAfterTick(Observe);
    var om = (OrderManager)manager.GetValue(null);
    var w = om?.World;
    if (w == null || w.Type != WorldType.Regular || om.LocalFrameNumber == last)
        return;
    last = om.LocalFrameNumber;
    var net = om.NetFrameNumber;
    var tick = w.WorldTick;
    var actors = w.Actors.OrderBy(a => a.ActorID).ToArray();
    var units = string.Join("\n", actors.Select(Details));
    var resources = string.Join("\n", w.Players.Select(Economy));
    Console.WriteLine($"OBS {tick} {last} {net} {w.IsLoadingGameSave} {w.Paused} {w.SyncHash()} {w.SharedRandom.Last} {actors.Length} {Digest(units)} {Digest(resources)} {w.Timestep}");
    var hunt = mode is "hunt128" or "hunt132" or "hunt135";
    if (hunt && tick is 128 or 133 or 136 or 384 or 400 or 448)
    {
        // Hunting can differ even when the world hash and actor digest match.
        var dragon = actors.Single(a => a.Owner?.InternalName == "FlightHunter" && a.Info.Name == "elf-dragon");
        var hunter = dragon.TraitsImplementing<IResolveOrder>().Single(t => t.GetType().Name == "PwHunter");
        var hunting = (bool)hunter.GetType().GetProperty("Hunting").GetValue(hunter);
        Console.WriteLine($"HUNT {tick} {hunting}");
    }
    if (hunt || mode is "train" or "assault" or "campaign")
    {
        var (checkpoint, limit) = mode switch
        {
            "campaign" => (12, 340),
            "hunt128" => (128, 450),
            "hunt132" => (132, 450),
            "hunt135" => (135, 450),
            "train" => (285, 1300),
            _ => (1311, 1600)
        };
        if (file == "-" && !saved && tick == checkpoint)
        {
            saved = true;
            Console.WriteLine($"SAVE {tick} {net}");
            w.RequestGameSave("medium.orasav", false);
        }
        if (file == "-" && tick == checkpoint + 1)
            w.SetPauseState(true);
        if (!w.IsLoadingGameSave && w.Paused && !resumed)
        {
            resumed = true;
            Console.WriteLine($"RESUME {tick} {net}");
            w.SetPauseState(false);
        }
        if (tick >= limit || last > 3100)
            Game.Exit();
        return;
    }
    if ((tick == 825 && last % 3 == 1) || tick == 826 || tick == 1050 || tick == 6000)
        File.WriteAllText(Path.Combine(output, $"W{tick}-L{last}.txt"), units + "\n---\n" + resources);
    if (file == "-" || w.IsLoadingGameSave || w.IsGameOver)
        return;
    if (!resumed && w.Paused)
    {
        if (held == -1)
            held = net;
        if (net >= held+4)
        {
            resumed = true;
            Console.WriteLine($"RESUME {tick} {net}");
            w.SetPauseState(false);
        }
    }
    if (mode == "hold" && tick == 1051 && !w.Paused)
    {
        Console.WriteLine($"HOLD {tick} {net}");
        w.SetPauseState(true);
        resumed = false;
        held = -1;
    }
    if ((mode == "hold" || mode == "load") && !saved && tick >= 1050)
    {
        saved = true;
        Console.WriteLine($"SAVE {tick} {net}");
        w.RequestGameSave("next.orasav", false);
    }
    if (tick >= 6000 || last > 6800)
    {
        Console.WriteLine($"LIMIT {tick} {net}");
        Game.Exit();
    }
}
