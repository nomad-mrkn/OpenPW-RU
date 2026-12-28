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

using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;

namespace OpenRA.Mods.Pw.Widgets
{
	public class PwTrainingIconWidget : SpriteWidget
	{
		internal ProductionItem Item;
		ProductionItem pressed;
		int pressedSelection;

		[ObjectCreator.UseCtor]
		public PwTrainingIconWidget(WorldRenderer worldRenderer)
			: base(worldRenderer) { }

		public override bool HandleMouseInput(MouseInput mi)
		{
			if (mi.Button != MouseButton.Left)
				return false;

			// Selection can change between mouse events before the strip refreshes.
			if (mi.Event == MouseInputEvent.Down && Item?.Queue is PwProductionQueue source &&
				source.Actor.World.Selection.Contains(source.Actor) && TakeMouseFocus(mi))
			{
				pressed = Item;
				pressedSelection = source.Actor.World.Selection.Hash;
				return true;
			}

			if (mi.Event == MouseInputEvent.Up && HasMouseFocus)
			{
				if (pressed == Item && Item?.Queue is PwProductionQueue queue && queue.Enabled &&
					queue.Actor.World.Selection.Hash == pressedSelection && RenderBounds.Contains(mi.Location))
					queue.CancelEntry(Item);

				pressed = null;
				return YieldMouseFocus(mi);
			}

			return HasMouseFocus;
		}
	}
}
