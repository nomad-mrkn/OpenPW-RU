#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the
 * License, or (at your option) any later version. For more information,
 * see COPYING.
 */
#endregion

using System;
using System.Collections.Generic;

namespace OpenRA.Mods.Pw.Widgets
{
	internal static class PwBriefingCrawl
	{
		public const int LinePitch = 23;
		public const int ClipTop = 210;
		public const int EntryRow = 465;
		public const int EntryDelayMs = 1320;
		public const int PixelIntervalMs = 80;
		public const int IllustrationDelayMs = 15000;
		public const int HeaderWidth = 320;
		const int LastLineTravel = 114;

		// Advance measurements in Unicode order for the FreeSans fallback.
		static readonly byte[] CyrillicUpper = [9, 10, 9, 9, 10, 11, 12, 9, 9, 9, 8, 8, 11, 9, 11, 9,
			9, 9, 10, 9, 11, 10, 9, 8, 12, 11, 11, 11, 10, 11, 12, 10];
		static readonly byte[] CyrillicLower = [8, 8, 6, 6, 7, 7, 10, 7, 7, 8, 8, 7, 10, 8, 7, 8,
			8, 7, 10, 8, 10, 8, 8, 7, 10, 12, 7, 8, 5, 7, 9, 8];
		static readonly byte[] Ascii = [12, 5, 5, 10, 9, 11, 11, 3, 7, 7, 7, 9, 5, 9, 4, 6,
			10, 3, 9, 9, 11, 9, 10, 11, 9, 10, 3, 4, 6, 9, 6, 8, 12, 10, 9, 8, 9, 10,
			10, 11, 9, 8, 9, 9, 9, 11, 10, 11, 10, 10, 10, 10, 10, 10, 11, 12, 11, 10, 10,
			6, 6, 5, 8, 9, 3, 9, 7, 8, 8, 8, 8, 9, 8, 4, 7, 8, 3, 11, 9, 9, 8, 10, 7,
			7, 7, 8, 9, 10, 7, 8, 7, 7, 3, 7, 10];

		public static int? ReferenceAdvance(char c) => c switch
		{
			>= 'А' and <= 'Я' => CyrillicUpper[c - 'А'],
			>= 'а' and <= 'я' => CyrillicLower[c - 'а'],
			>= ' ' and <= '~' => Ascii[c - ' '],
			'Ё' or 'ё' or '—' or '–' or '…' or '«' or '»' => 12,
			_ => null
		};

		public static int? Travel(long elapsedMs, int lineCount)
		{
			if (elapsedMs < EntryDelayMs)
				return null;

			return (int)Math.Min((elapsedMs - EntryDelayMs) / PixelIntervalMs, (lineCount - 1) * LinePitch + LastLineTravel);
		}

		// Keep wrapped objectives aligned with the value after the localized field name.
		public static IEnumerable<(string Text, int Offset)> HeaderLines(string header, int width, Func<char, int> advance)
		{
			foreach (var line in header.Split('\n'))
			{
				var colon = line.IndexOf(':');
				var prefix = colon < 0 ? "" : line[..colon].TrimEnd() + " : ";
				var indent = 0;
				foreach (var c in prefix)
					indent += advance(c);

				var body = line[(colon + 1)..].TrimStart();
				foreach (var segment in Wrap(body, Math.Max(1, width - indent), advance))
				{
					yield return (prefix + segment, prefix.Length == 0 ? indent : 0);
					prefix = "";
				}
			}
		}

		// Preserve authored line breaks. Rewrap older converted paragraphs and lines that exceed the viewport.
		public static IEnumerable<string> Wrap(string text, int width, Func<char, int> advance)
		{
			foreach (var line in text.Split('\n'))
			{
				var start = 0;
				var lastSpace = -1;
				var used = 0;
				for (var i = 0; i < line.Length; i++)
				{
					if (line[i] == ' ')
						lastSpace = i;

					used += advance(line[i]);
					if (used <= width || lastSpace <= start)
						continue;

					yield return line[start..lastSpace];
					i = lastSpace;
					start = i + 1;
					used = 0;
				}

				yield return line[start..];
			}
		}
	}
}
