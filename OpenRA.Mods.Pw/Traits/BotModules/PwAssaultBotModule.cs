#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.BotModules.Squads;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("Shared army composition and skirmish ground squad assembly.")]
	public class PwAssaultBotModuleInfo : TraitInfo
	{
		public readonly Dictionary<string, Dictionary<string, Dictionary<string, int>>> Counters = [];
		public readonly Dictionary<string, string[]> BaseUnits = [];
		public readonly Dictionary<string, string[]> MiddleUnits = [];
		public readonly Dictionary<string, string[]> HighUnits = [];

		public readonly int ReachRadius = 8;
		public readonly int AttackMovePercent = 70;

		public override object Create(ActorInitializer init) => new PwAssaultBotModule(this, init.Self.World);
	}

	public class PwAssaultBotModule(PwAssaultBotModuleInfo info, World world) : IBotAssaultAssembly, ISquadBotSaveData
	{
		Player opponent;

		string ISquadBotSaveData.SaveKey => "PwAssault";

		List<MiniYamlNode> ISquadBotSaveData.SaveSquadData() =>
			opponent == null ? null : [new("Opponent", opponent.InternalName)];

		void ISquadBotSaveData.LoadSquadData(MiniYaml data)
		{
			var name = data.NodeWithKeyOrDefault("Opponent")?.Value.Value;
			opponent = world.Players.FirstOrDefault(p => p.InternalName == name);
		}

		// Pw.exe 0x41ca80: main buildings, other buildings, then units, plus pixel distance (0x459510).
		static int OpponentScore(Actor actor, WPos origin)
		{
			var bias = PwBotUtils.IsDropOff(actor.Info) ? 0 : PwBotUtils.IsBuilding(actor.Info) ? 100000 : 200000;
			return bias + PwHunter.OriginalDistance(actor.CenterPosition - origin);
		}

		internal Player Opponent(Player player, CPos center) => opponent = SelectOpponent(player, center);

		Player SelectOpponent(Player player, CPos center)
		{
			// 0x41cdf8 keeps the opponent while it still has a target.
			var enemies = world.Actors.Where(a => !a.IsDead && a.IsInWorld && !a.Owner.NonCombatant
				&& player.RelationshipWith(a.Owner) == PlayerRelationship.Enemy && a.Info.HasTraitInfo<HealthInfo>());
			if (opponent == null || !enemies.Any(a => a.Owner == opponent))
			{
				var origin = world.Map.CenterOfCell(center);
				return enemies.MinByOrDefault(a => OpponentScore(a, origin))?.Owner;
			}

			return opponent;
		}

		internal Dictionary<string, int> Requests(Player player, CPos? center, bool preview = false)
		{
			var faction = player.Faction.InternalName;
			var wants = new Dictionary<string, int>();
			var attacks = player.PlayerActor.TraitsImplementing<SquadManagerBotModule>()
				.Where(m => !m.IsTraitDisabled).Sum(m => m.GroundAttacks);
			if (attacks == 0)
			{
				void Tier(Dictionary<string, string[]> types, int count)
				{
					if (types.TryGetValue(faction, out var units))
						foreach (var unit in units)
							wants[unit] = count;
				}

				Tier(info.BaseUnits, 10);
				Tier(info.MiddleUnits, 5);
				Tier(info.HighUnits, 5);
				return wants;
			}

			// Ai_00 ATT3 clears the opening requests. Apply the bonus per enemy type before summing.
			if (!center.HasValue || !info.Counters.TryGetValue(faction, out var table))
				return wants;

			var enemy = preview ? SelectOpponent(player, center.Value) : Opponent(player, center.Value);
			if (enemy == null)
				return wants;

			var bonus = Math.Min(attacks, 30) * 10;
			foreach (var group in PwBotUtils.Owned(player.World, enemy).Where(a => a.IsInWorld).GroupBy(a => a.Info.Name))
				if (table.TryGetValue(group.Key, out var counters))
					foreach (var (unit, percent) in counters)
						wants[unit] = wants.GetValueOrDefault(unit) + group.Count() * (percent + bonus) / 100;

			return wants;
		}

		// 0x420f87 uses an inclusive eight-turn wait.
		internal static bool Waiting(int arrivals, int members, int updates) => arrivals < members && updates <= 8;

		public bool WaitForAssembly(IBot bot, Squad squad, Actor leader, Actor target)
		{
			if (squad.AssemblyPoint == null)
			{
				squad.AssemblyPoint = target.Location;
				if (PwBotUtils.IsBuilding(target.Info) && leader.TraitOrDefault<Mobile>() is Mobile mobile &&
					PwBotUtils.BaseCenter(PwBotUtils.Owned(world, bot.Player)) is CPos home &&
					PwGatheringPoint.Reachable(leader, mobile, target.Location, info.ReachRadius) is CPos goal &&
					PwGatheringPoint.Reachable(leader, mobile, home, info.ReachRadius) is CPos start)
					squad.AssemblyPoint = PwGatheringPoint.OnRoute(leader, mobile, start, goal, info.AttackMovePercent) ?? target.Location;
			}

			var point = squad.AssemblyPoint.Value;
			var radius = 32 * (squad.Units.Count / 2 + 8);
			var position = world.Map.CenterOfCell(point);
			var distant = squad.Units.Where(a => PwHunter.OriginalDistance(a.CenterPosition - position) > radius).ToArray();
			if (!Waiting(squad.Units.Count - distant.Length, squad.Units.Count, ++squad.AssemblyUpdates))
			{
				squad.AssemblyUpdates = 0;
				return false;
			}

			var send = squad.AssemblyUpdates == 1 ? distant : distant.Where(a => a.IsIdle).ToArray();
			if (send.Length > 0)
				bot.QueueOrder(new Order("AttackMove", null, Target.FromCell(world, point), false, groupedActors: send));

			return true;
		}
	}
}
