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
using System.Text;

namespace OpenRA.Mods.Pw
{
	// A proportional single-byte face: 256 advances, then 256 row-major indexed cells.
	internal sealed class PwBitmapFontData
	{
		public const int GlyphCount = 256;
		public const int PaletteBytes = 4 * GlyphCount;

		readonly byte[] font;
		readonly byte[] palette;
		readonly Dictionary<char, int> glyphIndices = [];

		public readonly int Width;
		public readonly int Height;

		PwBitmapFontData(byte[] font, byte[] palette, int width, int height, Encoding encoding)
		{
			this.font = font;
			this.palette = palette;
			Width = width;
			Height = height;

			var indices = new byte[GlyphCount];
			for (var i = 0; i < indices.Length; i++)
				indices[i] = (byte)i;

			var characters = encoding.GetChars(indices);
			for (var i = ' '; i < characters.Length; i++)
				glyphIndices.TryAdd(characters[i], i);
		}

		public static PwBitmapFontData Decode(byte[] font, byte[] palette, int width, int height, int codePage)
		{
			if (font?.Length != GlyphCount * (1 + width * height) || palette?.Length != PaletteBytes)
				return null;

			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
			return new PwBitmapFontData(font, palette, width, height, Encoding.GetEncoding(codePage));
		}

		public int? GlyphIndex(char c) => glyphIndices.TryGetValue(c, out var index) ? index : null;
		public int Advance(int index) => font[index];

		public byte CellValue(int index, int x, int y) => font[GlyphCount + index * Width * Height + y * Width + x];

		public bool IsInk(int index, int x, int y)
		{
			var cell = CellValue(index, x, y);
			if (cell == 0)
				return false;

			var color = cell * 4;
			return palette[color] != 0 || palette[color + 1] != 0 || palette[color + 2] != 0;
		}

		public bool IsShadow(int index, int x, int y)
		{
			var cell = CellValue(index, x, y);
			if (cell == 0)
				return false;

			var color = cell * 4;
			return palette[color] == 0 && palette[color + 1] == 0 && palette[color + 2] == 0;
		}

		public (byte R, byte G, byte B) CellRgb(int index, int x, int y)
		{
			var cell = CellValue(index, x, y);
			if (cell == 0)
				return (0, 0, 0);

			var color = cell * 4;
			return (Expand5(palette[color]), Expand6(palette[color + 1]), Expand5(palette[color + 2]));
		}

		public void CopyGlyph(int index, Span<byte> bgra, int stride)
		{
			var cell = font.AsSpan(GlyphCount + index * Width * Height, Width * Height);
			for (var y = 0; y < Height; y++)
				for (var x = 0; x < Width; x++)
				{
					var pixel = bgra.Slice(y * stride + x * 4, 4);
					var color = cell[y * Width + x] * 4;
					if (color == 0)
						pixel.Clear();
					else
					{
						pixel[0] = Expand5(palette[color + 2]);
						pixel[1] = Expand6(palette[color + 1]);
						pixel[2] = Expand5(palette[color]);
						pixel[3] = byte.MaxValue;
					}
				}
		}

		// Expand the stock RGB565 palette back to eight bits per channel.
		static byte Expand5(byte value) => (byte)((value & 0xf8) | (value >> 5));
		static byte Expand6(byte value) => (byte)((value & 0xfc) | (value >> 6));
	}
}
