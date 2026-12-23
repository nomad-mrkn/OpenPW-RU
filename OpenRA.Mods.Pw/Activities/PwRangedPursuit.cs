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
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Activities
{
	// Ranged pursuit samples reach before each CHR step. Allied units attacking
	// the same target can pass through contact, even on a full-cell locomotor.
	// Hand blocked paths and changed terrain back to the normal Attack child.
	sealed class PwRangedPursuit(Mobile mobile, PwGroundStrideInfo gait, Target victim, WDist reach, int budget) : Activity
	{
		const int Pixel = 32;
		int frame;
		int2 direction;
		bool waiting;

		public static bool TryCreate(Actor self, Target victim, WDist reach, out PwRangedPursuit pursuit)
		{
			pursuit = null;
			var mobile = self.Trait<Mobile>();
			var gait = self.Info.TraitInfoOrDefault<PwGroundStrideInfo>();
			if (gait == null || !gait.North.IsEmpty || self.Location.Layer != 0 || self.CenterPosition.Z != 0 ||
				mobile.FromCell != mobile.ToCell || mobile.IsTraitDisabled || mobile.IsImmovable || mobile.IsTraitPaused)
				return false;

			pursuit = new PwRangedPursuit(mobile, gait, victim, reach, PwWorkerSpacing.Distance(self.CenterPosition, victim.CenterPosition) + 64);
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

			waiting = !waiting;
			if (waiting)
				return false;

			var pos = self.CenterPosition;
			if (victim.IsInRange(pos, reach) || --budget == 0 ||
				self.TraitsImplementing<ISpeedModifier>().Any(m => m is not PwDiagonalSpeed && m.GetSpeedModifier() != 100))
				return true;

			var map = self.World.Map;
			if (direction == int2.Zero)
				direction = PwWorkerSpacing.Direction(pos, victim.CenterPosition);

			WPos Step(int2 d)
			{
				var sequence = d.X == 0 || d.Y == 0 ? gait.East : gait.Southeast;
				var distance = sequence[frame].X * Pixel;
				return pos + new WVec(d.X * distance, d.Y * distance, 0);
			}

			var next = Step(direction);
			if (map.CellContaining(next) != self.Location)
			{
				direction = PwWorkerSpacing.Direction(pos, victim.CenterPosition);
				next = Step(direction);
				var cell = map.CellContaining(next);
				if (cell != self.Location && !ChangeCell(self, cell))
					return true;
			}

			frame = (frame + 1) % gait.East.Length;
			mobile.Facing = (next - pos).Yaw;
			mobile.SetCenterPosition(self, next);
			return false;
		}

		protected override void OnLastRun(Actor self) => mobile.FinishedMoving(self);
	}
}
