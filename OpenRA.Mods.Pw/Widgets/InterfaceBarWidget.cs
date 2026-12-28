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
using OpenRA.Mods.Common.Widgets;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	// The original counters use proportional spacing. FreeSans has tabular digits.
	public sealed class ResourceCounterWidget : LabelWithTooltipWidget
	{
		readonly bool compact;
		static readonly string[] Digits = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"];

		[ObjectCreator.UseCtor]
		public ResourceCounterWidget(ModData modData)
			: base(modData)
		{
			compact = modData.FileSystemLoader is PwFileSystemLoader { UiLocale: "ru" };
		}

		// Keep a pixel between narrow strokes. The measured zero pitches are 7 (EN) and 6 (RU).
		int Advance(char c, int digitWidth) => c == '/' ? (compact ? 3 : 4)
			: digitWidth - (compact ? 1 : 0) - (c == '1' ? 2 : 0);

		// The compact leading one already occupies the gap before the next digit.
		int Leading(string text) => text.Length == 0 || (compact && text[0] == '1') ? 0 : 1;

		static bool IsCounter(string text) => text.AsSpan().IndexOfAnyExcept("0123456789/") < 0;

		internal int TextWidth()
		{
			var text = GetText();
			var font = Game.Renderer.Fonts[Font];
			if (!IsCounter(text))
				return font.Measure(text).X;

			var digitWidth = font.Measure("0").X;
			var width = Leading(text);
			foreach (var c in text)
				width += Advance(c, digitWidth);

			return width;
		}

		public override void Draw()
		{
			var text = GetText();
			if (!IsCounter(text))
			{
				base.Draw();
				return;
			}

			var font = Game.Renderer.Fonts[Font];
			var size = font.Measure("0");
			var bounds = RenderBounds;
			var position = new Vector2(bounds.Left + Leading(text), bounds.Top + (bounds.Height - size.Y - font.TopOffset) / 2);
			var color = GetColor();
			foreach (var c in text)
			{
				font.DrawTextWithShadow(c == '/' ? "/" : Digits[c - '0'], position, color, Color.Black, 1);
				position.X += Advance(c, size.X);
			}
		}
	}

	public class InterfaceBarWidget : Widget
	{
		const int ReferenceHeight = 161;
		const float HeightShare = 0.21f;

		Sprite leftFixed, leftTile, leftJoin, center, rightJoin, rightTile, rightFixed;
		string loaded;
		float centerLeft, artTop;

		public string Collection { get; set; } = "bar-primitive";
		public float Scale { get; private set; } = 1f;
		public int Top => RaisedBounds.Top;
		internal int NoticeBottom => Top - 4;
		internal int NoticeHeight { get; set; }
		public Rectangle ShelfBounds { get; private set; }
		public Rectangle RaisedBounds { get; private set; }
		public Rectangle SelectionArea { get; private set; }
		public Rectangle CommandArea { get; private set; }
		public Rectangle ControlsArea { get; private set; }
		public Rectangle RadarArea { get; private set; }

		[ObjectCreator.UseCtor]
		public InterfaceBarWidget() { }

		protected InterfaceBarWidget(InterfaceBarWidget other)
			: base(other)
		{
			Collection = other.Collection;
		}

		public override Widget Clone() => new InterfaceBarWidget(this);

		public void Layout()
		{
			if (loaded != Collection)
			{
				leftFixed = ChromeProvider.GetImage(Collection, "left-fixed");
				leftTile = ChromeProvider.GetImage(Collection, "left-tile");
				leftJoin = ChromeProvider.GetImage(Collection, "left-join");
				center = ChromeProvider.GetImage(Collection, "center");
				rightJoin = ChromeProvider.GetImage(Collection, "right-join");
				rightTile = ChromeProvider.GetImage(Collection, "right-tile");
				rightFixed = ChromeProvider.GetImage(Collection, "right-fixed");
				loaded = Collection;
			}

			var b = RenderBounds;
			Scale = Math.Min(Math.Max(1f, b.Height * HeightShare / ReferenceHeight), (float)b.Width / rightFixed.Bounds.Right);
			artTop = b.Bottom - center.Size.Y * Scale;
			// Split the extra width between the two shelves. The native radar is off center.
			centerLeft = b.X + (b.Width - rightFixed.Bounds.Right * Scale) / 2 + center.Bounds.Left * Scale;

			RaisedBounds = Rectangle.FromLTRB(Pixel(centerLeft), Pixel(artTop), Pixel(centerLeft + center.Size.X * Scale), b.Bottom);
			ShelfBounds = Rectangle.FromLTRB(b.Left, FrameY(Region("solid-sides").Top), b.Right, b.Bottom);
			SelectionArea = Area("left-panel");
			RadarArea = Area("hole");
			ControlsArea = Rectangle.Union(Rectangle.Union(Area("allies"), Area("msg")), Area("menu"));

			// Keep the command grid at its native width next to the minimap.
			var panel = Region("right-panel");
			CommandArea = new Rectangle(ArtX(panel.Left), FrameY(panel.Top), Pixel(panel.Width * Scale),
				FrameY(panel.Bottom) - FrameY(panel.Top));
		}

		Rectangle Region(string name) => ChromeProvider.GetImage(Collection, name).Bounds;

		static int Pixel(float value) => (int)MathF.Floor(value + 0.5f);

		// The shared 800 x 161 area frame is bottom-aligned with each race's art.
		int FrameY(int y) => Pixel(RenderBounds.Bottom - (ReferenceHeight - y) * Scale);
		int ArtX(int x) => Pixel(centerLeft + (x - center.Bounds.Left) * Scale);

		public Rectangle Area(string name)
		{
			var region = Region(name);
			var b = RenderBounds;
			var c = center.Bounds;
			var centerRight = centerLeft + c.Width * Scale;
			var barWidth = rightFixed.Bounds.Right;

			int X(int x)
			{
				if (x < c.Left)
					return Pixel(b.Left + (centerLeft - b.Left) * x / c.Left);
				if (x > c.Right)
					return Pixel(b.Right - (b.Right - centerRight) * (barWidth - x) / (barWidth - c.Right));

				return ArtX(x);
			}

			return Rectangle.FromLTRB(X(region.Left), FrameY(region.Top), X(region.Right), FrameY(region.Bottom));
		}

		public override void Draw()
		{
			var b = RenderBounds;
			var leftEnd = b.Left + leftFixed.Size.X * Scale;
			var leftJoinX = centerLeft - leftJoin.Size.X * Scale;
			var rightJoinX = centerLeft + center.Size.X * Scale;
			var rightStart = rightJoinX + rightJoin.Size.X * Scale;
			var rightFixedX = b.Right - rightFixed.Size.X * Scale;

			DrawArt(leftFixed, b.Left);
			DrawTiles(leftTile, leftEnd, leftJoinX);
			DrawArt(leftJoin, leftJoinX);
			DrawArt(center, centerLeft);
			DrawArt(rightJoin, rightJoinX);
			DrawTiles(rightTile, rightStart, rightFixedX);
			DrawArt(rightFixed, rightFixedX);
		}

		void DrawTiles(Sprite tile, float left, float right)
		{
			var width = tile.Size.X * Scale;
			var pairs = Math.Max(0, (int)MathF.Floor((right - left - width) / (2 * width)));
			var count = 2 * pairs + 1;
			var start = right - count * width;

			// Mirror repeats so each join meets the same edge of the source tile.
			// A mirrored pair of partial tiles fills the remainder and keeps both original outer edges.
			var middle = (left + start) / 2;
			DrawClipped(tile, left, left, middle, false);
			DrawClipped(tile, start, middle, start, true);
			for (var i = 0; i < count; i++)
			{
				var mirrored = i % 2 != 0;
				DrawArt(tile, start + (mirrored ? i + 1 : i) * width, mirrored);
			}
		}

		void DrawClipped(Sprite tile, float x, float left, float right, bool mirrored)
		{
			if (Pixel(right) <= Pixel(left))
				return;

			Game.Renderer.EnableScissor(Rectangle.FromLTRB(Pixel(left), Top, Pixel(right), RenderBounds.Bottom));
			DrawArt(tile, x, mirrored);
			Game.Renderer.DisableScissor();
		}

		void DrawArt(Sprite sprite, float x, bool mirrored = false)
		{
			Game.Renderer.RgbaSpriteRenderer.DrawSprite(sprite, new Vector3(x, artTop, 0), new Vector3(mirrored ? -Scale : Scale, Scale, 1));
		}

		public override bool HandleMouseInput(MouseInput mi) => EventBoundsContains(mi.Location);
		public override bool EventBoundsContains(int2 location) => ShelfBounds.Contains(location) ||
			(RaisedBounds.Contains(location) && location.Y >= FrameY(Region("solid-middle").Top));
	}

	// HUD tracks and badges are decorative, including when they sit inside clickable portraits.
	public class HudColorWidget : ColorBlockWidget
	{
		[ObjectCreator.UseCtor]
		public HudColorWidget(ModData modData)
			: base(modData) { }

		HudColorWidget(HudColorWidget other)
			: base(other) { }

		public override HudColorWidget Clone() => new(this);
		public override bool EventBoundsContains(int2 location) => false;
	}
}
