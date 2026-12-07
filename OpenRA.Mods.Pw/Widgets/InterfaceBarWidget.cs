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
using OpenRA.Mods.Common.Widgets;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	public class InterfaceBarWidget : Widget
	{
		static readonly Color Shell = Color.FromArgb(16, 24, 30);
		static readonly Color Well = Color.FromArgb(25, 39, 46);
		static readonly Color RadarWell = Color.FromArgb(8, 16, 22);
		static readonly Color Trim = Color.FromArgb(74, 130, 120);

		Rectangle dock;
		public float Scale { get; private set; } = 1f;
		public int Top { get; private set; }
		public Rectangle SelectionArea { get; private set; }
		public Rectangle CommandArea { get; private set; }
		public Rectangle ControlsArea { get; private set; }
		public Rectangle RadarArea { get; private set; }

		[ObjectCreator.UseCtor]
		public InterfaceBarWidget() { }

		protected InterfaceBarWidget(InterfaceBarWidget other)
			: base(other) { }

		public override Widget Clone() => new InterfaceBarWidget(this);

		public void Layout()
		{
			var b = RenderBounds;
			Scale = Math.Min(Math.Max(1f, b.Height / 760f), Math.Min(b.Width / 800f, b.Height / 280f));
			int Px(int n) => (int)(n * Scale);

			Top = b.Bottom - Px(148);
			var width = Math.Min(b.Width, Px(800));
			dock = new Rectangle(b.Left + (b.Width - width) / 2, Top, width, b.Bottom - Top);
			var left = dock.Left + Px(10);
			var radarLeft = dock.Right - Px(130);
			var commandWidth = Px(328);
			var commandLeft = radarLeft - Px(16) - commandWidth;
			SelectionArea = new Rectangle(left, Top + Px(12), commandLeft - left - Px(12), Px(124));
			CommandArea = new Rectangle(commandLeft, Top + Px(47), commandWidth, Px(88));
			ControlsArea = new Rectangle(commandLeft, Top + Px(12), commandWidth, Px(27));
			RadarArea = new Rectangle(radarLeft, Top + Px(10), Px(118), Px(127));
		}

		public override void Draw()
		{
			Fill(dock, Shell);
			Fill(new Rectangle(dock.Left, Top, dock.Width, Math.Max(1, (int)(2 * Scale))), Trim);

			Fill(SelectionArea, Well);
			Fill(CommandArea, Well);
			Fill(ControlsArea, Well);
			var inset = Math.Max(1, (int)(3 * Scale));
			Fill(new Rectangle(RadarArea.X - inset, RadarArea.Y - inset,
				RadarArea.Width + 2 * inset, RadarArea.Height + 2 * inset), Trim);
			Fill(RadarArea, RadarWell);
		}

		static void Fill(Rectangle rect, Color color)
		{
			Game.Renderer.RgbaColorRenderer.FillRect(new Vector3(rect.Left, rect.Top, 0), new Vector3(rect.Right, rect.Bottom, 0), color);
		}

		public override bool HandleMouseInput(MouseInput mi) => EventBoundsContains(mi.Location);

		public override bool EventBoundsContains(int2 location) => dock.Contains(location);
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
