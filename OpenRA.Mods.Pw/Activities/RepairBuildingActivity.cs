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
using OpenRA.Mods.Pw.Effects;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Activities
{
	// A worker repairs a damaged friendly building (Builder's repair order): it walks within RepairRange, then every
	// RepairInterval ticks restores up to RepairStep HP for RepairCost berries, including a partial last step. It
	// stops when the building is whole, gone, or the owner can't pay for the next step. While it works it faces the
	// building and has Builder.RepairCondition (its work animation); a worker that builds from range (the Elf Wizard)
	// also casts its lightning at the building, as when building.
	public class RepairBuildingActivity : Activity
	{
		const int MaxMoveAttempts = 3;
		const int Pixel = 32;

		readonly Actor building;
		readonly Builder builder;
		int moveAttempts;
		int? startedAt;
		int repairToken = Actor.InvalidConditionToken;
		ElfLightningBeam lightning;
		int nextStep;
		int frame;
		int2 along;
		bool turnIn;
		bool detour;

		public RepairBuildingActivity(Actor building, Builder builder)
		{
			this.building = building;
			this.builder = builder;
		}

		public override bool Tick(Actor self)
		{
			if (IsCanceling || !builder.CanRepair(self, building))
				return true;

			var target = Target.FromActor(building);
			if (startedAt == null && builder.Info.WorksFromRange && self.Info.HasTraitInfo<PwWorkerSpacingInfo>() &&
				building.Info.TraitInfoOrDefault<UnderConstructionInfo>() is { RepairTargetPixel: int2 offset, RepairRadius: > 0 } site &&
				Approaching(self, offset, site.RepairRadius))
				return false;

			// The footprint search selects a cell by its center. A Wizard may occupy
			// an outer subcell of that same cell, with no remaining path to walk.
			var range = builder.Info.RepairRange;
			if (!target.IsInRange(self.CenterPosition, range)
				&& !(builder.Info.WorksFromRange && target.IsInRange(self.World.Map.CenterOfCell(self.Location), range)))
			{
				StopWorking(self);
				if (moveAttempts++ >= MaxMoveAttempts)
					return true;

				// A one-cell search about the centre of a 6x4 HQ finds no walkable cell.
				QueueChild(MeleeAttack.MoveToFootprint(self, target, builder.Info.RepairRange));
				return false;
			}

			StartWorking(self);
			startedAt ??= self.World.WorldTick;
			if (self.World.WorldTick - startedAt.Value < builder.Info.RepairStartDelay
				|| self.World.WorldTick % System.Math.Max(1, builder.Info.RepairInterval) != 0)
				return false;

			var health = building.Trait<IHealth>();
			var hpToRepair = System.Math.Min(builder.Info.RepairStep, health.MaxHP - health.HP);
			if (hpToRepair <= 0 || health.MaxHP <= 0)
				return true;

			if (!self.Owner.PlayerActor.Trait<PlayerResources>().TakeCash(builder.Info.RepairCost, true))
				return true;

			health.InflictDamage(building, self, new Damage(-hpToRepair), true);
			return false;
		}

		// A Wizard beside Heaven walks along the outside edge before casting. Retain
		// the normal footprint path for the trip to the perimeter and blocked steps.
		bool Approaching(Actor self, int2 offset, int radius)
		{
			var mobile = self.Trait<Mobile>();
			var map = self.World.Map;
			var cell = self.Location - building.Location;
			var size = building.Info.TraitInfo<BuildingInfo>().Dimensions;
			if (cell.X < -1 || cell.X > size.X || cell.Y < -1 || cell.Y > size.Y ||
				self.Location.Layer != 0 || self.CenterPosition.Z != 0 || mobile.FromCell != mobile.ToCell ||
				mobile.IsTraitDisabled || mobile.IsImmovable || mobile.Locomotor.MovementSpeedForCell(self.Location) != 100 ||
				PwHold.IsHolding(self) || self.TraitsImplementing<ISpeedModifier>().Any(m => m is not PwDiagonalSpeed && m.GetSpeedModifier() != 100))
				return false;

			var target = map.CenterOfCell(building.Location) + new WVec((offset.X - 16) * Pixel, (offset.Y - 16) * Pixel, 0);
			var pos = self.CenterPosition;
			if (mobile.IsTraitPaused || self.World.WorldTick < nextStep)
				return true;

			if (PwWorkerSpacing.Distance(pos, target) <= radius)
			{
				if (frame > 0)
					mobile.FinishedMoving(self);

				return false;
			}

			// Bound the detour to a single perimeter, even at the shortest gait step.
			if (frame >= 2 * (size.X + size.Y) * 32)
				return false;

			nextStep = self.World.WorldTick + PwTime.TicksPerOriginal;
			if (along == int2.Zero)
			{
				along = cell.Y < 0 || cell.Y >= size.Y ? new int2(Math.Sign(target.X - pos.X), 0) :
					new int2(0, Math.Sign(target.Y - pos.Y));
				return along != int2.Zero;
			}

			var gait = self.Info.TraitInfo<PwGroundStrideInfo>();
			WPos Step(int2 heading)
			{
				var cycle = heading.X == 0 || heading.Y == 0 ? gait.East : gait.Southeast;
				var phase = self.World.WorldTick / PwTime.TicksPerOriginal + cycle.Length - 1;
				var distance = cycle[phase % cycle.Length].X * Pixel;
				return pos + new WVec(heading.X * distance, heading.Y * distance, 0);
			}

			var next = Step(along);
			var adjacent = map.CellContaining(next);
			if (detour && WVec.Dot(pos - map.CenterOfCell(self.Location), new WVec(along.X, along.Y, 0)) >= 0 &&
				(cell.X < 0 || cell.X >= size.X) && (cell.Y < 0 || cell.Y >= size.Y))
			{
				along = new int2(-along.X, -along.Y);
				detour = false;
				return true;
			}

			if (!detour && adjacent != self.Location && along.Y != 0 &&
				!self.World.ActorMap.GetActorsAt(adjacent).Any(a => a != self && a.CurrentActivity is RepairBuildingActivity))
				turnIn = true;

			if (turnIn)
			{
				var inward = Step(new int2(Math.Sign(target.X - pos.X), along.Y));
				if (self.World.ActorMap.GetActorsAt(map.CellContaining(inward)).Contains(building))
				{
					turnIn = false;
					// Retry the inward turn at the cell boundary before committing to a detour.
					detour = adjacent != self.Location;
				}
				else
					next = inward;
			}

			next += Separate(self);
			if (!SetPixel(self, mobile, next))
				return false;

			frame++;
			mobile.Facing = (next - pos).Yaw;
			return true;
		}

		// At contact the stationary caster steps away first. Recheck the moving
		// worker against the updated rectangle before applying its one-pixel push.
		WVec Separate(Actor self)
		{
			var bounds = self.Info.TraitInfo<PwWorkerSpacingInfo>();
			bool Overlap(Actor peer) =>
				Math.Abs(peer.CenterPosition.X - self.CenterPosition.X) < bounds.Width.Length &&
				Math.Abs(peer.CenterPosition.Y - self.CenterPosition.Y) < bounds.Height.Length;
			WVec Away(Actor a, Actor b)
			{
				var d = PwWorkerSpacing.Away(a, b);
				return new WVec(d.X * Pixel, d.Y * Pixel, 0);
			}

			var other = self.World.FindActorsInCircle(self.CenterPosition, WDist.FromCells(1))
				.Where(a => a != self && a.Info == self.Info && a.Owner == self.Owner && !a.IsDead && Overlap(a))
				.MaxByOrDefault(a => a.ActorID);
			if (other == null)
				return WVec.Zero;

			if (other.CurrentActivity is RepairBuildingActivity { startedAt: not null } casting && casting.building == building &&
				other.Trait<Mobile>() is { IsTraitPaused: false, IsTraitDisabled: false, IsImmovable: false } mobile)
				SetPixel(other, mobile, other.CenterPosition + Away(other, self));

			return Overlap(other) ? Away(self, other) : WVec.Zero;
		}

		static bool SetPixel(Actor self, Mobile mobile, WPos next)
		{
			var map = self.World.Map;
			var dest = map.CellContaining(next);
			if (dest != self.Location)
			{
				if (!map.Contains(dest) || !mobile.CanExistInCell(dest) || !mobile.CanStayInCell(dest) ||
					mobile.Locomotor.MovementSpeedForCell(dest) != 100)
					return false;

				var sub = mobile.GetAvailableSubCell(dest, mobile.ToSubCell);
				if (sub == SubCell.Invalid)
					return false;

				mobile.SetLocation(dest, sub, dest, sub);
			}

			mobile.SetCenterPosition(self, next);
			return true;
		}

		// In reach: face the building and show the work.
		void StartWorking(Actor self)
		{
			if (repairToken != Actor.InvalidConditionToken)
				return;

			var facing = self.TraitOrDefault<IFacing>();
			if (facing != null)
				facing.Facing = (building.CenterPosition - self.CenterPosition).Yaw;

			if (!string.IsNullOrEmpty(builder.Info.RepairCondition))
				repairToken = self.GrantCondition(builder.Info.RepairCondition);

			if (builder.Info.WorksFromRange)
			{
				lightning = new ElfLightningBeam(self.World, self, building);
				var beam = lightning;
				self.World.AddFrameEndTask(w => w.Add(beam));
			}
		}

		void StopWorking(Actor self)
		{
			startedAt = null;
			if (repairToken != Actor.InvalidConditionToken)
				repairToken = self.RevokeCondition(repairToken);

			lightning?.Stop();
			lightning = null;
		}

		protected override void OnLastRun(Actor self)
		{
			StopWorking(self);
		}
	}
}
