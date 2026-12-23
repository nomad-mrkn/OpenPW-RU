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

		readonly Actor building;
		readonly Builder builder;
		int moveAttempts;
		int? startedAt;
		int repairToken = Actor.InvalidConditionToken;
		ElfLightningBeam lightning;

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
