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

using System.Collections.Generic;
using OpenRA.Effects;
using OpenRA.Graphics;
using OpenRA.Mods.Pw.Traits.Render;

namespace OpenRA.Mods.Pw.Effects
{
	// The stock effect is visible on the impact tick and advances one frame per
	// original tick. The spell record selects the RGB565 blitter for each part.
	sealed class PwSpriteEffect : IEffect, ISpatiallyPartitionable
	{
		readonly Animation animation;
		readonly Actor follow;
		readonly bool darken;
		readonly bool maximum;
		WPos position;

		public PwSpriteEffect(World world, string image, string sequence, WPos position, Actor follow = null, bool darken = false, bool maximum = false, bool casting = false)
		{
			this.position = position;
			this.follow = follow;
			this.darken = darken;
			this.maximum = maximum;
			animation = new Animation(world, image);
			animation.PlayThen(sequence, () => world.AddFrameEndTask(w =>
			{
				w.Remove(this);
				w.ScreenMap.Remove(this);
			}));
			// The cast advances on the invocation tick, before its first draw.
			if (casting)
				animation.Tick(animation.CurrentSequence.Tick);

			world.ScreenMap.Add(this, position, animation.Image);
		}

		public void Tick(World world)
		{
			animation.Tick();
			if (follow != null && follow.IsInWorld && !follow.IsDead)
				position = follow.CenterPosition;

			world.ScreenMap.Update(this, position, animation.Image);
		}

		public IEnumerable<IRenderable> Render(WorldRenderer wr)
		{
			if (wr.World.FogObscures(position))
				yield break;

			var effect = PwDamageRenderable.FromSprite(wr.World, animation.Image, position, darken: darken, zOffset: 1);
			yield return maximum && effect is PwDamageRenderable sprite ? sprite with { Maximum = true } : effect;
		}
	}
}
