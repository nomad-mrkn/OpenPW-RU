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
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Keep the walk sequence running between original worker movement ticks.")]
	public class PwWorkerBodyInfo : WithInfantryBodyInfo, Requires<PwWorkerSpacingInfo>
	{
		public override object Create(ActorInitializer init) => new PwWorkerBody(init, this);
	}

	public class PwWorkerBody(ActorInitializer init, PwWorkerBodyInfo info) : WithInfantryBody(init, info)
	{
		readonly PwWorkerSpacing spacing = init.Self.Trait<PwWorkerSpacing>();
		readonly Mobile mobile = init.Self.Trait<Mobile>();

		protected override void Tick(Actor self)
		{
			// Mobile sees no displacement on alternate ticks. Keep the existing
			// sequence so that the renderer advances past the first walk frame.
			if (state == AnimationState.Moving && spacing.Striding && !mobile.IsTraitPaused)
				return;

			base.Tick(self);
		}
	}
}
