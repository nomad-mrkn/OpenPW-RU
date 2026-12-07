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
using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Widgets
{
	public sealed class SelectionPortraitWidget : SpriteWidget
	{
		Sprite source;
		Sprite tinted;
		int redStep;

		[ObjectCreator.UseCtor]
		public SelectionPortraitWidget(WorldRenderer worldRenderer)
			: base(worldRenderer) { }

		SelectionPortraitWidget(SelectionPortraitWidget other)
			: base(other) { }

		public override SelectionPortraitWidget Clone() => new(this);

		public void Bind(Sprite sprite, IHealth health)
		{
			GetSprite = () => Tint(sprite, health);
			GetScale = () => sprite == null ? 1f :
				Math.Min(Bounds.Width / sprite.Size.X, Bounds.Height / sprite.Size.Y);
		}

		Sprite Tint(Sprite sprite, IHealth health)
		{
			if (sprite == null || sprite.Channel != TextureChannel.RGBA || health == null || health.MaxHP <= 0)
				return sprite;

			// Stock uses 32 palettes. Each successive palette raises the red component
			// by one 5-bit level. Preserve the existing art's 8-bit colors and alpha.
			var step = 31 - (int)(31L * Math.Clamp(health.HP, 0, health.MaxHP) / health.MaxHP);
			if (step == 0)
				return sprite;

			if (source == sprite && redStep == step)
				return tinted;

			var bounds = sprite.Bounds;
			if (source != sprite)
			{
				tinted?.Sheet.Dispose();
				var sheet = new Sheet(SheetType.BGRA, bounds.Size.NextPowerOf2());
				tinted = new Sprite(sheet, new Rectangle(0, 0, bounds.Width, bounds.Height),
					sprite.ZRamp, sprite.Offset, sprite.Channel, sprite.BlendMode, sprite.Size.X / bounds.Width);
				source = sprite;
			}

			var pixels = sprite.Sheet.GetData();
			var output = tinted.Sheet.GetData();
			var inputStride = 4 * sprite.Sheet.Size.Width;
			var outputStride = 4 * tinted.Sheet.Size.Width;
			var rowLength = 4 * bounds.Width;
			for (var y = 0; y < bounds.Height; y++)
			{
				var row = y * outputStride;
				Array.Copy(pixels, (bounds.Top + y) * inputStride + 4 * bounds.Left, output, row, rowLength);
				for (var p = row; p < row + rowLength; p += 4)
				{
					var alpha = output[p + 3];
					output[p + 2] = (byte)Math.Min(alpha, output[p + 2] + step * alpha / 31);
				}
			}

			tinted.Sheet.CommitBufferedData();
			redStep = step;
			return tinted;
		}

		public override void Removed()
		{
			tinted?.Sheet.Dispose();
			tinted = null;
			source = null;
			base.Removed();
		}
	}
}
