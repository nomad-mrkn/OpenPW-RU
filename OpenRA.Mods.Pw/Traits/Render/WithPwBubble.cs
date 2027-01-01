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

using System;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Loop the trapped unit's Bubble frames, then finish the current group on release.")]
	public class WithPwBubbleInfo : ConditionalTraitInfo, Requires<RenderSpritesInfo>
	{
		[FieldLoader.Require]
		public readonly string Image = null;

		[SequenceReference(nameof(Image))]
		public readonly string Sequence = "impact";

		[Desc("Bubble size from CHR offset 0x180: 0 small, 1 medium, 2 large.")]
		public readonly int Size = 0;

		public override object Create(ActorInitializer init) => new WithPwBubble(init.Self, this);
	}

	public class WithPwBubble : ConditionalTrait<WithPwBubbleInfo>
	{
		const int LoopLength = 9;
		const int GroupLength = 12;
		readonly World world;
		readonly Animation overlay;
		int start = -1;
		int cycleStart;

		public WithPwBubble(Actor self, WithPwBubbleInfo info)
			: base(info)
		{
			world = self.World;
			overlay = new Animation(world, info.Image);
			overlay.PlayFetchIndex(info.Sequence, () => Math.Max(0, SequenceIndex));
			self.Trait<RenderSprites>().Add(new AnimationWithOffset(overlay, null, () => SequenceIndex < 0,
				p => RenderUtils.ZOffsetFromCenter(self, p, 1)));
		}

		internal int Frame => SequenceIndex < 0 ? -1 : overlay.CurrentFrame;

		int SequenceIndex
		{
			get
			{
				if (start < 0)
					return -1;

				var elapsed = (world.WorldTick - start) / PwTime.TicksPerOriginal;
				var frame = IsTraitDisabled ? elapsed - cycleStart : elapsed % LoopLength;
				return frame < GroupLength ? Info.Size * GroupLength + frame : -1;
			}
		}

		protected override void TraitEnabled(Actor self)
		{
			start = world.WorldTick;
			overlay.Tick();
		}

		protected override void TraitDisabled(Actor self)
		{
			// Pw.exe 0x47753d checks the flag before advancing, including on the wrap tick.
			var previous = Math.Max(0, world.WorldTick - start - 1) / PwTime.TicksPerOriginal;
			cycleStart = previous / LoopLength * LoopLength;
			overlay.Tick();
		}
	}
}
