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

using System.Collections.Generic;
using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.BotModules.Squads;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("AI berry gathering: sends idle workers (BerryGatherer) to the bush with berries nearest a drop-off, a few per ",
		"bush. The gather order loops on its own (gather, deliver, back), so only idle workers need an order: new ones, ",
		"and builders back from a construction site.")]
	public class PwGathererBotModuleInfo : ConditionalTraitInfo
	{
		[Desc("Ticks between checks for idle workers.")]
		public readonly int ScanInterval = PwTime.Ticks(40);

		[Desc("Workers sent to one bush before the next bush is preferred (each one more counts as this many cells further).")]
		public readonly int CrowdPenalty = 6;

		[Desc("Bushes further than this from every drop-off are left alone, in cells.")]
		public readonly int MaxBushDistance = 30;

		[Desc("Bushes with a hostile wild creature (one that attacks) within this many cells are left alone.")]
		public readonly int DangerRadius = 5;

		public override object Create(ActorInitializer init) { return new PwGathererBotModule(init.Self, this); }
	}

	public class PwGathererBotModule : PwTimedBotModule<PwGathererBotModuleInfo>, ISquadBotSaveData
	{
		readonly World world;
		readonly Player player;

		// The bush each worker was last sent to, to spread the next ones.
		readonly Dictionary<Actor, Actor> sentTo = [];

		public PwGathererBotModule(Actor self, PwGathererBotModuleInfo info)
			: base(info, info.ScanInterval)
		{
			world = self.World;
			player = self.Owner;
		}

		string ISquadBotSaveData.SaveKey => "PwGatherer";

		bool IsOurWorker(Actor worker) => worker != null && !worker.Disposed && !worker.IsDead &&
			worker.Owner == player && PwBotUtils.IsWorker(worker.Info);

		List<MiniYamlNode> ISquadBotSaveData.SaveSquadData()
		{
			if (IsTraitDisabled || sentTo.Count == 0)
				return null;

			// Builders can return to gathering later. Their last assignments still affect crowding.
			var data = new List<MiniYamlNode>();
			foreach (var (worker, bush) in sentTo)
				if (IsOurWorker(worker) && !bush.Disposed && !bush.IsDead)
					data.Add(new MiniYamlNode(FieldSaver.FormatValue(worker.ActorID), FieldSaver.FormatValue(bush.ActorID)));

			return data.Count == 0 ? null : data;
		}

		void ISquadBotSaveData.LoadSquadData(MiniYaml data)
		{
			if (IsTraitDisabled)
				return;

			sentTo.Clear();
			foreach (var node in data.Nodes)
			{
				if (!uint.TryParse(node.Key, out var workerId) || !uint.TryParse(node.Value.Value, out var bushId))
					continue;

				// A worker inside a construction site is absent from the world actor index.
				var worker = world.GetActorById(workerId) ?? world.ActorsWithTrait<UnderConstruction>()
					.Select(p => p.Trait.Builder).FirstOrDefault(a => a?.ActorID == workerId);
				var bush = world.GetActorById(bushId);
				if (IsOurWorker(worker) && bush != null && !bush.Disposed && !bush.IsDead && bush.Info.HasTraitInfo<BerryBushInfo>())
					sentTo[worker] = bush;
			}
		}

		protected override void Scan(IBot bot)
		{
			foreach (var gone in sentTo.Keys.Where(w => !IsOurWorker(w)).ToList())
				sentTo.Remove(gone);

			var idle = PwBotUtils.Owned(world, player)
				.Where(a => a.IsInWorld && a.IsIdle && PwBotUtils.IsWorker(a.Info))
				.ToList();
			if (idle.Count == 0)
				return;

			var dropOffs = PwBotUtils.Owned(world, player)
				.Where(a => a.IsInWorld && PwBotUtils.IsDropOff(a.Info) && PwBotUtils.IsComplete(a))
				.Select(a => a.CenterPosition).ToList();
			if (dropOffs.Count == 0)
				return;

			// Where hostile wild creatures stand (PwDefenseBotModule clears those near the base).
			var danger = WDist.FromCells(Info.DangerRadius).Length;
			var predators = world.ActorsHavingTrait<AttackBase>()
				.Where(a => !a.IsDead && a.IsInWorld && a.Owner.NonCombatant && player.RelationshipWith(a.Owner) == PlayerRelationship.Enemy)
				.Select(a => a.CenterPosition).ToList();

			var maxDistance = WDist.FromCells(Info.MaxBushDistance).Length;
			var bushes = world.ActorsHavingTrait<BerryBush>()
				.Where(b => b.IsInWorld && !b.Trait<BerryBush>().IsEmpty && !predators.Any(p => (p - b.CenterPosition).Length <= danger))
				.Select(b => (Bush: b, Distance: dropOffs.Min(d => (b.CenterPosition - d).Length)))
				.Where(b => b.Distance <= maxDistance)
				.ToList();
			if (bushes.Count == 0)
				return;

			var crowd = WDist.FromCells(Info.CrowdPenalty).Length;
			foreach (var worker in idle)
			{
				var bush = bushes
					.OrderBy(b => b.Distance + crowd * sentTo.Values.Count(s => s == b.Bush))
					.First().Bush;

				sentTo[worker] = bush;
				bot.QueueOrder(new Order(BerryGatherer.OrderID, worker, Target.FromActor(bush), false));
			}
		}
	}
}
