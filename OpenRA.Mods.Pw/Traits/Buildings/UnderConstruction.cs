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
using System.Linq;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Effects;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Effects;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	// Added only by Builder when a worker places a site. Map and editor buildings have no worker coming, so without
	// this init they start finished.
	public class UnderConstructionInit : RuntimeFlagInit, ISingleInstanceInit { }

	[Desc("A building placed by a worker (Builder) starts at low HP. The worker walks up and goes inside it ",
		"(ConstructBuilding removes it from the world), unless Builder.WorksFromRange is enabled; the building grows ",
		"while the worker is assigned. Duration (.chr 0x18c) sets the HP rate. A foundation bonus shortens the work. ",
		"Damage to the site is kept: it doesn't slow the work, and the building is finished as damaged. An inside worker comes out ",
		"beside it. If the site is destroyed meanwhile, an inside worker is lost with it. Map and editor placed buildings ",
		"start finished. Ported from OpenSYW.")]
	public class UnderConstructionInfo : TraitInfo, Requires<HealthInfo>
	{
		[FieldLoader.Require]
		[Desc("Nominal ticks of work for a full health bar (the original build time).")]
		public readonly int Duration = 0;

		[Desc("Wait for the worker to reach the footprint before creating and paying for the site.")]
		public readonly bool ApproachBeforePlacement;

		[Desc("HP added to a one-HP foundation on its first original work tick. Zero uses percentage placement.")]
		public readonly int FoundationBonus;

		[Desc("Worker approach target in original pixels relative to the top-left of the site.")]
		public readonly int2? ApproachPixel;

		[Desc("Ranged repair target in pixels from the north-west corner of the footprint.")]
		public readonly int2? RepairTargetPixel;

		[Desc("Maximum original pixel distance from the repair target to start casting.")]
		public readonly int RepairRadius;

		[Desc("World ticks spent casting at the approach point before the site appears.")]
		public readonly int PlacementDelay;

		[GrantedConditionReference]
		[Desc("Condition granted while unfinished: disable production, attacks and so on with it.")]
		public readonly string Condition = "constructing";

		[Desc("How close the worker must come to go inside.")]
		public readonly WDist EnterRange = WDist.FromCells(2);

		public readonly string CancelBurstImage;
		[SequenceReference(nameof(CancelBurstImage), allowNullImage: true)]
		public readonly string CancelBurstSequence = "impact";

		public readonly string CancelRubbleImage;
		[SequenceReference(nameof(CancelRubbleImage), allowNullImage: true)]
		public readonly string CancelRubbleSequence = "idle";

		[Desc("Milliseconds to keep cancelled construction debris visible before it fades.")]
		public readonly int CancelRubbleDuration;

		public override object Create(ActorInitializer init) { return new UnderConstruction(init, this); }
	}

	public class UnderConstruction : INotifyCreated, ITick, INotifyRemovedFromWorld, IResolveOrder
	{
		public const string CancelOrderID = "PwCancelConstruction";

		public readonly UnderConstructionInfo Info;
		readonly Health health;
		int worked;
		int lastWorkedTick = -1;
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

			if (info.FoundationBonus > 0)
				PwPlacedStats.SetInitialHP(health, 1);

			if (!string.IsNullOrEmpty(info.Condition))
				conditionToken = init.Self.GrantCondition(info.Condition);
		}

		void INotifyCreated.Created(Actor self)
		{
			if (!IsComplete)
				self.Owner.PlayerActor.TraitOrDefault<PwMatchStatistics>()?.FoundationPlaced(self.Info);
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

		void ITick.Tick(Actor self) => Advance(self);

		// A ranged worker also checks the work while its activity is running,
		// before trait ticks. Only the first check in a world tick earns HP.
		internal void Advance(Actor self)
		{
			if (IsComplete || self.IsDead || !HasBuilder || lastWorkedTick == self.World.WorldTick)
				return;

			lastWorkedTick = self.World.WorldTick;

			// Apply only earned HP so incoming damage survives the next progress update.
			var before = HpAt(worked);
			worked++;
			var gain = HpAt(worked) - before;
			if (gain > 0)
				self.InflictDamage(self, new Damage(-gain));

			// A foundation earns at most MaxHP - 1 HP. Release on that final
			// increment even if the site took damage, or earlier if it regenerated.
			if (worked >= Info.Duration || (Info.FoundationBonus > 0 &&
				(health.HP == health.MaxHP || before + gain == health.MaxHP - 1)))
				Complete(self);
		}

		int HpAt(int work)
		{
			if (Info.FoundationBonus <= 0)
				return (int)((long)health.MaxHP * work / Info.Duration);

			// The original applies the bonus once and advances in whole original ticks.
			var elapsed = work - work % PwTime.TicksPerOriginal;
			return elapsed == 0 ? 0 : (int)Math.Min(health.MaxHP - 1L,
				Info.FoundationBonus + (long)health.MaxHP * elapsed / Info.Duration);
		}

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
			var pos = self.CenterPosition;
			self.World.AddFrameEndTask(w =>
			{
				if (Info.CancelRubbleImage != null && Info.CancelRubbleDuration > 0)
					w.Add(new FadingSprite(w, pos, Info.CancelRubbleImage, Info.CancelRubbleSequence,
						"effect", 1000 / w.Timestep, Info.CancelRubbleDuration / w.Timestep));

				if (Info.CancelBurstImage != null)
					w.Add(new SpriteEffect(pos, w, Info.CancelBurstImage, Info.CancelBurstSequence, "effect"));
			});
			self.Dispose();
		}

		// The inside worker comes out beside the site, with a voice cue on completion.
		void ReleaseBuilder(Actor self, bool completed)
		{
			if (Builder == null)
				return;

			var worker = Builder;
			var wasInside = builderInside;
			builderInside = false;
			self.World.AddFrameEndTask(w =>
			{
				// Keep the worker counted until it can rejoin the world in this same task.
				Builder = null;
				if (worker.IsDead || worker.Disposed)
					return;

				if (wasInside)
				{
					if (!TrySouthExit(self, worker))
					{
						var cell = FreeCellBeside(self, worker);
						w.Add(worker);
						worker.Trait<IPositionable>().SetPosition(worker, cell);
					}
				}

				if (completed)
					PwEventAnnouncements.ConstructionCompleted(worker);
			});
		}

		// House, Nest and Tomb release at the north-west pixel of the lower middle
		// exit cell. Keep the original adjacent-cell fallback for occupied exits.
		bool TrySouthExit(Actor building, Actor worker)
		{
			if (!Info.ApproachBeforePlacement || worker.TraitOrDefault<Mobile>() is not { } mobile)
				return false;

			var world = building.World;
			var size = building.Info.TraitInfo<BuildingInfo>().Dimensions;
			var cell = building.Location + new CVec((size.X - 1) / 2, size.Y);
			if (!world.Map.Contains(cell) || !mobile.CanStayInCell(cell) || !mobile.CanEnterCell(cell) ||
				world.ActorMap.GetActorsAt(cell).Any())
				return false;

			var center = world.Map.CenterOfCell(cell);
			var corner = center - new WVec(512, 512, 0);
			world.Add(worker);
			mobile.SetPosition(worker, cell);
			mobile.SetCenterPosition(worker, corner);
			return true;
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
