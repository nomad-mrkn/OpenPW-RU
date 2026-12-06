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
using System.Numerics;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Traits.Render
{
	public class PwSelectionDecorationsInfo : SelectionDecorationsInfo
	{
		public override object Create(ActorInitializer init) => new PwSelectionDecorations(init.Self, this);
	}

	public class PwSelectionDecorations : SelectionDecorations, IRender
	{
		readonly Interactable interactable;
		readonly bool building;

		public PwSelectionDecorations(Actor self, PwSelectionDecorationsInfo info)
			: base(self, info)
		{
			interactable = self.Trait<Interactable>();
			building = self.Info.HasTraitInfo<BuildingInfo>();
		}

		bool ShowUnitCue(Actor self) => !building && interactable is Selectable && !self.IsDead && self.World.Selection.Contains(self);

		UnitSelectionCue Cue(Actor self, WorldRenderer wr, bool ring)
		{
			var center = self.CenterPosition;
			var height = self.World.Map.DistanceAboveTerrain(center).Length;
			var ground = center - new WVec(0, 0, height);
			var width = Math.Max(16, interactable.DecorationBounds(self, wr).Width);
			return new UnitSelectionCue(ground, width, ring, self.TraitOrDefault<IHealth>(), self.TraitOrDefault<PwMana>());
		}

		protected override IEnumerable<IRenderable> RenderSelectionBox(Actor self, WorldRenderer wr, Color color) =>
			building || color != Info.SelectionBoxColor ? base.RenderSelectionBox(self, wr, color) : [];

		protected override IEnumerable<IRenderable> RenderSelectionBars(Actor self, WorldRenderer wr, bool displayHealth, bool displayExtra)
		{
			if (!building && !self.World.Selection.Contains(self))
				yield break;

			if (ShowUnitCue(self))
				yield return Cue(self, wr, false);

			// Keep the building's health and the engine's other progress or cargo indicators.
			foreach (var renderable in base.RenderSelectionBars(self, wr, building && displayHealth, displayExtra))
				yield return renderable;
		}

		IEnumerable<IRenderable> IRender.Render(Actor self, WorldRenderer wr)
		{
			if (Ui.WidgetsVisible && ShowUnitCue(self) && !self.World.FogObscures(self))
				yield return Cue(self, wr, true);
		}

		IEnumerable<Rectangle> IRender.ScreenBounds(Actor self, WorldRenderer wr)
		{
			yield return interactable.DecorationBounds(self, wr);
		}

		sealed class UnitSelectionCue(WPos pos, int width, bool ring, IHealth health, PwMana mana, int zOffset = -1024)
			: IRenderable, IFinalizedRenderable
		{
			const int Segments = 32;
			static readonly Vector2[] Ellipse = CreateEllipse();
			static readonly Color Ring = Color.FromArgb(102, 226, 174);
			static readonly Color Track = Color.FromArgb(14, 27, 33);
			static readonly Color Mana = Color.FromArgb(103, 187, 233);

			public WPos Pos => pos;
			public int ZOffset => zOffset;
			public bool IsDecoration => true;
			public IRenderable WithZOffset(int newOffset) => new UnitSelectionCue(pos, width, ring, health, mana, newOffset);
			public IRenderable OffsetBy(in WVec vec) => new UnitSelectionCue(pos + vec, width, ring, health, mana, zOffset);
			public IRenderable AsDecoration() => this;
			public IFinalizedRenderable PrepareRender(WorldRenderer wr) => this;
			public void RenderDebugGeometry(WorldRenderer wr) { }
			public Rectangle ScreenBounds(WorldRenderer wr) => Rectangle.Empty;

			static Vector2[] CreateEllipse()
			{
				var points = new Vector2[Segments + 1];
				for (var i = 0; i < Segments; i++)
				{
					var angle = MathF.Tau * i / Segments;
					points[i] = new Vector2(MathF.Cos(angle) * 0.5f, MathF.Sin(angle) * 0.19f);
				}

				points[Segments] = points[0];
				return points;
			}

			public void Render(WorldRenderer wr)
			{
				if (ring)
				{
					var center = wr.Screen3DPosition(pos);
					var renderer = Game.Renderer.WorldRgbaColorRenderer;
					for (var i = 0; i < Segments; i++)
						renderer.DrawLine(center + new Vector3(width * Ellipse[i], 0),
							center + new Vector3(width * Ellipse[i + 1], 0), 1.5f, Ring);

					return;
				}

				var point = wr.Viewport.WorldToViewPx(wr.ScreenPxPosition(pos));
				var scaledWidth = Math.Max(10, (int)(width * wr.Viewport.Zoom));
				var start = new Vector2(point.X - scaledWidth / 2, point.Y + 3 + (int)(width * wr.Viewport.Zoom * 0.19f));
				if (health != null && health.MaxHP > 0)
				{
					var color = health.DamageState == DamageState.Critical ? Color.OrangeRed :
						health.DamageState == DamageState.Heavy ? Color.Gold : Ring;
					DrawTrack(start, scaledWidth, health.HP, health.MaxHP, color);
					start.Y += 5;
				}

				var manaMax = mana?.Max ?? 0;
				if (manaMax > 0)
					DrawTrack(start, scaledWidth, mana.Mana, manaMax, Mana);
			}

			static void DrawTrack(Vector2 start, int width, int value, int max, Color color)
			{
				var renderer = Game.Renderer.RgbaColorRenderer;
				renderer.FillRect(new Vector3(start, 0), new Vector3(start + new Vector2(width, 4), 0), Track);
				var fill = (int)((width - 2) * Math.Clamp((float)value / max, 0f, 1f));
				if (fill > 0)
					renderer.FillRect(new Vector3(start + Vector2.One, 0), new Vector3(start + new Vector2(fill + 1, 3), 0), color);
			}
		}
	}
}
