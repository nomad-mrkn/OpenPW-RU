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
using System.Numerics;
using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw.Widgets
{
	internal sealed class PwBitmapFont : IDisposable
	{
		const int Columns = 16;

		readonly PwBitmapFontData data;
		readonly Sheet sheet;
		readonly Sprite[] glyphs = new Sprite[PwBitmapFontData.GlyphCount];

		public PwBitmapFont(PwBitmapFontData data, bool clipToAdvance = false)
		{
			this.data = data;
			var size = new Size(Columns * data.Width, glyphs.Length / Columns * data.Height).NextPowerOf2();
			sheet = new Sheet(SheetType.BGRA, size);
			var pixels = sheet.GetData();
			for (var i = 0; i < glyphs.Length; i++)
			{
				var location = new Rectangle(i % Columns * data.Width, i / Columns * data.Height, data.Width, data.Height);
				data.CopyGlyph(i, pixels.AsSpan(4 * (location.Y * size.Width + location.X)), 4 * size.Width);
				var advance = data.Advance(i);
				if (clipToAdvance && advance > 0 && advance < data.Width)
					location = new Rectangle(location.X, location.Y, advance, data.Height);

				glyphs[i] = new Sprite(sheet, location, TextureChannel.RGBA);
			}

			sheet.ReleaseBuffer();
		}

		public int? Advance(char c) => data.GlyphIndex(c) is int index ? data.Advance(index) : null;

		public bool Draw(char c, Vector3 position, float scale)
		{
			if (data.GlyphIndex(c) is not int index)
				return false;

			Game.Renderer.RgbaSpriteRenderer.DrawSprite(glyphs[index], position, scale);
			return true;
		}

		public void Dispose() => sheet.Dispose();
	}
}
