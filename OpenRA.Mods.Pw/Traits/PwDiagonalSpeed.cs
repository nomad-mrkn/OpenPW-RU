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
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Scales diagonal steps for ground units with shorter diagonal walk vectors.")]
	public class PwDiagonalSpeedInfo : TraitInfo, Requires<MobileInfo>
	{
		[FieldLoader.Require]
		[Desc("Diagonal speed as a percentage of cardinal speed.")]
		public readonly int Modifier = 100;

		public override object Create(ActorInitializer init) => new PwDiagonalSpeed(init.Self, Modifier);
	}

	public class PwDiagonalSpeed : ISpeedModifier
	{
		readonly Mobile mobile;
		readonly int modifier;

		public PwDiagonalSpeed(Actor self, int modifier)
		{
			mobile = self.Trait<Mobile>();
			this.modifier = modifier;
		}

		// Facing survives the midpoint, where Mobile switches both cells to the destination.
		int ISpeedModifier.GetSpeedModifier() => mobile.Facing.Angle % 256 == 128 ? modifier : 100;
	}
}
