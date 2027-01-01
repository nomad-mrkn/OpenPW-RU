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
using System.Globalization;
using System.Linq;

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
		// The first Demon objective uses 354 pixels of advance including the trailing bearing.
		public const int HeaderWidth = 354;
		public const int TranslatedHeaderWidth = 320;
		const int LastLineTravel = 114;

		public static bool CaptionFits(int width, int height, int textWidth, int textHeight) =>
			textWidth <= width - 6 && textHeight <= height - 2;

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

		public struct RecapClock
		{
			long baseline;
			long completedMs;

			public long Sample(long pageElapsedMs)
			{
				var due = (pageElapsedMs - baseline) / PixelIntervalMs;
				if (due > 0)
				{
					// Keep sub-frame precision during normal rendering. After missed
					// steps, draw one step and restart the wait from this frame.
					baseline = due == 1 ? baseline + PixelIntervalMs : pageElapsedMs;
					completedMs += PixelIntervalMs;
				}

				return completedMs;
			}
		}

		public static int? Travel(long elapsedMs, int lineCount, int? trailingLines = null)
		{
			if (trailingLines is int blanks)
			{
				// The recap starts 16 pixels below row 465. Its last line stops one pitch
				// above that row for each blank before @. The widget measures travel from row 463.
				const int StartBelow = 16;
				var limit = StartBelow + (lineCount - 1 + blanks) * LinePitch;
				return (int)Math.Min(elapsedMs / PixelIntervalMs, limit) - StartBelow - 2;
			}

			if (elapsedMs < EntryDelayMs)
				return null;

			return (int)Math.Min((elapsedMs - EntryDelayMs) / PixelIntervalMs, (lineCount - 1) * LinePitch + LastLineTravel);
		}

		static int Width(string text, Func<char, int> advance)
		{
			var width = 0;
			foreach (var c in text)
				width += advance(c);

			return width;
		}

		// Keep wrapped objectives aligned with the value after the localized field name.
		public static IEnumerable<(string Text, int Offset)> HeaderLines(string header, int width, Func<char, int> advance)
		{
			foreach (var line in header.Split('\n'))
			{
				var colon = line.IndexOf(':');
				var prefix = colon < 0 ? "" : line[..colon].TrimEnd() + " : ";
				var body = line[(colon + 1)..].TrimStart();
				foreach (var row in HeaderRows(prefix, body, width, text => Width(text, advance)))
					yield return row;
			}
		}

		// Translations use a single UI font. Measure and draw complete runs in window pixels.
		public static IEnumerable<(string Text, int Offset)> TranslatedHeaderLines(string header, int width, Func<string, int> measure)
		{
			foreach (var line in header.Split('\n'))
			{
				var start = line.IndexOf(": ", StringComparison.Ordinal);
				var split = start < 0 ? 0 : start + 2;
				foreach (var row in HeaderRows(line[..split], line[split..], width, measure))
					yield return row;
			}
		}

		static IEnumerable<(string Text, int Offset)> HeaderRows(string prefix, string body, int width, Func<string, int> measure)
		{
			var line = prefix + body;
			if (measure(line) <= width)
			{
				yield return (line, 0);
				yield break;
			}

			var indent = measure(prefix);
			if (indent > 0 && indent < width)
			{
				var rows = WrapLine(body, width - indent, measure).ToArray();
				rows[0] = prefix + rows[0];
				if (measure(rows[0]) <= width && rows.Skip(1).All(s => indent + measure(s) <= width))
				{
					for (var i = 0; i < rows.Length; i++)
						yield return (rows[i], i == 0 ? 0 : indent);

					yield break;
				}
			}

			// A wide field name can leave too little room for even one text element.
			foreach (var row in WrapLine(line, width, measure))
				yield return (row, 0);
		}

		public static IEnumerable<string> Wrap(string text, int width, Func<char, int> advance)
		{
			foreach (var line in text.Split('\n'))
				foreach (var segment in WrapLine(line, width, s => Width(s, advance)))
					yield return segment;
		}

		static IEnumerable<string> WrapLine(string line, int width, Func<string, int> measure)
		{
			if (measure(line) <= width)
			{
				yield return line;
				yield break;
			}

			line = line.TrimEnd(' ');
			var row = "";
			var first = true;
			foreach (var word in line.Split(' '))
			{
				var candidate = first ? word : row + " " + word;
				first = false;
				if (measure(candidate) <= width)
				{
					row = candidate;
					continue;
				}

				if (row.Length > 0)
					yield return row;

				row = word;
				if (measure(word) <= width)
					continue;

				// Only split oversized words. A single wide text element must still make progress.
				var start = 0;
				for (var i = 0; i < word.Length;)
				{
					var end = i + StringInfo.GetNextTextElementLength(word, i);
					if (i > start && measure(word[start..end]) > width)
					{
						yield return word[start..i];
						start = i;
					}

					i = end;
				}

				row = word[start..];
			}

			yield return row;
		}
	}
}
