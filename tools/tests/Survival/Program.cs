using System;
using System.Linq;
using System.Reflection;
using System.Text;
using OpenRA;
using OpenRA.Mods.Common.Traits;
using OpenRA.Network;
using OpenRA.Traits;

Console.OutputEncoding = Encoding.UTF8;
var mission = new Arguments(args[1..]).GetValue("Launch.Map", null);
var policy = args[0];
var expected = mission switch
{
	"demon-03" => "shelter",
	"elf-03" => "scatter",
	"elf-10" => "local",
	"primitive-01" => "protect",
	"primitive-04" => "cover",
	"primitive-09" => "south",
	"tyrano-12" => "guard",
	_ => "idle"
};

if (policy != "idle" && policy != expected)
	throw new ArgumentException($"Unsupported policy {policy} for {mission}");

// The pinned engine exposes AfterGameStart but keeps the active order manager internal.
Game.AfterGameStart += OnStart;
var result = Game.InitializeAndRun(args[1..]);
Log.Dispose();
return (int)result;

void OnStart()
{
	var field = typeof(Game).GetField("OrderManager", BindingFlags.Static | BindingFlags.NonPublic);
	if (field?.GetValue(null) is not OrderManager { World: { Type: WorldType.Regular } world })
		return;

	var player = world.LocalPlayer;
	var objectives = player.PlayerActor.Trait<MissionObjectives>().Objectives;
	Console.WriteLine($"START {mission} {policy} W{world.WorldTick}");
	foreach (var task in objectives)
		Console.WriteLine($"OBJECTIVE {task.Description}");

	if (policy == "idle")
		return;

	var last = -1;
	Game.RunAfterTick(Observe);

	void Observe()
	{
		Game.RunAfterTick(Observe);
		var t = world.WorldTick;
		if (t == last || t < 100 || t % 50 != 0 || world.Paused)
			return;

		last = t;
		var units = world.Actors.Where(a => a.Owner == player && a.IsInWorld && !a.IsDead &&
			a.TraitOrDefault<IHealth>() != null && a.CanBeViewedByPlayer(player) &&
			(a.TraitOrDefault<Mobile>() != null || a.TraitOrDefault<Aircraft>() != null)).ToArray();

		foreach (var unit in units)
		{
			var name = unit.Info.Name;
			var pos = unit.Location;

			void Issue(string order, Target target)
			{
				world.IssueOrder(new Order(order, unit, target, false));
				Console.WriteLine($"ORDER W{t} {order} {unit.ActorID} {name} {target}");
			}

			void Move(int x, int y)
			{
				var cell = new CPos(x, y);
				if (world.Map.Contains(cell))
					Issue("Move", Target.FromCell(world, cell));
			}

			void Hold()
			{
				if (unit.TraitsImplementing<object>().Any(trait => trait.GetType().Name == "PwHold"))
					Issue("PwHold", Target.Invalid);
			}

			switch (policy)
			{
				case "shelter" when name == "demon-devil":
					if (t == 1800)
						Move(5, 122);
					if (t == 3000)
						Hold();
					break;
				case "protect" when name is "primitive-chief" or "primitive-powerman":
					if (t == 500)
						Move(name == "primitive-chief" ? 48 : 57, 89);
					if (t == 1400)
						Hold();
					break;
				case "cover" when name == "primitive-knight":
					if (t == 500)
						Move(8, 7);
					if (t == 1500)
						Hold();
					break;
				case "south" when name != "primitive-powerman" && t % 200 == 100 && t < 4600:
					Move(Math.Min(223, pos.X + 12), Math.Min(225, pos.Y + 12));
					break;
				case "scatter":
					var bounds = world.Map.Bounds;
					if (t == 300)
						Move(pos.X < 90 ? bounds.Left + 6 : bounds.Right - 7, pos.Y < 89 ? bounds.Top + 6 : bounds.Bottom - 7);
					if (t == 2400)
						Hold();
					break;
				case "local":
					if (name == "elf-wizard" && t == 500)
					{
						if (pos.X < 99 && pos.Y >= 105)
							Move(100, 171);
						else
							Move(164, 111);
					}

					if (t == 2800)
						Hold();

					// On main the eastern group comes under fire before the archived W4750 retreat.
					if (name == "elf-wizard" && t == 3400 && pos.X >= 140)
						Move(204, 85 + Array.IndexOf(units, unit) % 4 * 20);
					if (name == "elf-wizard" && t == 5000 && pos.X >= 185)
						Move(204, pos.Y < 114 ? 35 : 180);
					break;
				case "guard" when name == "tyrano-tyranos":
					if (t == 2400)
						Hold();
					if (t == 3000)
						Move(31, 21);
					break;
				case "guard" when name == "tyrano-pteras":
					if (t == 1600)
						Move(61, 44);
					var leader = units.FirstOrDefault(u => u.Info.Name == "tyrano-tyranos");
					if (leader == null || t < 1800 || t % 100 != 0)
						break;

					var enemy = world.Actors.Where(u => u.IsInWorld && !u.IsDead && u.Owner != null &&
						u.Owner.RelationshipWith(player) == PlayerRelationship.Enemy &&
						u.TraitOrDefault<IHealth>() != null && u.CanBeViewedByPlayer(player) &&
						player.Shroud.IsVisible(u.Location) && !world.FogObscures(u) && u.IsTargetableBy(unit))
						.OrderBy(u => (u.Location - leader.Location).LengthSquared).FirstOrDefault();
					if (enemy != null)
						Issue("Attack", Target.FromActor(enemy));
					break;
			}
		}
	}
}
