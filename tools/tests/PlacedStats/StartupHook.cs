// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

// Run with DOTNET_STARTUP_HOOKS on freshly converted campaign maps under Game.Platform=Null.
// The expected values come from the live OBC slots in Jw2_06.trc, before the first tick.
public static class StartupHook
{
	public static void Initialize() => Game.AfterGameStart += Probe;

	static void Probe()
	{
		var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
		var world = renderer.World;
		if (world.Type != WorldType.Regular)
			return;

		if (!Game.IsHeadless || world.WorldTick != 0)
			throw new InvalidOperationException("Expected the Null platform at tick 0.");

		var map = Path.GetFileName(world.Map.Package.Name);
		var units = world.WorldActor.Trait<SpawnMapActors>().Actors;
		var panel = Game.ModData.ObjectCreator.FindType("SelectionPanelLogic");
		int Stat(Actor actor, string name) => (int)panel.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, [actor]);

		void Check(string key, int hp, int maximum, int attack, int armor)
		{
			var actor = units[key];
			var health = actor.Trait<Health>();
			if (health.HP != hp || health.DisplayHP != hp || health.MaxHP != maximum ||
				Stat(actor, "Attack") != attack || Stat(actor, "Armor") != armor)
				throw new InvalidOperationException($"{map} {key} expected {hp}/{maximum} HP, attack {attack}, armour {armor}.");

			health.InflictDamage(actor, actor, new Damage(20), false);
			if (health.HP != hp - 20)
				throw new InvalidOperationException($"{map} {key} scaled a 20-point hit.");

			health.InflictDamage(actor, actor, new Damage(-maximum), false);
			if (health.HP != maximum)
				throw new InvalidOperationException($"{map} {key} healed to {health.HP}, expected {maximum}.");
		}

		void CheckWorker(string key, int x, int y, int counter)
		{
			var actor = units[key];
			var placement = actor.TraitsImplementing<INotifyCreated>().Single(t => t.GetType().Name == "PwWorkerPlacement");
			var initial = (int?)placement.GetType().GetProperty("InitialCounter").GetValue(placement);
			// The installer adds one border cell. Each original pixel spans 32 world units.
			var cell = new CPos(1 + x / 32, 1 + y / 32);
			if (actor.Location != cell || actor.CenterPosition.X != (32 + x) * 32 ||
				actor.CenterPosition.Y != (32 + y) * 32 || initial != counter || !actor.IsIdle)
				throw new InvalidOperationException($"{map} {key} expected idle at pixel {x},{y} with counter {counter}.");
		}

		switch (map)
		{
			case "tyrano-01":
				Check("Unit31", 80, 150, 30, 0);
				Check("Unit66", 150, 150, 15, 0);
				break;
			case "demon-01":
				Check("Unit2", 1000, 1000, 150, 10);
				Check("Unit17", 700, 700, 90, 30);
				Check("Unit19", 300, 300, 50, 25);
				break;
			case "demon-06":
				var skeleton = units["Unit135"];
				var health = skeleton.Trait<Health>();
				const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
				var limit = Game.ModData.ObjectCreator.FindType("PwPlacedStats").GetMethod("HealthLimit", Hidden);
				var score = Game.ModData.ObjectCreator.FindType("PwPrimarySelection").GetMethod("Score", Hidden);
				var strength = Game.ModData.ObjectCreator.FindType("PwReleaseCheats").GetMethod("Strength", Hidden);
				void CheckSkeleton(int hp)
				{
					var cap = (int)limit.Invoke(null, [skeleton, health]);
					if (health.HP != hp || cap != 60 || health.MaxHP != Math.Max(60, hp))
						throw new InvalidOperationException($"{map} Unit135 expected {hp}/60, got {health.HP}/{cap}.");

					if ((uint)score.Invoke(null, [skeleton]) != 84 || (long)strength.Invoke(null, [skeleton]) != 84)
						throw new InvalidOperationException($"{map} Unit135 changed its selection or cheat rank.");
				}

				CheckSkeleton(90);
				if (health.DisplayHP != 90 || Stat(skeleton, "Attack") != 22 || Stat(skeleton, "Armor") != 2)
					throw new InvalidOperationException($"{map} Unit135 has incorrect starting stats.");

				health.InflictDamage(skeleton, skeleton, new Damage(1), false);
				CheckSkeleton(89);
				health.InflictDamage(skeleton, skeleton, new Damage(-100), false);
				CheckSkeleton(89);
				health.InflictDamage(skeleton, skeleton, new Damage(77), false);
				CheckSkeleton(12);
				health.InflictDamage(skeleton, skeleton, new Damage(-100), false);
				CheckSkeleton(60);
				break;
			case "primitive-01":
				CheckWorker("Unit35", 2062, 2645, 8);
				CheckWorker("Unit38", 2062, 2727, 46);
				CheckWorker("Unit55", 2150, 2779, 0);
				Check("Unit56", 150, 150, 30, 5);
				Check("Unit128", 300, 300, 40, 10);
				Check("Unit125", 80, 80, 25, 0);
				break;
			default:
				throw new InvalidOperationException($"No placed stat expectations for {map}.");
		}

		Console.WriteLine($"Placed stats passed for {map}.");
		Game.Exit();
	}
}
