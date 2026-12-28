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
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Begin an ordered shot from hover on the next original simulation step.")]
	public class PwAttackAircraftInfo : AttackAircraftInfo
	{
		public override object Create(ActorInitializer init) => new PwAttackAircraft(init.Self, this);
	}

	public class PwAttackAircraft(Actor actor, PwAttackAircraftInfo info) : AttackAircraft(actor, info)
	{
		[VerifySync]
		int readyTick;

		public override void OnResolveAttackOrder(Actor self, Activity activity, in Target target, bool queued, bool forceAttack)
		{
			base.OnResolveAttackOrder(self, activity, target, queued, forceAttack);
			if (!queued && target.Type == TargetType.Actor && target.IsInRange(self.CenterPosition, GetMaximumRangeVersusTarget(target)))
				readyTick = self.World.WorldTick + PwTime.TicksPerOriginal;
		}

		// Approach delays FlyAttack until its range check. AttackFollow can
		// select a passing enemy in the meantime, so withhold fire until handoff.
		protected override bool CanAttack(Actor self, in Target target) =>
			self.World.WorldTick >= readyTick && self.CurrentActivity is not PwAirStride.Approach && base.CanAttack(self, target);
	}

	[Desc("Resume pursuit after the weapon recovers from a shot.")]
	public class PwAttackRecoveryInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) => new PwAttackRecovery(init.Self);
	}

	public class PwAttackRecovery(Actor self) : ISpeedModifier, INotifyAttack
	{
		Activity pursuit;
		Armament weapon;
		int resumeTick;

		void INotifyAttack.PreparingAttack(Actor actor, in Target target, Armament a, Barrel barrel)
		{
			pursuit = actor.CurrentActivity is MeleeAttack or FlyAttack ? actor.CurrentActivity : null;
			weapon = a;

			// Campaign auto-attacks can pursue after the swing ends while the reload continues.
			var delay = pursuit is MeleeAttack { CampaignScan: true }
				? actor.Info.TraitInfoOrDefault<PwLevelsInfo>()?.AttackDelay ?? 0 : 0;
			resumeTick = delay > 0 ? actor.World.WorldTick + System.Math.Max(a.Info.FireDelay, a.Weapon.ReloadDelay - delay) : int.MaxValue;
		}

		void INotifyAttack.Attacking(Actor actor, in Target target, Armament a, Barrel barrel) { }

		// Only the same attack waits. A new order can move during reload.
		int ISpeedModifier.GetSpeedModifier() =>
			pursuit is { IsCanceling: false } && self.CurrentActivity == pursuit && weapon.FireDelay > 0
				&& self.World.WorldTick < resumeTick ? 0 : 100;
	}
}
