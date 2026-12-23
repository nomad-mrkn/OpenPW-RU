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

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits.Render
{
	[Desc("Boxed marker at the unit's feet while holding or hunting, including at extended zoom levels.")]
	public class PwWithTextDecorationInfo : WithTextDecorationInfo
	{
		public override object Create(ActorInitializer init) { return new PwWithTextDecoration(init.Self, this); }
	}

	public class PwWithTextDecoration : WithTextDecoration, IRenderAnnotations
	{
		readonly string marker;
		ISelectionDecorations container;

		public PwWithTextDecoration(Actor self, PwWithTextDecorationInfo info)
			: base(self, info)
		{
			marker = FluentProvider.GetMessage(info.Text);
		}

		protected override bool ShouldRender(Actor self) =>
			(PwHold.IsHolding(self) || self.TraitOrDefault<PwHunter>() is { Hunting: true, IsTraitDisabled: false })
			&& base.ShouldRender(self);

		protected override IEnumerable<IRenderable> RenderDecoration(Actor self, WorldRenderer wr, int2 screenPos)
		{
			var center = self.CenterPosition;
			var ground = center - new WVec(0, 0, self.World.Map.DistanceAboveTerrain(center).Length);
			var grouped = self.World.ControlGroups.GetControlGroupForActor(self).HasValue;
			yield return new FootMarker(ground, Game.Renderer.Fonts[Info.Font], marker, Info.Color, grouped);
		}

		internal sealed class FootMarker(WPos pos, SpriteFont font, string text, Color color, bool left = false, int zOffset = 0)
			: IRenderable, IFinalizedRenderable
		{
			public WPos Pos => pos;
			public int ZOffset => zOffset;
			public bool IsDecoration => true;
			public IRenderable WithZOffset(int newOffset) => new FootMarker(pos, font, text, color, left, newOffset);
			public IRenderable OffsetBy(in WVec vec) => new FootMarker(pos + vec, font, text, color, left, zOffset);
			public IRenderable AsDecoration() => this;
			public IFinalizedRenderable PrepareRender(WorldRenderer wr) => this;
			public void RenderDebugGeometry(WorldRenderer wr) { }
			public Rectangle ScreenBounds(WorldRenderer wr) => Rectangle.Empty;

			public void Render(WorldRenderer wr)
			{
				var point = wr.Viewport.WorldToViewPx(wr.ScreenPxPosition(pos));
				var size = font.Measure(text);
				var offset = (int)(12 * wr.Viewport.Zoom);
				var start = new Vector3(point.X + (left ? -offset - size.X - 4 : offset), point.Y - size.Y, 0);
				var end = start + new Vector3(size.X + 4, size.Y + 2, 0);
				var renderer = Game.Renderer.RgbaColorRenderer;
				renderer.FillRect(start, end, Color.Black);
				renderer.DrawRect(start, end, 1, color);
				font.DrawText(text, new Vector2(start.X + 2, start.Y), color);
			}
		}

		// Only where the engine leaves it out (zoomed out past the normal minimum), so it is never drawn twice.
		IEnumerable<IRenderable> IRenderAnnotations.RenderAnnotations(Actor self, WorldRenderer wr)
		{
			if (wr.Viewport.Zoom >= wr.Viewport.MinZoom || self.World.FogObscures(self))
				return Enumerable.Empty<IRenderable>();

			if (Info.RequiresSelection && !self.World.Selection.Contains(self))
				return Enumerable.Empty<IRenderable>();

			container ??= self.TraitOrDefault<ISelectionDecorations>();
			return container == null ? Enumerable.Empty<IRenderable>() : ((IDecoration)this).RenderDecoration(self, wr, container);
		}

		bool IRenderAnnotations.SpatiallyPartitionable => true;
	}
}
