// Observe a destroyed target replacement in the supplied OpenPW campaign.
// No commands or world mutations. Run with the stock runtime configuration.
// This fixture depends on the Elf 09 map revision, actor IDs and seed 45.
// Return 0 only after observing replacement and reaching the requested tick cap.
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

foreach (var pair in new[] { "Launch.Map=elf-09", "Launch.Seed=45", "Launch.MaxTicks=6000", "Game.Platform=Null" })
	if (args.SingleOrDefault(arg => arg.StartsWith(pair.Split('=')[0] + "=", StringComparison.OrdinalIgnoreCase)) != pair)
		throw new ArgumentException("Required " + pair);

typeof(Game).GetMethod("Initialize", Hidden).Invoke(null, [new Arguments(args)]);
Game.RunAfterTick(Observe);
var result = typeof(Game).GetMethod("Run", Hidden).Invoke(null, null);
Log.Dispose();
Console.WriteLine($"Elf09Melee: retired={retired} redirected={redirected} survived={survived} result={result}");
return retired && redirected && survived && (int)result == 2 && result.ToString() == "TestTickLimit" ? 0 : 1;

void Observe()
{
	Game.RunAfterTick(Observe);
	var world = ((OrderManager)manager.GetValue(null))?.World;
	if (world == null || world.Type != WorldType.Regular || world.WorldTick == last)
		return;

	last = world.WorldTick;
	if (last < 4150 || last > 4175)
		return;

	var unit = world.Actors.Single(a => a.ActorID == 151);
	var current = unit.CurrentActivity;
	while (current != null && current.GetType().FullName != "OpenRA.Mods.Pw.Activities.MeleeAttack")
		current = (Activity)childProperty.GetValue(current);
	if (current == null || current.State != ActivityState.Active || current.ChildHasPriority)
		return;

	var type = current.GetType();
	var engaged = (Actor)type.GetField("engaged", Instance).GetValue(current);
	var ordered = (Target)type.GetField("ordered", Instance).GetValue(current);
	var child = (Activity)childProperty.GetValue(current);
	var move = child?.GetType().Name == "MoveAdjacentTo"
		? (Target)child.GetType().GetProperty("Target", Instance).GetValue(child)
		: Target.Invalid;
	Console.WriteLine($"W{last} unit={unit.ActorID} ordered={ordered.Actor?.ActorID} engaged={engaged?.ActorID} disposed={engaged?.Disposed} child={child?.GetType().Name} state={child?.State} move={move.Actor?.ActorID}");
	if (last < 4170 && engaged?.ActorID == 282 && engaged.Info.Name == "elf-ranger" &&
		ordered.Actor == engaged && engaged.IsInWorld && !engaged.Disposed && !engaged.IsDead)
	{
		parent = current;
		original = engaged;
		attacker = unit;
	}

	if (attacker != unit || parent != current || !original.Disposed || original.IsInWorld)
		return;

	if (last == 4170 && ordered.Actor == original && engaged == original)
	{
		retired = true;
		approach = child;
	}

	if (!retired || ordered.Actor?.ActorID != 251 || !ordered.IsValidFor(unit))
		return;

	if (engaged == original)
	{
		Console.Error.WriteLine("FAIL: The replacement retained the destroyed engagement.");
		Environment.Exit(1);
	}

	if (engaged != null || child?.State != ActivityState.Active || move.Type != TargetType.Actor ||
		move.Actor.ActorID != 291 || move.Actor.IsDead)
		return;

	if (last == 4171 && approach != null && approach != child)
	{
		redirected = true;
		approach = child;
		replacement = ordered.Actor;
	}

	if (last == 4172 && redirected && child == approach && ordered.Actor == replacement)
		survived = true;
}
