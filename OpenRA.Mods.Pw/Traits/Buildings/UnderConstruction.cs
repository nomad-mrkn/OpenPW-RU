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

using System.Linq;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	// Added only by Builder when a worker places a site. Map and editor buildings have no worker coming, so without
	// this init they start finished.
	public class UnderConstructionInit : RuntimeFlagInit, ISingleInstanceInit { }

	[Desc("A building placed by a worker (Builder) starts at low HP. The worker walks up and goes inside it ",
		"(ConstructBuilding removes it from the world), unless Builder.WorksFromRange is enabled; the building grows ",
		"while the worker is assigned and is finished after Duration ticks (.chr 0x18c), gaining its HP a share each tick. ",
		"Damage to the site is kept: it doesn't slow the work, and the building is finished as damaged. An inside worker comes out ",
		"beside it. If the site is destroyed meanwhile, an inside worker is lost with it. Map and editor placed buildings ",
		"start finished. Ported from OpenSYW.")]
	public class UnderConstructionInfo : TraitInfo, Requires<HealthInfo>
	{
		[FieldLoader.Require]
		[Desc("Ticks of work to finish the building (the original build time).")]
		public readonly int Duration = 0;

		[GrantedConditionReference]
		[Desc("Condition granted while unfinished: disable production, attacks and so on with it.")]
		public readonly string Condition = "constructing";

		[Desc("How close the worker must come to go inside.")]
		public readonly WDist EnterRange = WDist.FromCells(2);

		public override object Create(ActorInitializer init) { return new UnderConstruction(init, this); }
	}

	public class UnderConstruction : ITick, INotifyRemovedFromWorld, IResolveOrder
	{
		public const string CancelOrderID = "PwCancelConstruction";

		public readonly UnderConstructionInfo Info;
		readonly Health health;
		int worked;
		int conditionToken = Actor.InvalidConditionToken;

		public bool IsComplete { get; private set; }

		// The worker inside, building it, or null.
		public Actor Builder { get; private set; }
		bool builderInside;

		public bool HasBuilder => Builder != null && !Builder.IsDead && !Builder.Disposed;

		// 0 when placed, 1 when finished.
		public float Progress => IsComplete ? 1f : (float)worked / Info.Duration;

		public UnderConstruction(ActorInitializer init, UnderConstructionInfo info)
		{
			Info = info;
			health = init.Self.Trait<Health>();
			if (init.GetOrDefault<UnderConstructionInit>() == null || info.Duration <= 0)
			{
				IsComplete = true;
				return;
			}

			if (!string.IsNullOrEmpty(info.Condition))
				conditionToken = init.Self.GrantCondition(info.Condition);
		}

		public bool TryAssignBuilder(Actor worker, bool removeWorkerFromWorld = true)
		{
			if (IsComplete || (HasBuilder && Builder != worker))
				return false;

			Builder = worker;
			builderInside = removeWorkerFromWorld;
			return true;
		}

		public void UnassignBuilder(Actor worker)
		{
			if (Builder != worker || builderInside)
				return;

			Builder = null;
		}

		void ITick.Tick(Actor self)
		{
			if (IsComplete || self.IsDead || !HasBuilder)
				return;

			// Each tick of work adds its share of the HP, on the 1 % it was placed with (Builder): damage taken meanwhile stays
			// (the site isn't healed up to its progress, which made it impossible to destroy faster than it was built).
			var before = HpAt(worked);
			worked++;
			var gain = HpAt(worked) - before;
			if (gain > 0)
				self.InflictDamage(self, new Damage(-gain));

			if (worked >= Info.Duration)
				Complete(self);
		}

		int HpAt(int work) => (int)((long)health.MaxHP * work / Info.Duration);

		// Finished with the HP it has: a site damaged while it was built is a damaged building (a worker can repair it).
		void Complete(Actor self)
		{
			IsComplete = true;

			if (conditionToken != Actor.InvalidConditionToken)
				conditionToken = self.RevokeCondition(conditionToken);

			PwCompletionIndicators.NotifyCompleted(self, self.Info, PwCompletionIndicators.Kind.Construction);
			ReleaseBuilder(self, true);
		}

		public bool CanCancel(Actor self) => !IsComplete && self.IsInWorld && !self.IsDead && !self.WillDispose;

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString != CancelOrderID || !CanCancel(self))
				return;

			var cost = self.Info.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0;
			self.Owner.PlayerActor.Trait<PlayerResources>().RefundCash((int)(3L * cost / 4));
			ReleaseBuilder(self, false);
			self.Dispose();
		}

		// The inside worker comes out beside the site, with a voice cue on completion.
		void ReleaseBuilder(Actor self, bool completed)
		{
			if (Builder == null)
				return;

			var worker = Builder;
			var wasInside = builderInside;
			Builder = null;
			builderInside = false;
			self.World.AddFrameEndTask(w =>
			{
				if (worker.IsDead || worker.Disposed)
					return;

				if (wasInside)
				{
					var cell = FreeCellBeside(self, worker);
					w.Add(worker);
					worker.Trait<IPositionable>().SetPosition(worker, cell);
				}

				if (completed)
					PwEventAnnouncements.ConstructionCompleted(worker);
			});
		}

		static CPos FreeCellBeside(Actor building, Actor worker)
		{
			var positionable = worker.Trait<IPositionable>();
			var candidates = Util.AdjacentCells(building.World, Target.FromActor(building))
				.OrderBy(c => (c - building.Location).LengthSquared);

			foreach (var cell in candidates)
				if (positionable.CanEnterCell(cell))
					return cell;

			return building.Location;
		}

		// An inside worker is lost with the building. A worker building from range remains in the world.
		void INotifyRemovedFromWorld.RemovedFromWorld(Actor self)
		{
			if (builderInside && Builder != null && !Builder.IsDead && !Builder.Disposed)
				Builder.Dispose();

			Builder = null;
			builderInside = false;
		}
	}
}
