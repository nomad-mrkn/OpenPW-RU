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
	[Desc("Resume pursuit after the weapon recovers from a shot.")]
	public class PwAttackRecoveryInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) => new PwAttackRecovery(init.Self);
	}

	public class PwAttackRecovery(Actor self) : ISpeedModifier, INotifyAttack
	{
		Activity pursuit;
		Armament weapon;

		void INotifyAttack.PreparingAttack(Actor actor, in Target target, Armament a, Barrel barrel)
		{
			pursuit = actor.CurrentActivity is MeleeAttack or FlyAttack ? actor.CurrentActivity : null;
			weapon = a;
		}

		void INotifyAttack.Attacking(Actor actor, in Target target, Armament a, Barrel barrel) { }

		// Only the same attack waits. A new order can move during reload.
		int ISpeedModifier.GetSpeedModifier() =>
			pursuit is { IsCanceling: false } && self.CurrentActivity == pursuit && weapon.FireDelay > 0 ? 0 : 100;
	}
}
