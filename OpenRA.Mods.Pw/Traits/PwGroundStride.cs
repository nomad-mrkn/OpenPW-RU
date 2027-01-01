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
using System.Collections.Immutable;
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public interface IPwStride
	{
		bool Striding { get; }
		int Frame { get; }
	}

	public interface IPwApproach
	{
		Activity Approach(WPos destination, Func<Actor, bool> inRange, Actor movingWorker = null, bool afterStrike = false);
	}

	[Desc("Move one CHR step per original animation tick, retaining the final pixel position.")]
	public class PwGroundStrideInfo : TraitInfo, Requires<MobileInfo>
	{
		[FieldLoader.Require]
		public readonly int IdleFrames = 0;

		[Desc("First walk frame when approaching a direct ranged target.")]
		public readonly int PursuitFrame = 0;

		[Desc("Use this gait for ranged pursuit only.")]
		public readonly bool PursuitOnly = false;

		[FieldLoader.Require]
		[Desc("East and southeast step components in original pixels. Symmetric gaits mirror these frames.")]
		public readonly ImmutableArray<int2> East = [];

		[FieldLoader.Require]
		public readonly ImmutableArray<int2> Southeast = [];

		// Tyranos has a separate sequence for each of the eight headings.
		public readonly ImmutableArray<int2> North = [];
		public readonly ImmutableArray<int2> Northeast = [];
		public readonly ImmutableArray<int2> South = [];
		public readonly ImmutableArray<int2> Southwest = [];
		public readonly ImmutableArray<int2> West = [];
		public readonly ImmutableArray<int2> Northwest = [];

		public override object Create(ActorInitializer init) => new PwGroundStride(init.Self, this);
	}

	public class PwGroundStride : IResolveOrder, IPwApproach, IPwStride
	{
		const int Pixel = 32;
		readonly Actor actor;
		readonly Mobile mobile;
		readonly int created;
		public bool Striding { get; private set; }
		public int Frame { get; private set; }
		readonly PwGroundStrideInfo info;
		readonly ImmutableArray<int2>[] steps;

		public PwGroundStride(Actor self, PwGroundStrideInfo info)
		{
			actor = self;
			created = self.World.WorldTick;
			this.info = info;
			mobile = self.Trait<Mobile>();
			if (!info.North.IsEmpty)
			{
				steps = [info.North, info.Northeast, info.East, info.Southeast, info.South, info.Southwest, info.West, info.Northwest];
				foreach (var sequence in steps)
					if (sequence.Length != info.East.Length)
						throw new YamlException("PwGroundStride requires equal walk cycle lengths.");
			}

			if (info.IdleFrames <= 0 || info.PursuitFrame < 0 || info.PursuitFrame >= info.East.Length || info.East.IsEmpty || info.East.Length != info.Southeast.Length)
				throw new YamlException("PwGroundStride requires matching east and southeast frames.");
		}

		bool StandardSpeed(Actor self)
		{
			foreach (var modifier in self.TraitsImplementing<ISpeedModifier>())
				if (modifier is not PwDiagonalSpeed && modifier.GetSpeedModifier() != 100)
					return false;

			return true;
		}

		// A direct attack uses the same steering and collision checks. Its owner
		// re-evaluates range after each step and replans when a cell is blocked.
		public Activity Approach(WPos destination, Func<Actor, bool> inRange, Actor movingWorker = null, bool afterStrike = false)
		{
			if (info.PursuitOnly || mobile.IsTraitDisabled || mobile.IsTraitPaused || mobile.IsImmovable || mobile.FromCell != mobile.ToCell ||
				actor.Location.Layer != 0 || actor.CenterPosition.Z != 0 || !StandardSpeed(actor) || PwHold.IsHolding(actor))
				return null;

			var walk = new Walk(this, destination, inRange, movingWorker, afterStrike);
			return walk.Route(actor, true) ? walk : null;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString is "Attack" or "ForceAttack" && !order.Queued && order.Target.Type == TargetType.Actor &&
				self.CurrentActivity is Activities.MeleeAttack { State: ActivityState.Queued } attack)
				attack.ApproachPoint = Orders.PwUnitOrderGenerator.AttackPoint(order);

			// Leave queued moves, worker formations, pursuit and custom locomotors
			// to their own activities. Only replace Mobile's pending ground order.
			if (info.PursuitOnly || order.OrderString != "Move" || order.Queued || order.ExtraActors != null || order.ExtraData != 0 ||
				order.Target.Type != TargetType.Terrain || self.CurrentActivity is not Move { State: ActivityState.Queued, NextActivity: null } ||
				mobile.IsTraitDisabled || mobile.IsTraitPaused || mobile.IsImmovable || mobile.FromCell != mobile.ToCell ||
				self.Location.Layer != 0 || self.CenterPosition.Z != 0 || !StandardSpeed(self) || PwHold.IsHolding(self))
				return;

			var destination = order.Target.CenterPosition;
			var goal = self.World.Map.CellContaining(destination);
			if (destination.Z != 0 || !self.World.Map.Contains(goal) || !self.Owner.Shroud.IsExplored(goal) ||
				!mobile.PathFinder.PathExistsForLocomotor(mobile.Locomotor, self.Location, goal))
				return;

			var walk = new Walk(this, destination);
			if (walk.Route(self, true))
				self.QueueActivity(false, walk);
		}

		internal WVec Step(int heading, int frame)
		{
			if (steps != null)
			{
				var delta = steps[heading][frame];
				return new WVec(delta.X * Pixel, delta.Y * Pixel, 0);
			}

			var d = Directions[heading];
			var distance = (heading % 2 == 0 ? info.East[frame].X : info.Southeast[frame].X) * Pixel;
			return new WVec(d.X * distance, d.Y * distance, 0);
		}

		static readonly int2[] Directions =
		[
			new(0, -1), new(1, -1), new(1, 0), new(1, 1),
			new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1)
		];

		internal static int2 Direction(int heading) => Directions[heading];

		internal static int Heading(WPos from, WPos to) => Array.IndexOf(Directions, PwWorkerSpacing.Direction(from, to));

		sealed class Walk(PwGroundStride stride, WPos destination, Func<Actor, bool> inRange = null,
			Actor movingWorker = null, bool afterStrike = false) : Activity
		{
			static readonly int[] Alternatives = [0, 1, -1, 2, -2];
			readonly Mobile mobile = stride.mobile;
			readonly WPos? initialWorkerCenter = movingWorker?.CenterPosition;
			WPos waypoint;
			WPos start;
			int heading;
			int remaining;
			int frame;
			// Recovery queues its child on the last tick of the swing. Start
			// counting the first full walk frame on the following world tick.
			int ticksToStep = PwTime.TicksPerOriginal + (afterStrike ? 1 : 0);

			bool Ground(Actor self, CPos cell) => self.World.Map.Contains(cell) && self.Owner.Shroud.IsExplored(cell) &&
				mobile.CanExistInCell(cell) && mobile.CanStayInCell(cell) && mobile.Locomotor.MovementSpeedForCell(cell) == 100;

			public bool Route(Actor self, bool initial)
			{
				var goal = self.World.Map.CellContaining(destination);
				bool Known(CPos c) => self.World.Map.Contains(c) && self.Owner.Shroud.IsExplored(c);
				bool Terrain(CPos c) => !mobile.CanExistInCell(c) || !mobile.CanStayInCell(c);
				if (!Ground(self, self.Location) || !Ground(self, goal))
					return false;

				var via = PwWorkerWaypoint.Find(self.Location, goal, Known, Terrain);
				start = self.CenterPosition;
				waypoint = via.HasValue ? self.World.Map.CenterOfCell(via.Value) : destination;
				heading = Heading(start, waypoint);
				if (heading < 0 || (via == null && PwWorkerWaypoint.FirstObstacle(self.Location, goal, c => Known(c) && !Terrain(c)) != null))
					return false;

				if (initial)
				{
					// Attack starts at walk frame zero. A direct move advances
					// the idle index once, wrapping against the new sequence.
					// Map actors participate in the tick-zero idle update. An
					// actor added during play starts idling on the next update.
					var idle = ((self.World.WorldTick - stride.created) / 2 + (stride.created == 0 ? 1 : 0)) % stride.info.IdleFrames;
					frame = inRange != null || idle >= stride.info.East.Length ? 0 : idle;
					if (inRange == null && (via != null || stride.steps != null && heading % 2 != 0))
						frame = self.World.WorldTick / 2 % stride.info.East.Length;
					remaining = PwWorkerSpacing.Distance(start, destination) + 64;
				}

				return true;
			}

			bool Finish(Actor self, bool resume)
			{
				stride.Striding = false;
				if (!resume || inRange != null)
				{
					mobile.FinishedMoving(self);
					return true;
				}

				// Only a fallback to native Move needs a centered origin.
				var center = self.World.Map.CenterOfSubCell(self.Location, mobile.ToSubCell);
				if (self.CenterPosition != center && !mobile.IsTraitDisabled && !mobile.IsImmovable)
					QueueChild(mobile.LocalMove(self, self.CenterPosition, center));

				QueueChild(mobile.MoveTo(self.World.Map.CellContaining(destination), 8, evaluateNearestMovableCell: true,
					targetLineColor: mobile.Info.TargetLineColor));

				return true;
			}

			bool Advance(Actor self, int direction, int phase)
			{
				var next = self.CenterPosition + stride.Step(direction, phase);
				var cell = self.World.Map.CellContaining(next);
				if (cell != self.Location)
				{
					if (!Ground(self, cell))
						return false;

					var sub = mobile.GetAvailableSubCell(cell, mobile.ToSubCell);
					if (sub != SubCell.Invalid)
						mobile.SetLocation(cell, sub, cell, sub);
					else
					{
						// Stop on the last whole pixel of a straight or diagonal stride if the
						// worker can strike without entering the target's occupied cell.
						if (inRange == null || stride.steps != null || self.CurrentActivity is not Activities.MeleeAttack attack)
							return false;

						var delta = next - self.CenterPosition;
						var pixel = new WVec(Math.Sign(delta.X) * Pixel, Math.Sign(delta.Y) * Pixel, 0);
						do
							next -= pixel;
						while (next != self.CenterPosition && self.World.Map.CellContaining(next) != self.Location);

						if (next == self.CenterPosition || !attack.ReachesBlockedTarget(cell, next))
							return false;
					}
				}

				stride.Striding = true;
				stride.Frame = phase;
				heading = direction;
				mobile.Facing = new WAngle((8 - heading) * 128);
				mobile.SetCenterPosition(self, next);
				return true;
			}

			public override bool Tick(Actor self)
			{
				if (IsCanceling || mobile.IsTraitDisabled || mobile.IsImmovable || PwHold.IsHolding(self))
					return Finish(self, false);

				if (mobile.IsTraitPaused)
					return false;

				if (--ticksToStep > 0)
					return false;
				ticksToStep = PwTime.TicksPerOriginal;

				if (inRange != null && self.CurrentActivity is Activities.MeleeAttack { WorkerContactPhase: not null })
					self.TraitOrDefault<PwContactPush>()?.Push(self);

				if (inRange?.Invoke(self) == true)
					return Finish(self, false);

				if (--remaining <= 0 || !stride.StandardSpeed(self))
					return Finish(self, true);

				var pos = self.CenterPosition;
				var next = pos + stride.Step(heading, frame);
				var previousFrame = frame;
				frame = (frame + 1) % stride.info.East.Length;
				var overshoots = PwWorkerSpacing.Distance(pos, waypoint) < PwWorkerSpacing.Distance(next, waypoint);
				if (movingWorker != null && waypoint == destination && (afterStrike || movingWorker.CenterPosition != initialWorkerCenter)
					&& movingWorker.CenterPosition != destination)
				{
					// Follow the click (6-cross0) or last pursuit goal (51/54)
					// until overshoot. Keep the gait and remaining step budget.
					if (overshoots)
					{
						destination = movingWorker.CenterPosition;
						if (!Route(self, false))
							return Finish(self, true);
					}
					else
					{
						// The initial worker click turns at cell centres. Pursuit
						// turns at cell edges. Advance always checks real occupancy.
						var halfCell = afterStrike ? 0 : WDist.FromCells(1).Length / 2;
						var offset = new WVec(halfCell, halfCell, 0);
						if (self.World.Map.CellContaining(pos - offset) != self.World.Map.CellContaining(next - offset))
							heading = Heading(pos, waypoint);
					}

					if (heading < 0)
						return Finish(self, false);

					return !Advance(self, heading, previousFrame) && Finish(self, false);
				}

				if (overshoots)
				{
					// End on the last useful pixel step, even across a cell boundary.
					if (PwWorkerSpacing.Distance(pos, destination) < 32)
						return Finish(self, false);

					if (start == pos || !Route(self, false))
						return Finish(self, true);

					return false;
				}

				// Re-evaluate the direction only at a cell boundary. Keep the
				// frame phase across turns and consume one frame per waypoint.
				if (self.World.Map.CellContaining(next) != self.Location)
				{
					var forward = Heading(pos, waypoint);
					if (forward < 0)
						return Finish(self, true);

					if (inRange != null)
						return !Advance(self, forward, previousFrame) && Finish(self, false);

					foreach (var offset in Alternatives)
						if (Advance(self, (forward + offset + 8) % 8, previousFrame))
							return false;

					return Finish(self, true);
				}

				Advance(self, heading, previousFrame);
				return false;
			}

			protected override void OnLastRun(Actor self) => stride.Striding = false;

			public override IEnumerable<Target> GetTargets(Actor self) => [Target.FromPos(destination)];
			public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self) =>
				[new TargetLineNode(Target.FromPos(destination), mobile.Info.TargetLineColor)];
		}
	}
}
