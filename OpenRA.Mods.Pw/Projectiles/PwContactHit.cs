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

using OpenRA.Effects;
using OpenRA.GameRules;
using OpenRA.Mods.Common.Projectiles;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Projectiles
{
	[Desc("A contact hit resolved on the original unit update following the strike frame.")]
	public sealed class PwContactHitInfo : InstantHitInfo, IProjectileInfo
	{
		IProjectile IProjectileInfo.Create(ProjectileArgs args) => AtStrike(args, base.Create(args));

		internal static IProjectile AtStrike(ProjectileArgs args, IProjectile hit)
		{
			// Structure damage uses its own update phase. Unit strikes land after
			// the complete CHR strike frame. Armament already counted the entry tick.
			if (args.GuidedTarget.Type != TargetType.Actor || args.GuidedTarget.Actor.Info.HasTraitInfo<BuildingInfo>())
				return hit;

			var world = args.SourceActor.World;
			world.Add(new DelayedAction(PwTime.TicksPerOriginal + 1, () =>
			{
				if (args.GuidedTarget.Type == TargetType.Actor)
					world.Add(hit);
			}));
			return null;
		}
	}
}
