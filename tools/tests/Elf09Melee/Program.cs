// Observe the historical Elf 09 recording conditions or the isolated Lua scenario.
// The observer never issues commands or changes the world.
using System;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Activities;
using OpenRA.Network;
using OpenRA.Traits;

const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
var manager = typeof(Game).GetField("OrderManager", Hidden);
var last = -1;
var retired = false;
var redirected = false;
var survived = false;
Activity parent = null;
Actor original = null;
Activity approach = null;
Actor attacker = null;
Actor replacement = null;
var childProperty = typeof(Activity).GetProperty("ChildActivity", Instance);

var scenario = args.FirstOrDefault() == "--scenario";
if (scenario)
	args = args[1..];

var (map, limit, start, retiredAt, unitId, originalId, blockedId, fallbackId) = scenario
	? ("campaign-triggers-test", 200, 3, 18, 22u, 23u, 24u, 25u)
	: ("elf-09", 6000, 4150, 4170, 151u, 282u, 251u, 291u);
foreach (var pair in new[] { $"Launch.Map={map}", "Launch.Seed=45", $"Launch.MaxTicks={limit}", "Game.Platform=Null" })
	if (args.SingleOrDefault(arg => arg.StartsWith(pair.Split('=')[0] + "=", StringComparison.OrdinalIgnoreCase)) != pair)
		throw new ArgumentException("Required " + pair);

typeof(Game).GetMethod("Initialize", Hidden).Invoke(null, [new Arguments(args)]);
Game.RunAfterTick(Observe);
var result = typeof(Game).GetMethod("Run", Hidden).Invoke(null, null);
Log.Dispose();
Console.WriteLine($"Elf09Melee: retired={retired} redirected={redirected} survived={survived} result={result}");
var expected = scenario ? (int)result == 0 && result.ToString() == "Success"
	: (int)result == 2 && result.ToString() == "TestTickLimit";
return retired && redirected && survived && expected ? 0 : 1;

void Observe()
{
	Game.RunAfterTick(Observe);
	var world = ((OrderManager)manager.GetValue(null))?.World;
	if (world == null || world.Type != WorldType.Regular || world.WorldTick == last)
		return;

	last = world.WorldTick;
	if (last < start || last > retiredAt + 5)
		return;

	var unit = world.Actors.Single(a => a.ActorID == unitId);
	var current = unit.CurrentActivity;
	while (current != null && current.GetType().FullName != "OpenRA.Mods.Pw.Activities.MeleeAttack")
		current = (Activity)childProperty.GetValue(current);
	if (current == null || current.State != ActivityState.Active || current.ChildHasPriority)
		return;

	var type = current.GetType();
	var engaged = (Actor)type.GetField("engaged", Instance).GetValue(current);
	var ordered = (Target)type.GetField("ordered", Instance).GetValue(current);
	var child = (Activity)childProperty.GetValue(current);
	// In the scenario the active stride precedes the cell approach to the same victim.
	var path = scenario && child?.GetType().Name == "Walk" ? child.NextActivity : child;
	var move = path?.GetType().Name == "MoveAdjacentTo"
		? (Target)path.GetType().GetProperty("Target", Instance).GetValue(path)
		: Target.Invalid;
	Console.WriteLine($"W{last} unit={unit.ActorID} ordered={ordered.Actor?.ActorID} engaged={engaged?.ActorID} disposed={engaged?.Disposed} child={child?.GetType().Name} state={child?.State} move={move.Actor?.ActorID}");
	if (last < retiredAt && engaged?.ActorID == originalId && engaged.Info.Name == "elf-ranger" &&
		ordered.Actor == engaged && engaged.IsInWorld && !engaged.Disposed && !engaged.IsDead)
	{
		parent = current;
		original = engaged;
		attacker = unit;
	}

	if (attacker != unit || parent != current || !original.Disposed || original.IsInWorld)
		return;

	if (last == retiredAt && ordered.Actor == original && engaged == original)
	{
		retired = true;
		approach = child;
	}

	if (!retired || ordered.Actor?.ActorID != blockedId || !ordered.IsValidFor(unit))
		return;

	if (engaged == original)
	{
		Console.Error.WriteLine("FAIL: The replacement retained the destroyed engagement.");
		Environment.Exit(1);
	}

	if (engaged != null || child?.State != ActivityState.Active || move.Type != TargetType.Actor ||
		move.Actor.ActorID != fallbackId || move.Actor.IsDead)
		return;

	if (last == retiredAt + 1 && approach != null && approach != child)
	{
		redirected = true;
		approach = child;
		replacement = ordered.Actor;
	}

	if (last == retiredAt + 2 && redirected && child == approach && ordered.Actor == replacement)
		survived = true;
}
