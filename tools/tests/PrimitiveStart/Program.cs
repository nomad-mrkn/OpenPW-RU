using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

var (engine, mods, support, log, mode) = (args[0], args[1], args[2], args[3], args[4]);
var baseline = mode == "baseline";
var realtime = mode == "realtime";
const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
foreach (var key in new[] { "systemSupportPath", "modernUserSupportPath", "legacyUserSupportPath" })
	typeof(Platform).GetField(key, PrivateStatic).SetValue(null, support);

var tick = typeof(Game).GetMethod("LogicTick", PrivateStatic);
var draw = typeof(Game).GetMethod("RenderTick", PrivateStatic);
var manager = typeof(Game).GetField("OrderManager", PrivateStatic);
var loaded = (Dictionary<string, Assembly>)typeof(ObjectCreator).GetField("ResolvedAssemblies", PrivateStatic).GetValue(null);
foreach (var assembly in new[] { typeof(ProductionQueue).Assembly, typeof(PwMana).Assembly })
{
	using var stream = File.OpenRead(assembly.Location);
	loaded.Add(CryptoUtil.SHA1Hash(stream), assembly);
}

World Current() => ((OrderManager)manager.GetValue(null)).World;
typeof(Game).GetMethod("Initialize", PrivateStatic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", "Game.Platform=Default", "Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		"Graphics.Mode=Windowed", "Graphics.HighResolutionWorldRendering=True", "Graphics.UIScale=1",
		"Graphics.WindowedSize=1280,720", $"Engine.EngineDir={engine}", $"Engine.SupportDir={support}",
		$"Engine.ModSearchPaths={mods}", $"Engine.LogDir={log}", $"Engine.ReplayDir={log}",
	])]);

void Check(bool ok, string message)
{
	Console.WriteLine($"{(ok ? "PASS" : "OBSERVED")} {message}");
	if (!ok && !baseline)
		throw new InvalidOperationException(message);
}

void Wait(Func<bool> test)
{
	var timer = Stopwatch.StartNew();
	while (!test())
	{
		if (timer.Elapsed.TotalSeconds > 120)
			throw new TimeoutException("Game did not reach the requested state");

		tick.Invoke(null, null);
		Thread.Sleep(8);
	}
}

void Select(World w, params Actor[] group)
{
	w.Selection.Combine(w, group, false, false);
	var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", PrivateStatic).GetValue(null);
	renderer.Viewport.Center(group[0].CenterPosition);
	Sync.RunUnsynced(w, Ui.Tick);
}

void Shot(string name)
{
	Sync.RunUnsynced(Current(), Ui.Tick);
	draw.Invoke(null, null);
	draw.Invoke(null, null);
	var file = Path.Combine(log, name + ".png");
	Game.Renderer.SaveScreenshot(file);
	if (!SpinWait.SpinUntil(() => new FileInfo(file) is { Exists: true, Length: > 0 }, TimeSpan.FromSeconds(8)))
		throw new InvalidOperationException("No frame saved");
}

LabelWithTooltipWidget Label(string id) => Ui.Root.Get("SELECTION_PANEL").Get<LabelWithTooltipWidget>(id);

foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", "TRIBE_PRI", "MISSION_01", "STARTGAME_BUTTON" })
	Ui.Root.Get<ButtonWidget>(id).OnClick();
Wait(() => Ui.Root.Children.Any(c => c is PwBriefingWidget));
Ui.Root.Children.OfType<PwBriefingWidget>().Single().HandleKeyPress(new KeyInput { Key = Keycode.ESCAPE, Event = KeyInputEvent.Down });
Wait(() => !Ui.Root.Children.Any(c => c is PwBriefingWidget) && Current().WorldTick > 0 && Ui.Root.GetOrNull("INTERFACE_BAR") != null);
var mission = Current();
var hero = mission.WorldActor.Trait<SpawnMapActors>().Actors["Unit128"];
Check(hero.Owner == mission.LocalPlayer && hero.Info.Name == "primitive-chief", "P01 human Unit128");
var mana = hero.Trait<PwMana>();
Select(mission, hero);
Shot("p01-start");
Check(mana.Mana == 37 && mana.Max == 100 && Label("MANA_VALUE").GetText() == "37/100",
	$"P01 tick={mission.WorldTick} mana={mana.Mana}/{mana.Max} HUD={Label("MANA_VALUE").GetText()}");
for (var i = 0; i < 320; i++)
	mission.Tick();
Check(mana.Mana == 47, $"P01 tick={mission.WorldTick} mana={mana.Mana}");
var openCell = mission.Map.FindTilesInAnnulus(hero.Location, 1, 3).First(c => hero.Info.TraitInfo<MobileInfo>().CanEnterCell(mission, null, c));
var ordinary = mission.CreateActor(hero.Info.Name, [new OwnerInit(mission.LocalPlayer), new LocationInit(openCell)]);
var ordinaryMana = ordinary.Trait<PwMana>();
Check(ordinaryMana.Mana == ordinaryMana.Max, $"Ordinary Chief starts at {ordinaryMana.Mana}/{ordinaryMana.Max}");
var token = ordinary.GrantCondition("jarrmyn");
Check(ordinaryMana.Mana == 37 && ordinaryMana.Spend(7), "Hero condition applies the placement once");
ordinary.RevokeCondition(token);
ordinary.GrantCondition("jarrmyn");
Check(ordinaryMana.Mana == 30, "Re-enabling the condition preserves spent mana");
Game.Disconnect();

var map = Game.ModData.MapCache.Single(m => Path.GetFileName(m.Path) == "2-one-vs-one");
Game.CreateAndStartLocalServer(map.Uid,
[
	Order.Command("slot_bot Multi1 0 easy"),
	Order.Command("faction 0 primitive"),
	Order.Command("spawn 0 1"),
	Order.Command("faction 1 demon"),
	Order.Command($"state {Session.ClientState.Ready}"),
]);
Wait(() => Current()?.Map.Uid == map.Uid && Current().WorldTick > 1);
var w = Current();
var hq = w.Actors.Single(a => a.Owner == w.LocalPlayer && a.Info.Name == "primitive-sanctuary");
var workers = w.Actors.Where(a => a.Owner == w.LocalPlayer && a.Info.Name == "primitive-buildman").ToArray();
var hp = hq.Trait<Health>();
Select(w, workers);
Shot("workers");
Check(workers.Length == 5 && workers.Select(a => a.Location).Distinct().Count() == 5 &&
	workers.All(a => a.Location.Y == hq.Location.Y + 4 && a.Location.X >= hq.Location.X && a.Location.X < hq.Location.X + 6),
	$"Sanctuary {hq.Location}, workers {string.Join(" ", workers.Select(a => $"{a.ActorID}@{a.Location}"))}");

var field = typeof(Health).GetField("notifyDamage", BindingFlags.Instance | BindingFlags.NonPublic);
var hits = new Hits();
field.SetValue(hp, ((INotifyDamage[])field.GetValue(hp)).Append(hits).ToArray());
foreach (var worker in workers)
	worker.ResolveOrder(new Order("ForceAttack", worker, Target.FromActor(hq), false));
Select(w, hq);
var start = w.WorldTick;
var samples = new Queue<int>([3050, 3000, 2950, 2000, 1950, 1850]);
bool Running() => w.WorldTick - start < 4800 && samples.Count > 0;
void Sample()
{
	if (hp.HP > samples.Peek())
		return;

	samples.Dequeue();
	Shot("hp-" + hp.HP);
	var actual = Label("HEALTH_VALUE").GetColor().ToArgb();
	var expected = hp.HP >= 3000 ? 0xff00ff00 : hp.HP >= 2000 ? 0xfff7f300 : 0xffff0000;
	Check((uint)actual == expected, $"HP={hp.HP} color={actual:x8} tick={w.WorldTick}");
}

void Observe()
{
	Sample();
	if (Running())
		Game.RunAfterDelay(120, Observe);
	else
		Game.Exit();
}

if (realtime)
{
	Game.RunAfterDelay(120, Observe);
	typeof(Game).GetMethod("Run", PrivateStatic).Invoke(null, null);
}
else
	while (Running())
	{
		w.Tick();
		Sample();
	}

File.WriteAllLines(Path.Combine(log, "hits.csv"), hits.Events.Select(e => $"{e.Tick},{e.Actor},{e.Amount},{e.Hp},{e.Ms}").Prepend("tick,actor,damage,hp,elapsed_ms"));
foreach (var worker in workers)
{
	var landed = hits.Events.Where(e => e.Actor == worker.ActorID).ToList();
	Check(landed.Count > 1 && landed.All(e => e.Amount == 10) && landed.Zip(landed.Skip(1)).All(pair => pair.Second.Tick - pair.First.Tick == 58),
		$"Worker {worker.ActorID} lands 10 HP every 58 ticks");
	Console.WriteLine($"Worker {worker.ActorID} at {worker.Location} hits={landed.Count} damage={landed.Sum(e => e.Amount)} " +
		$"first={landed.FirstOrDefault().Tick} last={landed.LastOrDefault().Tick} activity={worker.CurrentActivity}");
}

Check(samples.Count == 0, $"Reached the red HP band, final={hp.HP}");
if (samples.Count == 0)
{
	var a = hits.Events.First(e => e.Hp <= 3000);
	var b = hits.Events.First(e => e.Hp <= 2000);
	var sec = (b.Tick - a.Tick) * w.Timestep / 1000d;
	var rate = (a.Hp - b.Hp) / sec;
	Check(rate >= 23 && rate <= 25, $"Timestep={w.Timestep} ms HP {a.Hp} -> {b.Hp} over {sec:F3} simulation seconds, {rate:F3} HP/s");
	if (realtime)
	{
		var seconds = (b.Ms - a.Ms) / 1000d;
		var measured = (a.Hp - b.Hp) / seconds;
		Check(measured >= 22 && measured <= 26, $"HP {a.Hp} -> {b.Hp} in {seconds:F3} wall seconds, {measured:F3} HP/s");
	}
}

if (!realtime)
{
	Game.Disconnect();
	Game.Exit();
	typeof(Game).GetMethod("Run", PrivateStatic).Invoke(null, null);
}
Console.WriteLine("PRIMITIVE_START COMPLETE");
Environment.Exit(0);

sealed class Hits : INotifyDamage
{
	readonly Stopwatch clock = Stopwatch.StartNew();
	public readonly List<(int Tick, uint Actor, int Amount, int Hp, long Ms)> Events = new();

	public void Damaged(Actor self, AttackInfo e) =>
		Events.Add((self.World.WorldTick, e.Attacker.ActorID, e.Damage.Value, self.Trait<Health>().HP, clock.ElapsedMilliseconds));
}
