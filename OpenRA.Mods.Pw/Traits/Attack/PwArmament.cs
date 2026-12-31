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

using System.Linq;
using OpenRA.GameRules;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Armament whose maximum range adds the original flat range bonuses in pixels exactly (levels and upgrades).")]
	public sealed class PwArmamentInfo : ArmamentInfo
	{
		public override object Create(ActorInitializer init) { return new PwArmament(init.Self, this); }
	}

	public sealed class PwArmament : Armament
	{
		readonly Actor self;

		public PwArmament(Actor self, PwArmamentInfo info)
			: base(self, info)
		{
			this.self = self;
		}

		public override WDist MaxRange() => BonusRange(self, Weapon) ?? base.MaxRange();

		// The exact range in WDist, or null when no level/upgrade range bonus is active.
		internal static WDist? BonusRange(Actor self, WeaponInfo weapon)
		{
			var bonus = self.TraitsImplementing<IPwRangeBonus>().Sum(b => b.RangeBonusPixels);
			return bonus == 0 ? null : new WDist(weapon.Range.Length + bonus * PwSplashGeometry.Pixel);
		}
	}
}
