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
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("The unit stands still from the start of its attack until the blow lands (the Armament's FireDelay), then goes on.",
		"Without it, a unit after a target on the run keeps walking through its blow, and the engine then shows it walking",
		"(WithInfantryBody), not attacking: it glides along beside its target, which takes damage from nothing. Another",
		"order, a move away for one, frees it at once.")]
	public class PwStandToStrikeInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) { return new PwStandToStrike(init.Self); }
	}

	public class PwStandToStrike : ISpeedModifier, INotifyAttack
	{
		readonly Actor self;

		// The attack it strikes in, and the tick the blow lands.
		Activity attack;
		int until;

		public PwStandToStrike(Actor self)
		{
			this.self = self;
		}

		void INotifyAttack.PreparingAttack(Actor self, in Target target, Armament a, Barrel barrel)
		{
			attack = self.CurrentActivity;
			until = self.World.WorldTick + a.Info.FireDelay;
		}

		void INotifyAttack.Attacking(Actor self, in Target target, Armament a, Barrel barrel) { }

		// Removing a campaign actor can end the activity while the armament
		// still owes the blow that it prepared before the scene.
		internal bool StrikePending => self.World.WorldTick < until;

		int ISpeedModifier.GetSpeedModifier() =>
			StrikePending && attack != null && self.CurrentActivity == attack && !attack.IsCanceling ? 0 : 100;
	}
}
