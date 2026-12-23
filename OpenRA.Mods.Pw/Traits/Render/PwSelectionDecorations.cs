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
		[Desc("Number of health and mana segments drawn in the world below spell effects. Zero keeps the HUD bars.")]
		public readonly int WorldBarCells = 0;

		[Desc("Top left of the world bars in pixels relative to the ground anchor.")]
		public readonly int2 WorldBarOffset = int2.Zero;

		public override object Create(ActorInitializer init) => new PwSelectionDecorations(init.Self, this);
	}

	public class PwSelectionDecorations : SelectionDecorations, IRender
	{
		readonly PwSelectionDecorationsInfo settings;
		readonly Interactable interactable;
		readonly BuildingInfo building;

		public PwSelectionDecorations(Actor self, PwSelectionDecorationsInfo info)
			: base(self, info)
		{
			settings = info;
			interactable = self.Trait<Interactable>();
			building = self.Info.TraitInfoOrDefault<BuildingInfo>();
		}

		bool ShowCue(Actor self) => interactable is Selectable && !self.IsDead && self.World.Selection.Contains(self);

		UnitSelectionCue Cue(Actor self, WorldRenderer wr, bool ring)
		{
			var center = self.CenterPosition;
			var height = self.World.Map.DistanceAboveTerrain(center).Length;
			var ground = center - new WVec(0, 0, height);

			// Leave room for weapons beyond a unit's feet. Buildings use the ground footprint,
			// independent of the height of the roof or the current construction frame.
			var width = Math.Max(22, interactable.DecorationBounds(self, wr).Width * 3 / 4 + 2);
			if (building != null)
			{
				width = building.Dimensions.X * wr.TileSize.Width * 10 / 9;
				ground += new WVec(0, (building.Dimensions.Y - 1) * 256, 0);
			}

			return new UnitSelectionCue(ground, width, ring, building != null, self.TraitOrDefault<IHealth>(),
				self.TraitOrDefault<PwMana>(), settings, ring ? -1024 : 0);
		}

		protected override IEnumerable<IRenderable> RenderSelectionBox(Actor self, WorldRenderer wr, Color color) =>
			color != Info.SelectionBoxColor ? base.RenderSelectionBox(self, wr, color) : [];

		protected override IEnumerable<IRenderable> RenderSelectionBars(Actor self, WorldRenderer wr, bool displayHealth, bool displayExtra)
		{
			var selected = ShowCue(self);
			if (building == null && !selected)
				yield break;

			if (selected && settings.WorldBarCells <= 0)
				yield return Cue(self, wr, false);

			// Preserve unselected building health and the engine's progress and cargo indicators.
			foreach (var renderable in base.RenderSelectionBars(self, wr, !selected && displayHealth, displayExtra))
				yield return renderable;
		}

		IEnumerable<IRenderable> IRender.Render(Actor self, WorldRenderer wr)
		{
			if (!Ui.WidgetsVisible || !ShowCue(self) || self.World.FogObscures(self))
				yield break;

			yield return Cue(self, wr, true);
			if (settings.WorldBarCells > 0)
				yield return Cue(self, wr, false);
		}

		IEnumerable<Rectangle> IRender.ScreenBounds(Actor self, WorldRenderer wr)
		{
			yield return interactable.DecorationBounds(self, wr);
		}

		sealed class UnitSelectionCue(WPos pos, int width, bool ring, bool isBuilding, IHealth health, PwMana mana,
			PwSelectionDecorationsInfo settings, int zOffset)
			: IRenderable, IFinalizedRenderable
		{
			const int Segments = 48;
			const int Pitch = 4;
			static readonly Vector2[] Ellipse = CreateEllipse();
			static readonly Color Ring = Color.FromArgb(0, 255, 0);
			static readonly Color Track = Color.FromArgb(24, 28, 24);
			static readonly Color Healthy = Color.FromArgb(0, 125, 0);
			static readonly Color Mana = Color.FromArgb(57, 130, 255);

			public WPos Pos => pos;
			public int ZOffset => zOffset;
			public bool IsDecoration => true;
			public IRenderable WithZOffset(int newOffset) => new UnitSelectionCue(pos, width, ring, isBuilding, health, mana, settings, newOffset);
			public IRenderable OffsetBy(in WVec vec) => new UnitSelectionCue(pos + vec, width, ring, isBuilding, health, mana, settings, zOffset);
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
					points[i] = new Vector2(MathF.Cos(angle) * 0.5f, MathF.Sin(angle) * 0.25f);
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
							center + new Vector3(width * Ellipse[i + 1], 0), 1f, Ring);

					return;
				}

				var cells = settings.WorldBarCells;
				var point = wr.ScreenPxPosition(pos);
				var start = (point + settings.WorldBarOffset).ToVector2();
				if (cells <= 0)
				{
					point = wr.Viewport.WorldToViewPx(point);
					var diameter = width * wr.Viewport.Zoom;
					cells = Math.Max(1, (int)MathF.Round(diameter * 0.85f / Pitch));
					start = new Vector2(point.X - cells * Pitch / 2, point.Y + 3 + (int)(diameter / 4));
				}

				if (health != null && health.MaxHP > 0)
				{
					var color = isBuilding
						? (health.DamageState == DamageState.Critical ? Color.OrangeRed :
							health.DamageState == DamageState.Heavy ? Color.Gold : Healthy)
						: (3L * health.HP > 2L * health.MaxHP ? Healthy :
							3L * health.HP > health.MaxHP ? Color.Yellow : Color.Red);
					DrawTrack(start, cells, health.HP, health.MaxHP, color);
					start.Y += Pitch;
				}

				var manaMax = mana?.Max ?? 0;
				if (manaMax > 0)
					DrawTrack(start, cells, mana.Mana, manaMax, Mana);
			}

			void DrawTrack(Vector2 start, int cells, int value, int max, Color color)
			{
				var renderer = settings.WorldBarCells > 0 ? Game.Renderer.WorldRgbaColorRenderer : Game.Renderer.RgbaColorRenderer;
				renderer.FillRect(new Vector3(start, 0), new Vector3(start + new Vector2(cells * Pitch + 1, Pitch + 1), 0), Color.Black);
				// World bars keep the first column lit at zero mana. HUD bars use whole segments.
				var fill = settings.WorldBarCells > 0
					? 1 + (int)((long)cells * Pitch * Math.Clamp(value, 0, max) / max)
					: Pitch * (int)MathF.Ceiling(cells * Math.Clamp((float)value / max, 0f, 1f));

				for (var i = 0; i < cells; i++, start.X += Pitch)
				{
					var columns = Math.Clamp(fill - i * Pitch, 0, Pitch - 1);
					if (columns < Pitch - 1)
						renderer.FillRect(new Vector3(start + Vector2.One, 0), new Vector3(start + new Vector2(Pitch), 0), Track);
					if (columns > 0)
						renderer.FillRect(new Vector3(start + Vector2.One, 0), new Vector3(start + new Vector2(columns + 1, Pitch), 0), color);
				}
			}
		}
	}
}
