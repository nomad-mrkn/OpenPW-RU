// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.Numerics;
using OpenRA.FileSystem;
using OpenRA.Mods.Pw.AssetInstaller;

namespace OpenRA.Mods.Pw.Widgets
{
	internal sealed class PwScoreDigits : IDisposable
	{
		readonly PwBitmapFont counter;
		readonly PwBitmapFont total;

		public bool? EnglishCounters { get; }

		public PwScoreDigits(IReadOnlyFileSystem files, bool? english, string pairedLocale = null)
		{
			if (CounterFont.Load(files, pairedLocale) is { } small)
			{
				counter = new PwBitmapFont(small);
				EnglishCounters = DetectEnglishCounters(small);
			}

			var useEnglish = pairedLocale != null ? pairedLocale == "en" : english ?? EnglishCounters ?? false;
			if ((BriefingFont.Load(files, useEnglish) ?? BriefingFont.Load(files, !useEnglish)) is { } large)
				total = new PwBitmapFont(large, clipToAdvance: true);
		}

		// Only English HUD numerals have black shadows. Skirmish maps lack campaign locale metadata.
		static bool? DetectEnglishCounters(PwBitmapFontData font)
		{
			bool? english = null;
			for (var c = '0'; c <= '9'; c++)
			{
				if (font.GlyphIndex(c) is not int index)
					return null;

				var ink = false;
				var shadow = false;
				for (var y = 0; y < font.Height; y++)
					for (var x = 0; x < font.Width; x++)
					{
						ink |= font.IsInk(index, x, y);
						shadow |= font.IsShadow(index, x, y);
					}

				if (!ink || (english.HasValue && english.Value != shadow))
					return null;

				english = shadow;
			}

			return english;
		}

		public bool TryDraw(string number, bool isTotal, float x, float y, float scale)
		{
			var face = isTotal ? total : counter;
			if (face == null)
				return false;

			// The stock scoreboard prefixes each value with a space. Its width differs by edition and face.
			var offset = face.Advance(' ').GetValueOrDefault();
			foreach (var c in number)
			{
				face.Draw(c, new Vector3(x + offset * scale, y, 0), scale);
				offset += face.Advance(c).GetValueOrDefault();
			}

			return true;
		}

		public void Dispose()
		{
			counter?.Dispose();
			total?.Dispose();
		}
	}
}
