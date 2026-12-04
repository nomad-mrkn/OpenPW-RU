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

using System.Numerics;
using System.Reflection;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	// Draws exposure dots, completion pulses (PwCompletionIndicators) and attack markers (PwAttackAnnouncement) over the sibling radar using its map rectangle and scale.
	public class ExposureRadarWidget : Widget
	{
		static readonly FieldInfo RadarMapRect = typeof(RadarWidget).GetField("mapRect", BindingFlags.NonPublic | BindingFlags.Instance);
		static readonly FieldInfo RadarScale = typeof(RadarWidget).GetField("previewScale", BindingFlags.NonPublic | BindingFlags.Instance);
		static readonly FieldInfo RadarOpen = typeof(RadarWidget).GetField("hasRadar", BindingFlags.NonPublic | BindingFlags.Instance);

		public string Radar = "RADAR";

		readonly World world;
		readonly PwExposure exposure;
		RadarWidget radar;
		InterfaceBarWidget bar;

		[ObjectCreator.UseCtor]
		public ExposureRadarWidget(World world)
		{
			this.world = world;
			exposure = world.WorldActor.TraitOrDefault<PwExposure>();
		}

		public override void Initialize(WidgetArgs args)
		{
			base.Initialize(args);
			radar = Parent.Get<RadarWidget>(Radar);
			bar = Parent.GetOrNull<InterfaceBarWidget>("INTERFACE_BAR");
		}

		public override void Draw()
		{
			if (RadarMapRect == null || RadarScale == null)
				return;

			var mapRect = (Rectangle)RadarMapRect.GetValue(radar);
			var scale = (float)RadarScale.GetValue(radar);
			if (exposure != null && exposure.Enabled)
				DrawExposure(mapRect, scale);

			DrawCompletionIndicators(mapRect, scale);
			DrawAttackMarkers(mapRect, scale);
		}

		void DrawExposure(Rectangle mapRect, float scale)
		{
			var bounds = world.Map.Bounds;
			var size = System.Math.Max(2f, scale + 1);
			var r = Game.Renderer.RgbaColorRenderer;
			foreach (var a in exposure.Marked(world.RenderPlayer))
			{
				var uv = a.Location.ToMPos(world.Map);
				var x = mapRect.X + scale * (uv.U - bounds.Left + 0.5f) - size / 2;
				var y = mapRect.Y + scale * (uv.V - bounds.Top + 0.5f) - size / 2;
				r.FillRect(new Vector3(x, y, 0), new Vector3(x + size, y + size, 0), exposure.Info.MarkerColor);
			}
		}

		// Match RadarWidget's rectangular map projection so the pulse is centered on the event cell.
		internal static int2 ProjectCell(MPos cell, Rectangle bounds, Rectangle mapRect, float scale) =>
			new(mapRect.X + (int)(scale * (cell.U - bounds.Left)), mapRect.Y + (int)(scale * (cell.V - bounds.Top)));

		void DrawCompletionIndicators(Rectangle mapRect, float mapScale)
		{
			var viewer = world.RenderPlayer;
			if (!PwCompletionIndicators.CanShow(world.LocalPlayer, viewer))
				return;

			var indicator = viewer.PlayerActor.TraitOrDefault<PwCompletionIndicators>();
			if (indicator == null || indicator.Cues.Count == 0)
				return;

			if (radar.IsVisible() && RadarOpen?.GetValue(radar) is true)
			{
				var r = Game.Renderer.RgbaColorRenderer;
				var pixel = bar?.Scale ?? 1f;
				foreach (var cue in indicator.Cues)
				{
					var radius = cue.PulseRadiusAt(world.WorldTick - cue.StartTick) * pixel;
					if (radius <= 0)
						continue;

					var cell = world.Map.CellContaining(cue.Position).ToMPos(world.Map);
					var center = ProjectCell(cell, world.Map.Bounds, mapRect, mapScale).ToVector3();
					var corner = new Vector3(radius, radius, 0);
					r.DrawRect(center - corner, center + corner, pixel, cue.PulseColor);
				}
			}
			if (bar == null)
				return;

			var font = Game.Renderer.Fonts["Bold"];
			var bounds = bar.RenderBounds;
			float bottom = bar.Top - 4;
			for (var i = indicator.Cues.Count - 1; i >= 0; i--)
			{
				var cue = indicator.Cues[i];
				if (!PwCompletionIndicators.NoticeVisibleAt(world.WorldTick - cue.StartTick))
					break;

				if (cue.Type == PwCompletionIndicators.Kind.Training)
					continue;

				var text = cue.NoticeText();
				var size = font.Measure(text);
				var top = bottom - size.Y;
				if (top < bounds.Top)
					break;

				var left = bounds.X + (bounds.Width - size.X) / 2f;
				font.DrawTextWithContrast(text, new Vector2(left, top), Color.White, Color.Black, 2);
				bottom = top - 2;
			}
		}

		void DrawAttackMarkers(Rectangle mapRect, float mapScale)
		{
			var viewer = world.RenderPlayer;
			if (!PwCompletionIndicators.CanShow(world.LocalPlayer, viewer) || !radar.IsVisible() || RadarOpen?.GetValue(radar) is not true)
				return;

			var alert = viewer.PlayerActor.TraitOrDefault<PwAttackAnnouncement>();
			if (alert == null)
				return;

			var r = Game.Renderer.RgbaColorRenderer;
			var pixel = bar?.Scale ?? 1f;
			foreach (var marker in alert.Markers)
			{
				var frame = PwAttackAnnouncement.FrameAt(world.WorldTick - marker.StartTick);
				if (frame < 0)
					continue;

				var cell = world.Map.CellContaining(marker.Position).ToMPos(world.Map);
				var center = ProjectCell(cell, world.Map.Bounds, mapRect, mapScale).ToVector3();
				for (var ring = 0; ring < PwAttackAnnouncement.RingCount(frame); ring++)
				{
					var radius = PwAttackAnnouncement.Radius(frame, ring) * pixel;
					var corner = new Vector3(radius, radius, 0);
					r.DrawRect(center - corner, center + corner, pixel, PwAttackAnnouncement.RingColor(ring));
				}
			}
		}

		public override bool HandleMouseInput(MouseInput mi) { return false; }
	}
}
