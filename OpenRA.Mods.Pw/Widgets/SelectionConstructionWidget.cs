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
using OpenRA.Mods.Common.Widgets;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw.Widgets
{
	public sealed class SelectionConstructionWidget : LabelWithTooltipWidget
	{
		public float Progress;

		[ObjectCreator.UseCtor]
		public SelectionConstructionWidget(ModData modData)
			: base(modData) { }

		public override void Draw()
		{
			var bounds = RenderBounds;
			int X(int x) => bounds.Left + (int)MathF.Round(x * bounds.Width / 133f);
			int Y(int y) => bounds.Top + (int)MathF.Round(y * bounds.Height / 9f);
			void Fill(int x, int y, int right, int bottom, Color color) =>
				WidgetUtils.FillRectWithColor(Rectangle.FromLTRB(X(x), Y(y), X(right), Y(bottom)), color);

			Fill(0, 0, 133, 9, Color.FromArgb(16, 48, 99));
			Fill(1, 1, 132, 8, Color.FromArgb(214, 146, 66));
			Fill(2, 2, 131, 7, Color.FromArgb(16, 32, 66));
			var segments = (int)MathF.Ceiling(32 * Progress);
			for (var i = 0; i < segments; i++)
				Fill(3 + 4 * i, 3, 6 + 4 * i, 6, Color.FromArgb(0, 190, 0));
		}
	}
}
