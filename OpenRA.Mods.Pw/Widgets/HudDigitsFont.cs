#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version.
 */
#endregion

using System;
using System.Numerics;
using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw.Widgets
{
	// The stock HUD counter face (Fe1011rd.fnt) draws crisp white digit cells with a separate opaque shadow in the
	// English edition and no shadow in the Russian edition. Advances are the stock cell advances per edition.
	internal sealed class HudDigitsFont : IDisposable
	{
		public const int CellWidth = 10;
		public const int CellHeight = 11;

		const int Columns = 16;
		const string Glyphs = "0123456789/";
		static readonly int[] EnglishAdvances = [7, 5, 7, 7, 6, 7, 7, 6, 7, 7, 5];
		static readonly int[] RussianAdvances = [6, 3, 6, 6, 6, 6, 6, 5, 6, 6, 4];

		readonly bool compact;
		readonly Sheet sheet;
		readonly Sprite[] sprites = new Sprite[Glyphs.Length];

		public Color InkColor { get; }

		public HudDigitsFont(PwBitmapFontData data, bool compact)
		{
			this.compact = compact;
			var size = new Size(Columns * CellWidth, CellHeight).NextPowerOf2();
			sheet = new Sheet(SheetType.BGRA, size);
			var pixels = sheet.GetData();
			var inkColor = Color.White;
			var hasInkColor = false;

			for (var i = 0; i < Glyphs.Length; i++)
			{
				if (data.GlyphIndex(Glyphs[i]) is not int glyphIndex)
					continue;

				var location = new Rectangle(i % Columns * CellWidth, i / Columns * CellHeight, CellWidth, CellHeight);
				for (var y = 0; y < CellHeight; y++)
					for (var x = 0; x < CellWidth; x++)
					{
						if (!data.IsInk(glyphIndex, x, y))
							continue;

						var offset = 4 * ((location.Y + y) * size.Width + location.X + x);
						pixels[offset] = byte.MaxValue;
						pixels[offset + 1] = byte.MaxValue;
						pixels[offset + 2] = byte.MaxValue;
						pixels[offset + 3] = byte.MaxValue;
						if (!hasInkColor)
						{
							var (r, g, b) = data.CellRgb(glyphIndex, x, y);
							inkColor = Color.FromArgb(255, r, g, b);
							hasInkColor = true;
						}
					}

				sprites[i] = new Sprite(sheet, location, TextureChannel.RGBA);
			}

			InkColor = inkColor;
			sheet.ReleaseBuffer();
		}

		public static int Advance(char c, bool compact)
		{
			var index = Glyphs.IndexOf(c);
			if (index < 0)
				return 0;

			return (compact ? RussianAdvances : EnglishAdvances)[index];
		}

		public static int Measure(string text, bool compact)
		{
			var width = 0;
			foreach (var c in text)
				width += Advance(c, compact);

			return width;
		}

		public int Advance(char c) => Advance(c, compact);

		public void DrawText(string text, int2 origin, Color color, bool shadow)
		{
			if (shadow)
			{
				var x = origin.X + 1;
				foreach (var c in text)
				{
					DrawGlyph(c, x, origin.Y + 1, Color.Black);
					x += Advance(c);
				}
			}

			var foregroundX = origin.X;
			foreach (var c in text)
			{
				DrawGlyph(c, foregroundX, origin.Y, color);
				foregroundX += Advance(c);
			}
		}

		void DrawGlyph(char c, int x, int y, Color color)
		{
			var index = Glyphs.IndexOf(c);
			if (index < 0 || sprites[index] == null)
				return;

			Game.Renderer.RgbaSpriteRenderer.DrawSprite(sprites[index], new Vector3(x, y, 0), 1f, color.ToVector3(), 1f);
		}

		public void Dispose() => sheet.Dispose();
	}
}
