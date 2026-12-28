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
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Activities
{
	// Ranged pursuit samples reach before each CHR step. Allied units attacking
	// the same target can pass through contact, even on a full-cell locomotor.
	// Hand blocked paths and changed terrain back to the normal Attack child.
	sealed class PwRangedPursuit(Mobile mobile, PwGroundStrideInfo gait, Target victim, WDist reach, WPos point, bool forceAttack, int budget) : Activity
	{
		const int Pixel = 32;
		int frame = gait.PursuitFrame;
		int2 direction;
		bool waiting;
		WPos? destination;

		void Route(Actor self, WPos goal)
		{
			var map = self.World.Map;
			bool Known(CPos cell) => map.Contains(cell) && self.Owner.Shroud.IsExplored(cell);
			bool Blocked(CPos cell) => !mobile.CanExistInCell(cell) || !mobile.CanStayInCell(cell)
				|| self.World.ActorMap.GetActorsAt(cell).Any(a => a.Info.HasTraitInfo<BuildingInfo>() && a.CanBeViewedByPlayer(self.Owner));
			var via = PwWorkerWaypoint.Find(self.Location, map.CellContaining(goal), Known, Blocked);
			destination = via.HasValue ? goal : null;
			point = via.HasValue ? map.CenterOfCell(via.Value) : goal;
			direction = int2.Zero;
		}

		public bool Approaching { get; private set; } = true;

		public static bool TryCreate(Actor self, Target victim, WDist reach, WPos point, bool forceAttack, out PwRangedPursuit pursuit)
		{
			pursuit = null;
			var mobile = self.Trait<Mobile>();
			var gait = self.Info.TraitInfoOrDefault<PwGroundStrideInfo>();
			if (gait == null || !gait.North.IsEmpty || self.Location.Layer != 0 || self.CenterPosition.Z != 0 ||
				mobile.FromCell != mobile.ToCell || mobile.IsTraitDisabled || mobile.IsImmovable || mobile.IsTraitPaused)
				return false;

			pursuit = new PwRangedPursuit(mobile, gait, victim, reach, point, forceAttack, PwWorkerSpacing.Distance(self.CenterPosition, victim.CenterPosition) + 64);
			if (self.CurrentActivity is MeleeAttack { CampaignScan: true })
				pursuit.Route(self, point);

			return true;
		}

		bool ChangeCell(Actor self, CPos cell)
		{
			if (!self.World.Map.Contains(cell) || !self.Owner.Shroud.IsExplored(cell) || !mobile.CanExistInCell(cell) ||
				!mobile.CanStayInCell(cell) || mobile.Locomotor.MovementSpeedForCell(cell) != 100)
				return false;

			var sub = mobile.GetAvailableSubCell(cell, mobile.ToSubCell);
			if (sub == SubCell.Invalid)
			{
				var peers = self.World.ActorMap.GetActorsAt(cell).Where(a => a != self && a.OccupiesSpace is not Aircraft).ToArray();
				if (mobile.ToSubCell != SubCell.FullCell || peers.Length != 1 || peers[0].Owner != self.Owner ||
					peers[0].CurrentActivity is not IMeleeEngagement other || other.Engaged != victim.Actor ||
					peers[0].TraitOrDefault<PwContactPush>() == null)
					return false;

				sub = SubCell.FullCell;
			}

			mobile.SetLocation(cell, sub, cell, sub);
			return true;
		}

		public override bool Tick(Actor self)
		{
			if (IsCanceling || !victim.IsValidFor(self) || !victim.Actor.CanBeViewedByPlayer(self.Owner) ||
				PwHold.IsHolding(self) || mobile.IsTraitDisabled || mobile.IsImmovable)
				return true;

			if (mobile.IsTraitPaused)
				return false;

			if (!Approaching)
			{
				// Native attack stopped when the target moved out of reach. Never
				// queue a cell-centering move while this weapon is recovering.
				if (victim.IsInRange(self.CenterPosition, reach))
					return true;

				if (self.TraitsImplementing<ISpeedModifier>().Any(m => m is PwAttackRecovery && m.GetSpeedModifier() == 0))
					return false;

				frame = 0;
				Approaching = true;
				point = victim.CenterPosition;
				direction = int2.Zero;
				waiting = false;
				return false;
			}

			waiting = !waiting;
			if (waiting)
				return false;

			var push = self.TraitOrDefault<PwContactPush>();
			if (push != null)
			{
				// Higher slots resolve their contact before this unit's stride.
				foreach (var peer in self.World.FindActorsInCircle(self.CenterPosition, WDist.FromCells(4))
					.Where(a => a.Owner == self.Owner && a.ActorID > self.ActorID && a.CurrentActivity is IMeleeEngagement other &&
						other.Engaged == victim.Actor).OrderByDescending(a => a.ActorID))
					peer.TraitOrDefault<PwContactPush>()?.Push(peer);
				push.Push(self);
			}

			var pos = self.CenterPosition;
			if (victim.IsInRange(pos, reach))
			{
				mobile.FinishedMoving(self);
				Approaching = false;
				QueueChild(new Attack(self, victim, false, forceAttack));
				return false;
			}

			if (--budget == 0 ||
				self.TraitsImplementing<ISpeedModifier>().Any(m => m is not PwDiagonalSpeed && m.GetSpeedModifier() != 100))
				return true;

			var map = self.World.Map;
			if (direction == int2.Zero)
				direction = PwWorkerSpacing.Direction(pos, point);

			WPos Step(int2 d)
			{
				var sequence = d.X == 0 || d.Y == 0 ? gait.East : gait.Southeast;
				var distance = sequence[frame].X * Pixel;
				return pos + new WVec(d.X * distance, d.Y * distance, 0);
			}

			var next = Step(direction);
			// Retain the order's first waypoint until a step would pass it.
			var passed = direction == int2.Zero || PwWorkerSpacing.Distance(pos, point) < PwWorkerSpacing.Distance(next, point);
			if (passed)
			{
				// The rejected step consumes a walk frame before the new heading.
				frame = (frame + 1) % gait.East.Length;
				if (destination is WPos goal)
				{
					Route(self, goal);
					return false;
				}

				point = victim.CenterPosition;
			}

			if (passed || map.CellContaining(next) != self.Location)
			{
				var previous = direction;
				direction = PwWorkerSpacing.Direction(pos, point);
				if (direction == int2.Zero)
					return true;

				next = Step(direction);
				var cell = map.CellContaining(next);
				if (cell != self.Location && !ChangeCell(self, cell))
				{
					// Hold the previous heading when the turn would cut a blocked corner.
					if (!destination.HasValue || direction == previous)
						return true;

					direction = previous;
					next = Step(direction);
					cell = map.CellContaining(next);
					if (cell != self.Location && !ChangeCell(self, cell))
						return true;
				}
			}

			frame = (frame + 1) % gait.East.Length;
			mobile.Facing = (next - pos).Yaw;
			mobile.SetCenterPosition(self, next);
			return false;
		}

		protected override void OnLastRun(Actor self) => mobile.FinishedMoving(self);
	}
}
