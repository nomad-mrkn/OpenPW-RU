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

using System.Globalization;

namespace OpenRA.Mods.Pw.Widgets
{
	internal sealed class PwBriefingLine(string text)
	{
		// The sampled reference crawl moved one pixel per 123 ms with 23 px between lines.
		public const int LineSpacing = 23;
		public const int DurationMs = LineSpacing * 123;

		readonly int[] textElementStarts = StringInfo.ParseCombiningCharacters(text);

		public bool IsEmpty => text.Length == 0;

		public string VisibleText(long elapsedMs)
		{
			if (elapsedMs >= DurationMs || IsEmpty)
				return text;

			var visible = (int)(elapsedMs * textElementStarts.Length / DurationMs);
			return text[..textElementStarts[visible]];
		}
	}
}
