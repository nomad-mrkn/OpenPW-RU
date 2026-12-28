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

using System.Collections.Immutable;
using OpenRA.GameRules;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Warheads;
using OpenRA.Mods.Pw.Effects;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Warheads
{
	[Desc("Draw an original-size impact using the weapon record's RGB565 blit mode.")]
	public sealed class PwImpactWarhead : Warhead
	{
		[FieldLoader.Require]
		public readonly string Image = null;

		[SequenceReference(nameof(Image))]
		public readonly string Explosion = "impact";

		public readonly bool Darken = false;
		public readonly int2 RenderOffset = int2.Zero;
		public readonly ImmutableArray<string> ImpactSounds = [];

		public override void DoImpact(in Target target, WarheadArgs args)
		{
			if (target.Type == TargetType.Invalid)
				return;

			var world = args.SourceActor.World;
			var pos = target.CenterPosition;
			var cell = world.Map.CellContaining(pos);
			if (!world.Map.Contains(cell))
				return;

			if (target.Type == TargetType.Actor ? !IsValidAgainst(target.Actor, args.SourceActor) :
				!IsValidTarget(world.Map.DistanceAboveTerrain(pos) > AirThreshold ?
					new BitSet<TargetableType>("Air") : world.Map.GetTerrainInfo(cell).TargetTypes))
				return;

			world.AddFrameEndTask(w => w.Add(new PwSpriteEffect(w, Image, Explosion, pos, darken: Darken, offset: RenderOffset)));
			var sound = ImpactSounds.RandomOrDefault(world.LocalRandom);
			if (sound != null)
				Game.Sound.Play(SoundType.World, sound, pos);
		}
	}
}
