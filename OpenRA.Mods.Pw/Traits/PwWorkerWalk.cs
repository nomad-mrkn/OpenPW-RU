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
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public partial class PwWorkerSpacing
	{
		const int Pixel = 32;
		readonly PwGroundStrideInfo gait;
		int WalkFrames => gait.East.Length;
		int IdleFrames => gait.IdleFrames;

		[VerifySync] int counter;
		[VerifySync] int groupTick = -1;
		[VerifySync] int groupId;
		[VerifySync] int state;
		[VerifySync] Actor neighbor;
		[VerifySync] bool pixelPosition;
		[VerifySync] bool settlingHold;

		internal bool Striding => state == 21 || state == 73;

		static int Advance(int value, int limit) => value >= limit - 1 ? 0 : value + 1;

		internal static int2 Direction(WPos from, WPos to)
		{
			var delta = to - from;
			var x = Math.Abs(delta.X);
			var y = Math.Abs(delta.Y);
			return new int2(2 * x < y ? 0 : Math.Sign(delta.X), 2 * y < x ? 0 : Math.Sign(delta.Y));
		}

		WVec Step(int2 d)
		{
			var cycle = d.X == 0 || d.Y == 0 ? gait.East : gait.Southeast;
			var distance = cycle[counter % cycle.Length].X * Pixel;
			return new WVec(d.X * distance, d.Y * distance, 0);
		}

		internal static int Distance(WPos a, WPos b)
		{
			var x = Math.Abs(a.X - b.X) / Pixel;
			var y = Math.Abs(a.Y - b.Y) / Pixel;
			return Math.Max(x, y) + Math.Min(x, y) / 4;
		}

		bool Ground(Actor self, CPos cell) => self.World.Map.Contains(cell) && (!self.Owner.Shroud.IsExplored(cell)
				? mobile.Info.LocomotorInfo.MoveIntoShroud
				: mobile.CanExistInCell(cell) && mobile.CanStayInCell(cell) && mobile.Locomotor.MovementSpeedForCell(cell) == 100);

		bool StandardSpeed(Actor self)
		{
			foreach (var modifier in self.TraitsImplementing<ISpeedModifier>())
				if (modifier is not PwDiagonalSpeed && modifier.GetSpeedModifier() != 100)
					return false;

			return true;
		}

		bool Position(Actor self, WPos pos)
		{
			var cell = self.World.Map.CellContaining(pos);
			if (cell != self.Location)
			{
				if (!Ground(self, cell))
					return false;

				var sub = mobile.GetAvailableSubCell(cell, mobile.ToSubCell);
				if (sub == SubCell.Invalid)
					return false;

				mobile.SetLocation(cell, sub, cell, sub);
			}

			mobile.SetCenterPosition(self, pos);
			return true;
		}

		bool TryWalk(Actor self, Order order, CPos cell)
		{
			var move = self.CurrentActivity is AlignStart align ? align.NextActivity : self.CurrentActivity;
			if (order.Queued || !CanSettle(self) || mobile.FromCell != mobile.ToCell ||
				move is not Move { State: ActivityState.Queued, NextActivity: null } ||
				!PwWorkerTarget.TryDecode(order, out var pixel) || !StandardSpeed(self))
				return false;

			var dest = new WPos(pixel.X * Pixel, pixel.Y * Pixel, 0);
			var goal = self.World.Map.CellContaining(dest);
			if (self.CenterPosition.Z != 0 || self.Location.Layer != 0 || !Ground(self, goal) ||
				self.Owner.Shroud.IsExplored(goal) && !mobile.PathFinder.PathExistsForLocomotor(mobile.Locomotor, self.Location, goal))
				return false;

			var walk = new Walk(this, dest, cell);
			if (!walk.Route(self))
				return false;

			settlingHold = false;
			groupTick = self.World.WorldTick;
			// On a cycle boundary this is the first step, before the next idle tick.
			if (groupTick / 2 % IdleFrames == 0)
				counter = WalkFrames - 1;
			groupId = unchecked((int)order.ExtraData);
			pixelPosition = true;
			neighbor = null;
			state = 21;
			self.QueueActivity(false, walk);
			return true;
		}

		void EndWalk()
		{
			settlingHold = false;
			groupTick = -1;
			groupId = 0;
			state = 0;
			neighbor = null;
		}

		void INotifyRemovedFromWorld.RemovedFromWorld(Actor self) => EndWalk();

		void ITick.Tick(Actor self)
		{
			if (groupTick >= 0 && (state == 21 && !settlingHold ? self.CurrentActivity is not Walk : !self.IsIdle))
				EndWalk();
		}

		// MoveFirstHalf interpolates from the subcell center. Rejoin that center
		// before handing an off-center worker to a native path, including a queued
		// follow-up. Drag already has an explicit origin and must not be wrapped.
		Activity IWrapMove.WrapMove(Activity inner)
		{
			if (!pixelPosition || inner is not (Move or MoveAdjacentTo or Follow or MoveOntoAndTurn))
				return inner;

			var align = new AlignStart(mobile);
			align.Queue(inner);
			return align;
		}

		sealed class AlignStart(Mobile mobile) : Activity
		{
			public override bool Tick(Actor self)
			{
				if (IsCanceling || mobile.FromCell != mobile.ToCell || self.Location.Layer != 0)
					return true;

				if (mobile.IsTraitDisabled || mobile.IsTraitPaused || mobile.IsImmovable)
					return false;

				if (NextActivity is Move move)
					foreach (var target in move.GetTargets(self))
						if (self.World.Map.CellContaining(target.CenterPosition) == self.Location)
							return true;

				var pos = self.CenterPosition;
				var center = self.World.Map.CenterOfSubCell(self.Location, mobile.ToSubCell);
				var delta = center - pos;
				if (delta == WVec.Zero || delta.Z != 0 || self.World.Map.CellContaining(pos) != self.Location)
					return true;

				mobile.Facing = delta.Yaw;
				var speed = mobile.MovementSpeedForCell(self.Location);
				if (speed > 0)
					mobile.SetCenterPosition(self, delta.Length <= speed ? center : pos + delta * speed / delta.Length);

				return false;
			}
		}

		bool SameGroup(PwWorkerSpacing other) => other != null && other.groupTick == groupTick && other.groupId == groupId;

		Actor Contact(Actor self, WPos at)
		{
			Actor first = null;
			foreach (var a in self.World.FindActorsInCircle(at, WDist.FromCells(1)))
			{
				if (a == self || a.IsDead || !a.IsInWorld || a.Owner != self.Owner || !Overlap(at, a.CenterPosition)
					|| !SameGroup(a.TraitOrDefault<PwWorkerSpacing>()))
					continue;

				if (first == null || a.ActorID > first.ActorID)
					first = a;
			}

			return first;
		}

		internal static int2 Away(Actor self, Actor other)
		{
			var direction = Direction(other.CenterPosition, self.CenterPosition);
			return direction == int2.Zero ? new int2(self.ActorID < other.ActorID ? -1 : 1, 0) : direction;
		}

		void Push(Actor self)
		{
			var other = Contact(self, self.CenterPosition);
			if (other == null || other.Trait<PwWorkerSpacing>().state == 1)
				return;

			var away = Away(self, other);
			Position(self, self.CenterPosition + new WVec(away.X * Pixel, away.Y * Pixel, 0));
		}

		// The initial formation has already resolved overlapping spawn points.
		internal void StartIdle(int frame) => counter = frame;

		int lastIdleTick = -1;

		void INotifyIdle.TickIdle(Actor self) => AdvanceIdle(self);

		void AdvanceIdle(Actor self)
		{
			if ((self.World.WorldTick & 1) != 0 || self.World.WorldTick == lastIdleTick)
				return;

			lastIdleTick = self.World.WorldTick;

			if (groupTick < 0 || !CanSettle(self, settlingHold) || !StandardSpeed(self))
			{
				if (groupTick >= 0)
					EndWalk();

				counter = Advance(counter, IdleFrames);
				return;
			}

			// On Hold, finish only the contact already in progress. As with walking,
			// process the higher slot first, then allow a single separation step.
			if (settlingHold)
			{
				if (!PwHold.IsHolding(self) || neighbor == null || !neighbor.IsInWorld || neighbor.IsDead ||
					neighbor.Owner != self.Owner || !PwHold.IsHolding(neighbor))
				{
					EndWalk();
					return;
				}

				var peer = neighbor.Trait<PwWorkerSpacing>();
				if (state != 73 && (!peer.settlingHold || !SameGroup(peer)))
				{
					EndWalk();
					return;
				}

				if (neighbor.ActorID > self.ActorID && neighbor.IsIdle && peer.settlingHold && SameGroup(peer))
					peer.AdvanceIdle(neighbor);
			}

			// A worker exit groups by the newest actor. Ordinary move groups
			// use their lowest ID. The newly born worker checks overlap first.
			if (groupId > self.ActorID && Contact(self, self.CenterPosition) is { } peerAtExit &&
				peerAtExit.ActorID == groupId && peerAtExit.IsIdle)
				peerAtExit.Trait<PwWorkerSpacing>().AdvanceIdle(peerAtExit);

			Push(self);
			if (settlingHold && state == 21)
				state = 72;
			else if (state == 1)
			{
				if (counter == 0)
				{
					neighbor = Contact(self, self.CenterPosition);
					if (neighbor != null)
					{
						state = 72;
						return;
					}

					if (!StillMoving(self))
						EndWalk();
				}

				counter = Advance(counter, IdleFrames);
			}
			else if (state == 72)
			{
				if (neighbor == null || !neighbor.IsInWorld || neighbor.IsDead || neighbor.Owner != self.Owner ||
					!SameGroup(neighbor.Trait<PwWorkerSpacing>()))
				{
					EndWalk();
					return;
				}

				mobile.Facing = Step(Away(self, neighbor)).Yaw;
				state = 73;
				counter = 0;
			}
			else if (state == 73)
			{
				counter = Advance(counter, WalkFrames);
				var offset = Step(Direction(WPos.Zero, WPos.Zero + new WVec(0, -Pixel, 0).Rotate(WRot.FromYaw(mobile.Facing))));
				var next = self.CenterPosition + offset;
				if (settlingHold)
				{
					if (Contact(self, next) == null)
						Position(self, next);
					EndWalk();
					return;
				}

				var other = Contact(self, next);
				if (other != null && other != neighbor && counter == 0)
				{
					var peer = other.Trait<PwWorkerSpacing>();
					if (peer.state == 1 && other.IsIdle && peer.CanSettle(other))
					{
						peer.state = 72;
						peer.neighbor = self;
					}

					state = 1;
				}
				else if (!Position(self, next) || other == null)
					state = 1;
			}
		}

		bool StillMoving(Actor self)
		{
			foreach (var pair in self.World.ActorsWithTrait<PwWorkerSpacing>())
				if (pair.Actor.Owner == self.Owner && SameGroup(pair.Trait) && pair.Trait.state != 1)
					return true;

			return false;
		}

		sealed class Walk(PwWorkerSpacing worker, WPos destination, CPos fallback) : Activity
		{
			readonly Mobile mobile = worker.mobile;
			WPos waypoint;
			int2 direction;
			WPos start;
			int remaining;
			static readonly int[] Alternatives = [0, 1, -1, 2, -2];

			public bool Route(Actor self)
			{
				var goal = self.World.Map.CellContaining(destination);
				bool Ground(CPos c) => worker.Ground(self, c);
				bool Building(CPos c)
				{
					foreach (var actor in self.World.ActorMap.GetActorsAt(c))
						if (actor.OccupiesSpace is Building && actor.CanBeViewedByPlayer(self.Owner))
							return true;
					return false;
				}

				if (!Ground(self.Location) || !Ground(goal) || Building(goal))
					return false;

				var via = PwWorkerWaypoint.Find(self.Location, goal, Ground, Building);
				if (via == null && PwWorkerWaypoint.FirstObstacle(self.Location, goal, c => Ground(c) && !Building(c)) != null)
					return false;

				waypoint = via.HasValue ? self.World.Map.CenterOfCell(via.Value) : destination;
				start = self.CenterPosition;
				// A dynamic blocker can send a walker back to the same corner.
				// Leave enough time for diagonals and a detour, then let Move replan.
				if (remaining == 0)
					remaining = Distance(start, destination) + 2 * 32;

				direction = Direction(start, waypoint);
				return direction != int2.Zero;
			}

			bool ResumeNative(Actor self)
			{
				worker.EndWalk();
				QueueChild(mobile.MoveTo(fallback, 8, evaluateNearestMovableCell: true, targetLineColor: mobile.Info.TargetLineColor));
				return true;
			}

			int advancedAt = -1;
			bool finished;

			public override bool Tick(Actor self)
			{
				if (advancedAt == self.World.WorldTick)
					return finished;

				// The original processes higher slots first. A worker pushed by
				// the next slot sees that slot's new position on the same tick.
				if (worker.groupTick >= 0 && (self.World.WorldTick & 1) == 0)
				{
					var group = self.World.ActorsWithTrait<PwWorkerSpacing>()
						.Where(p => p.Actor.Owner == self.Owner && worker.SameGroup(p.Trait) && p.Actor.CurrentActivity is Walk)
						.OrderByDescending(p => p.Actor.ActorID).ToArray();
					if (group.Length >= 4)
					{
						foreach (var p in group)
						{
							var walk = (Walk)p.Actor.CurrentActivity;
							if (walk.advancedAt == self.World.WorldTick)
								continue;

							walk.advancedAt = self.World.WorldTick;
							walk.finished = walk.AdvanceOne(p.Actor);
						}

						return finished;
					}
				}

				return AdvanceOne(self);
			}

			bool AdvanceOne(Actor self)
			{
				if (worker.settlingHold && PwHold.IsHolding(self))
					return true;

				if (IsCanceling || worker.state != 21 || mobile.IsTraitDisabled || mobile.IsImmovable || PwHold.IsHolding(self))
				{
					worker.EndWalk();
					return true;
				}

				if (mobile.IsTraitPaused || (self.World.WorldTick & 1) != 0)
					return false;

				if (--remaining <= 0 || !worker.StandardSpeed(self))
					return ResumeNative(self);

				worker.Push(self);
				worker.counter = Advance(worker.counter, worker.WalkFrames);
				var pos = self.CenterPosition;
				var next = pos + worker.Step(direction);
				if (Distance(pos, waypoint) < Distance(next, waypoint))
				{
					// After passing a waypoint the original tests the final goal, even
					// on a detour. At exactly one cell it still requests a new route.
					if (Distance(pos, destination) < 32)
					{
						worker.state = 1;
						mobile.FinishedMoving(self);
						return true;
					}

					if (start == pos || !Route(self))
						return ResumeNative(self);

					return false;
				}

				if (self.World.Map.CellContaining(next) != self.Location)
				{
					var forward = Direction(pos, waypoint);
					if (forward == int2.Zero)
						return ResumeNative(self);

					var facing = worker.Step(forward).Yaw;
					foreach (var delta in Alternatives)
					{
						var rotation = WRot.FromYaw(facing - new WAngle(delta * 128));
						var d = Direction(WPos.Zero, WPos.Zero + new WVec(0, -Pixel, 0).Rotate(rotation));
						if (!worker.Position(self, pos + worker.Step(d)))
							continue;

						direction = d;
						mobile.Facing = worker.Step(direction).Yaw;
						return false;
					}

					return ResumeNative(self);
				}

				mobile.Facing = worker.Step(direction).Yaw;
				worker.Position(self, next);
				return false;
			}

			public override IEnumerable<Target> GetTargets(Actor self) => [Target.FromPos(destination)];
			public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self) =>
				[new TargetLineNode(Target.FromPos(destination), mobile.Info.TargetLineColor)];
		}
	}
}
