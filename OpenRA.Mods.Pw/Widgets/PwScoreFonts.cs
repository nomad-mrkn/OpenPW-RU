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
using System.Collections.Generic;
using OpenRA.Graphics;

namespace OpenRA.Mods.Pw.Widgets
{
	static class PwScoreFonts
	{
		public static int ColumnWidth(float scale) => (int)(49 * scale);

		public static SpriteFont Heading(IReadOnlyDictionary<string, SpriteFont> fonts, ReadOnlySpan<string> headings, float scale)
		{
			var width = ColumnWidth(scale);
			if (Fits(fonts["Regular"], headings, width))
				return fonts["Regular"];

			return Fits(fonts["Small"], headings, width) ? fonts["Small"] : fonts["Tiny"];
		}

		static bool Fits(SpriteFont font, ReadOnlySpan<string> labels, int width)
		{
			foreach (var label in labels)
				if (font.Measure(label).X > width)
					return false;

			return true;
		}

		public static SpriteFont Button(IReadOnlyDictionary<string, SpriteFont> fonts, string next, float scale)
		{
			// The outline extends two logical pixels on each side inside the inset frame.
			var width = (int)(126 * scale) - 4;
			if (fonts["MediumBold"].Measure(next).X <= width)
				return fonts["MediumBold"];

			return fonts["Bold"].Measure(next).X <= width ? fonts["Bold"] : fonts["TinyBold"];
		}
	}
}
