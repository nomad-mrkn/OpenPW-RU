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
		internal Player CurrentOpponent { get; set; }

		string ISquadBotSaveData.SaveKey => "PwAssault";

		List<MiniYamlNode> ISquadBotSaveData.SaveSquadData() =>
			CurrentOpponent == null ? null : [new("Opponent", CurrentOpponent.InternalName)];

		void ISquadBotSaveData.LoadSquadData(MiniYaml data)
		{
			var name = data.NodeWithKeyOrDefault("Opponent")?.Value.Value;
			CurrentOpponent = world.Players.FirstOrDefault(p => p.InternalName == name);
		}

		static int TargetBias(Actor actor) =>
			PwBotUtils.IsDropOff(actor.Info) ? 0 : PwBotUtils.IsBuilding(actor.Info) ? 100000 : 200000;

		internal Player Opponent(Player player, CPos center) => TargetActor(player, center)?.Owner;

		// One 0xebc3f0 entry per player actor, shared by campaign, assault and detector decisions.
		internal Actor TargetActor(Player player, CPos fallback, bool preview = false)
		{
			var enemies = world.Actors.Where(a => !a.IsDead && a.IsInWorld && !a.Owner.NonCombatant
				&& player.RelationshipWith(a.Owner) == PlayerRelationship.Enemy && a.Info.HasTraitInfo<HealthInfo>());
			Actor Resolve(Player owner) => owner == null ? null : enemies.Where(a => a.Owner == owner).MinByOrDefault(TargetBias);

			// 0x41cdf8 resolves the stored owner before asking 0x41ca80 to rank again.
			if (Resolve(CurrentOpponent) is Actor retained)
				return retained;

			var main = PwBotUtils.Owned(world, player).FirstOrDefault(a => a.IsInWorld && PwBotUtils.IsDropOff(a.Info));
			var origin = main?.CenterPosition ?? world.Map.CenterOfCell(fallback);
			var owner = enemies.MinByOrDefault(a => TargetBias(a) + PwHunter.OriginalDistance(a.CenterPosition - origin))?.Owner;
			if (!preview)
				CurrentOpponent = owner;

			return Resolve(owner);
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

			var enemy = TargetActor(player, center.Value, preview)?.Owner;
			if (enemy == null)
				return wants;

			var bonus = Math.Min(attacks, 30) * 10;
			foreach (var group in PwBotUtils.Owned(player.World, enemy).Where(a => a.IsInWorld).GroupBy(a => a.Info.Name))
				if (table.TryGetValue(group.Key, out var counters))
					foreach (var (unit, percent) in counters)
						wants[unit] = wants.GetValueOrDefault(unit) + group.Count() * (percent + bonus) / 100;

			return wants;
		}

		internal CPos? DefensePoint { get; private set; }

		// ATT3 clears the opening count. The strength comparison uses the prior attack bonus.
		internal static bool Wins(int attacks, int own, int enemy) =>
			100L * own / (enemy + 1L) >= Math.Min(300, 120 + 10 * attacks);

		public bool CanLaunch(IBot bot, int attacks, IReadOnlyList<Actor> available, int openingSize)
		{
			if (available.Count == 0)
				return false;

			if (attacks == 0)
				return available.Count >= openingSize;

			var opponent = Opponent(bot.Player, available[0].Location);
			if (opponent == null)
				return false;

			var enemy = PwBotUtils.Owned(world, opponent).Where(a => a.IsInWorld && PwBotUtils.IsArmy(a.Info));
			return Wins(attacks, available.Sum(PwCampaignBotModule.Strength), enemy.Sum(PwCampaignBotModule.Strength));
		}

		// 0x420f87 uses an inclusive eight-turn wait.
		internal static bool Waiting(int arrivals, int members, int updates) => arrivals < members && updates <= 8;

		public bool WaitForAssembly(IBot bot, Squad squad, Actor leader, Actor target)
		{
			if (squad.AssemblyPoint == null)
			{
				var main = PwBotUtils.Owned(world, bot.Player).FirstOrDefault(a => a.IsInWorld && PwBotUtils.IsDropOff(a.Info));
				squad.AssemblyPoint = PwGatheringPoint.Assembly(main, target, leader, info.ReachRadius, info.AttackMovePercent,
					point => DefensePoint = point);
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
