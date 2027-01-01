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

using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Effects;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Plays the weapon's cast sequence at the attacker's position when its attack starts.")]
	public class WithPwWeaponCastInfo : TraitInfo
	{
		[FieldLoader.Require]
		public readonly string Image = null;

		public override object Create(ActorInitializer init) { return new WithPwWeaponCast(this); }
	}

	public class WithPwWeaponCast : INotifyAttack
	{
		readonly WithPwWeaponCastInfo info;

		public WithPwWeaponCast(WithPwWeaponCastInfo info)
		{
			this.info = info;
		}

		void INotifyAttack.PreparingAttack(Actor self, in Target target, Armament a, Barrel barrel)
		{
			// Pw.exe 0x477880 snapshots the attacker before the strike. The effect survives movement and death.
			var position = self.CenterPosition;
			self.World.AddFrameEndTask(w => w.Add(new PwSpriteEffect(w, info.Image, "cast", position, maximum: true, casting: true)));
		}

		void INotifyAttack.Attacking(Actor self, in Target target, Armament a, Barrel barrel) { }
	}
}
