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
using System.Collections.Frozen;
using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Keyboard shortcut for a visible training, equipment or research recipe.")]
	public class PwProductionHotkeyInfo : TraitInfo<PwProductionHotkeyInfo.Unused>, Requires<BuildableInfo>
	{
		public class Unused { }

		[FieldLoader.Require]
		public readonly string Key;
	}

	[Desc("Population this unit takes up (.chr 0x184, docs/game/rules.md).")]
	public class UsesPopulationInfo : TraitInfo<UsesPopulation>
	{
		public readonly int Amount = 1;
	}

	public class UsesPopulation { }

	[Desc("Population this building provides (.chr 0x184: Sanctuary 9, House 10, production buildings 1).")]
	public class ProvidesPopulationInfo : ConditionalTraitInfo
	{
		public readonly int Amount = 0;

		public override object Create(ActorInitializer init) { return new ProvidesPopulation(this); }
	}

	public class ProvidesPopulation : ConditionalTrait<ProvidesPopulationInfo>
	{
		public ProvidesPopulation(ProvidesPopulationInfo info)
			: base(info) { }

		public int Amount => IsTraitDisabled ? 0 : Info.Amount;
	}

	// The population limit. Units take up population from when their training starts, so the queues can't train past
	// the limit.
	public static class PwPopulation
	{
		public static int Cost(ActorInfo unit) => unit.TraitInfoOrDefault<UsesPopulationInfo>()?.Amount ?? 0;

		public static int Capacity(Player player)
		{
			return player.World.ActorsWithTrait<ProvidesPopulation>()
				.Where(p => p.Actor.Owner == player && !p.Actor.IsDead && p.Actor.IsInWorld)
				.Sum(p => p.Trait.Amount);
		}

		public static int Displayed(Player player) => Count(player, forDisplay: true);
		public static int Used(Player player) => Count(player, forDisplay: false);

		// Count units in the world, builders inside sites and reservations in the player's training queues.
		static int Count(Player player, bool forDisplay)
		{
			var rules = player.World.Map.Rules;
			var units = player.World.ActorsHavingTrait<UsesPopulation>()
				.Where(a => a.Owner == player && !a.IsDead && a.IsInWorld)
				.Sum(a => Cost(a.Info));

			var builders = player.World.ActorsWithTrait<UnderConstruction>()
				.Select(p => p.Trait.Builder)
				.Where(a => a != null && a.Owner == player && !a.IsDead && !a.IsInWorld)
				.Sum(a => Cost(a.Info));

			var queued = player.World.ActorsWithTrait<ProductionQueue>()
				.Where(q => q.Actor.Owner == player)
				.SelectMany(q => q.Trait.AllQueued())
				.Where(i => i.Started || !rules.Actors[i.Item].HasTraitInfo<BuilderInfo>());

			if (forDisplay)
				queued = queued.Where(i => i.Started || i.Queue.Info is not PwProductionQueueInfo info ||
					!info.HidePendingPopulation.Contains(i.Item));

			return units + builders + queued.Sum(i => Cost(rules.Actors[i.Item]));
		}

		public static bool HasRoomFor(Player player, ActorInfo unit)
		{
			var cost = Cost(unit);
			return cost == 0 || Used(player) + cost <= Capacity(player);
		}
	}

	[Desc("A building's training queue that won't start a unit past the population limit (PwPopulation), and that ",
		"researches upgrades (PwUpgrade) and lays items (PwItem) beside the building.")]
	public class PwProductionQueueInfo : ProductionQueueInfo
	{
		[ActorReference(typeof(BuildableInfo))]
		[Desc("Additional units that reserve their full cost when accepted into this queue.")]
		public readonly FrozenSet<string> PrepaidUnits = [];

		[ActorReference(typeof(BuildableInfo))]
		[Desc("Units whose reserved population appears on the HUD only after training starts.")]
		public readonly FrozenSet<string> HidePendingPopulation = [];

		[FluentReference(optional: true)]
		[Desc("Shown when a unit would go past the population limit.")]
		public readonly string PopulationLimitTextNotification = null;

		public override object Create(ActorInitializer init) { return new PwProductionQueue(init, this); }
	}

	public class PwProductionQueue : ProductionQueue, INotifyProduction
	{
		const string CancelEntryOrder = "PwCancelProductionEntry";

		// Position and unit type alone cannot distinguish two BuildMen after the first finishes.
		sealed class Entry(PwProductionQueue queue, ProductionItem item, uint id, bool prepaid)
			: ProductionItem(queue, item.Item, item.TotalCost, queue.playerPower, item.OnComplete)
		{
			public readonly uint Id = id;
			public readonly bool Prepaid = prepaid;
			public int HandoffTick = -1;
		}

		uint nextEntryId;
		bool announceTraining;

		public PwProductionQueue(ActorInitializer init, PwProductionQueueInfo info)
			: base(init, info) { }

		internal void CancelEntry(ProductionItem item)
		{
			if (item is Entry entry && Actor.IsInWorld && !Actor.IsDead && Actor.Owner == Actor.World.LocalPlayer && Queue.Contains(entry))
				Actor.World.IssueOrder(new Order(CancelEntryOrder, Actor, false) { TargetString = entry.Item, ExtraData = entry.Id });
		}

		public override void ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString != CancelEntryOrder)
			{
				base.ResolveOrder(self, order);
				return;
			}

			if (!Enabled || !self.IsInWorld || self.IsDead || order.Subject != self)
				return;

			var item = Queue.Find(i => i is Entry entry && entry.Id == order.ExtraData && entry.Item == order.TargetString);
			if (item == null || item.Infinite)
				return;

			// The engine refunds the last match. Leave every other entry and its progress in place.
			Queue.Remove(item);
			Queue.Add(item);
			CancelProductionInner(item.Item);
		}

		protected override void BeginProduction(ProductionItem item, bool hasPriority)
		{
			var unit = Actor.World.Map.Rules.Actors[item.Item];
			var isUpgrade = unit.HasTraitInfo<PwUpgradeInfo>();
			var isWorker = unit.HasTraitInfo<BuilderInfo>();
			if (isUpgrade)
			{
				var upgrades = Actor.Owner.PlayerActor.Trait<PwUpgrades>();
				var queued = Actor.World.ActorsWithTrait<ProductionQueue>()
					.Any(q => q.Actor.Owner == Actor.Owner && q.Trait.AllQueued().Any(i => i.Item == item.Item));
				if (upgrades.IsResearched(item.Item) || queued)
					return;
			}
			else if ((!isWorker || Queue.Count == 0) && !PwPopulation.HasRoomFor(Actor.Owner, unit))
			{
				TextNotificationsManager.AddTransientLine(Actor.Owner, ((PwProductionQueueInfo)Info).PopulationLimitTextNotification);
				return;
			}

			var prepaid = !Info.PayUpFront && (isUpgrade || isWorker || ((PwProductionQueueInfo)Info).PrepaidUnits.Contains(item.Item));
			item = new Entry(this, item, ++nextEntryId, prepaid);

			// Research and worker orders reserve their full cost on entry, including when they join the tail.
			// Store the payment on the item so the engine returns both balances on cancellation.
			if (prepaid)
			{
				var resourcesPaid = Math.Min(playerResources.Resources, item.TotalCost);
				if (!playerResources.TakeCash(item.TotalCost, true))
					return;

				item.ResourcesPaid = resourcesPaid;
				item.RemainingCost = 0;
			}

			base.BeginProduction(item, !isUpgrade && hasPriority);
		}

		protected override void TickInner(Actor self, bool allProductionPaused)
		{
			CancelUnbuildableItems();
			if (Queue.Count == 0 || allProductionPaused)
				return;

			var item = Queue[0];
			var unit = self.World.Map.Rules.Actors[item.Item];
			var isWorker = unit.HasTraitInfo<BuilderInfo>();
			// A pending worker only claims supply on its first active tick. Another queue may have taken the last slot.
			if (isWorker && !item.Started && (item.Paused || !PwPopulation.HasRoomFor(self.Owner, unit)))
				return;

			if (item is not Entry { Prepaid: true } entry || item.Paused || item.Done)
			{
				item.Tick(playerResources);
				return;
			}

			// At a continuous worker handoff the original counter is already 1
			// on the previous birth tick. The engine resumes one world tick later.
			var handoff = entry.HandoffTick == self.World.WorldTick;
			var elapsed = handoff ? PwTime.TicksPerOriginal + 1 : 0;
			for (var i = 0; i <= elapsed && !item.Done; i++)
			{
				// The engine ticks a mixed queue in installments. Give its clock the expected
				// installment balance for this tick so it advances without charging again.
				var time = item.Started ? item.TotalTime : Math.Max(1, GetBuildTime(unit, unit.TraitInfo<BuildableInfo>()));
				var remaining = item.Started ? item.RemainingTime : time;
				item.RemainingCost = remaining == 1 ? 0 : item.TotalCost * remaining / time;
				item.Tick(playerResources);
				item.RemainingCost = 0;
			}
		}

		// A finished upgrade is recorded on the player, and a finished item laid beside the building (even on an occupied
		// cell), instead of producing an actor through an exit.
		protected override bool BuildUnit(ActorInfo unit)
		{
			var isUpgrade = unit.HasTraitInfo<PwUpgradeInfo>();
			if (!isUpgrade && !unit.HasTraitInfo<PwItemInfo>())
			{
				// Production enqueues actor creation and notification in one frame-end task. Bracket that task
				// so a scripted Produce on the same building cannot announce as a queue completion.
				var completed = false;
				Actor.World.AddFrameEndTask(_ => announceTraining = completed);
				completed = base.BuildUnit(unit);
				if (completed && Queue.Count > 0 && Queue[0] is Entry next && next.Item == unit.Name &&
					!next.Started && !next.Paused && unit.HasTraitInfo<BuilderInfo>() &&
					Actor.Info.TraitInfos<PwProductionInfo>().Any(p => p.WorkerExit.HasValue))
					next.HandoffTick = Actor.World.WorldTick + 1;

				Actor.World.AddFrameEndTask(_ => announceTraining = false);
				return completed;
			}

			var done = Queue.FirstOrDefault(i => i.Done && i.Item == unit.Name);
			if (done == null || !Actor.IsInWorld || Actor.IsDead)
				return false;

			if (isUpgrade)
			{
				var upgrades = Actor.Owner.PlayerActor.Trait<PwUpgrades>();
				if (!upgrades.IsResearched(unit.Name))
				{
					upgrades.Complete(unit);
					PwEventAnnouncements.ResearchCompleted(Actor.Owner);
					PwCompletionIndicators.NotifyCompleted(Actor, unit, PwCompletionIndicators.Kind.Research);
				}
			}
			else
			{
				var cell = PwItemPlacement.Cell(Actor);
				Actor.World.AddFrameEndTask(w => w.CreateActor(unit.Name,
				[
					new OwnerInit(Actor.Owner),
					new LocationInit(cell),
				]));
			}

			EndProduction(done);
			return true;
		}

		void INotifyProduction.UnitProduced(Actor self, Actor other, CPos exit)
		{
			if (announceTraining)
			{
				announceTraining = false;
				PwEventAnnouncements.TrainingCompleted(other);
				PwCompletionIndicators.NotifyCompleted(other, other.Info, PwCompletionIndicators.Kind.Training);
			}
		}
	}
}
