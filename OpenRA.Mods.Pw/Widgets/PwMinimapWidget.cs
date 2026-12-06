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
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Orders;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	// A child ticks after the stock radar has prepared its sheet. The stock widget still draws
	// the aperture, opening animation, shroud, viewport outline and pings.
	public sealed class PwMinimapWidget : Widget
	{
		const BindingFlags RadarFields = BindingFlags.NonPublic | BindingFlags.Instance;
		static readonly FieldInfo MapRectField = typeof(RadarWidget).GetField("mapRect", RadarFields);
		static readonly FieldInfo ScaleField = typeof(RadarWidget).GetField("previewScale", RadarFields);
		static readonly FieldInfo OpenField = typeof(RadarWidget).GetField("hasRadar", RadarFields);
		static readonly FieldInfo SheetField = typeof(RadarWidget).GetField("radarSheet", RadarFields);
		static readonly FieldInfo DataField = typeof(RadarWidget).GetField("radarData", RadarFields);
		static readonly FieldInfo PlayerField = typeof(RadarWidget).GetField("currentPlayer", RadarFields);

		// The authored campaign colors identify the slots of the retained P01 radar ink table.
		static readonly Dictionary<Color, (ushort Mobile, ushort Building)> CampaignInk = new()
		{
			{ Color.FromArgb(0xffe02020), (0xf585, 0xfca1) },
			{ Color.FromArgb(0xff2050e0), (0x6b5d, 0x31b8) },
			{ Color.FromArgb(0xff20c020), (0xea85, 0xe9c4) },
			{ Color.FromArgb(0xffe0c020), (0xa296, 0x8173) },
			{ Color.FromArgb(0xff20c0c0), (0x9a23, 0x7961) },
			{ Color.FromArgb(0xffc020c0), (0xe6e3, 0xd5e2) },
			{ Color.FromArgb(0xffe08020), (0xedf4, 0xccb0) },
			{ Color.FromArgb(0xffa0a0a0), (0x35f2, 0x1d2e) },
		};

		readonly World world;
		readonly WorldRenderer worldRenderer;
		readonly Map map;
		readonly IRadarTerrainLayer[] terrainLayers;
		readonly List<(CPos Cell, Color Color)> signature = [];
		readonly List<(MPos Cell, uint Ink)> mobiles = [];
		readonly CellLayer<uint> buildings;
		readonly bool campaign;
		RadarWidget radar;
		Player viewer;
		Png terrainPreview;
		Rectangle terrainBounds;
		MouseButton pressedButton;
		IOrderGenerator pressedGenerator;

		[ObjectCreator.UseCtor]
		public PwMinimapWidget(World world, WorldRenderer worldRenderer)
		{
			this.world = world;
			this.worldRenderer = worldRenderer;
			map = world.Map;
			terrainLayers = world.WorldActor.TraitsImplementing<IRadarTerrainLayer>().ToArray();
			buildings = new CellLayer<uint>(map);
			campaign = map.Categories.Contains("Campaign");
		}

		public override void Initialize(WidgetArgs args)
		{
			base.Initialize(args);
			radar = (RadarWidget)Parent;
			terrainBounds = map.Bounds;

			// Converted maps already carry a one-pixel-per-cell composed terrain preview.
			if (terrainLayers.Length == 0 && map.Package.Contains("terrain.bin") && map.Package.Contains("map.png"))
			{
				using var stream = map.Package.GetStream("map.png");
				var png = new Png(stream);
				if (png.Width == terrainBounds.Width && png.Height == terrainBounds.Height
					&& png.Type is SpriteFrameType.Rgb24 or SpriteFrameType.Rgba32)
					terrainPreview = png;
			}
		}

		public override Rectangle EventBounds => (Rectangle)MapRectField.GetValue(radar);

		public override void Tick()
		{
			if (!radar.IsEnabled())
				return;

			var player = (Player)PlayerField.GetValue(radar);
			if (player != viewer)
			{
				viewer = player;
				buildings.Clear();
			}

			var shroud = viewer?.Shroud;
			var cachedTerrain = viewer?.PlayerActor.TraitOrDefault<PlayerRadarTerrain>();
			var pixels = MemoryMarshal.Cast<byte, uint>(((byte[])DataField.GetValue(radar)).AsSpan());
			var stride = ((Sheet)SheetField.GetValue(radar)).Size.Width;
			var layer = pixels[(stride * map.MapSize.Height)..];

			// Replace the stock actor layer with an opaque composite so RGB565 fog dims both
			// terrain and remembered footprints in their native channels. Shroud stays on top.
			for (var y = map.Bounds.Top; y < map.Bounds.Bottom; y++)
			{
				for (var x = map.Bounds.Left; x < map.Bounds.Right; x++)
				{
					var uv = new MPos(x, y);
					var pixel = y * stride + x;
					if (shroud != null && !shroud.IsExplored(uv))
					{
						layer[pixel] = Color.Black.ToArgb();
						buildings[uv] = 0;
						continue;
					}

					var terrain = TerrainInk(uv, cachedTerrain);
					if (shroud == null || shroud.IsVisible(uv))
					{
						buildings[uv] = 0;
						layer[pixel] = terrain;
					}
					else
					{
						var building = buildings[uv];
						layer[pixel] = Dim(building == 0 ? terrain : building);
					}
				}
			}

			mobiles.Clear();
			foreach (var pair in world.ActorsWithTrait<IRadarSignature>())
			{
				var actor = pair.Actor;
				if (!actor.IsInWorld || world.FogObscures(actor))
					continue;

				signature.Clear();
				pair.Trait.PopulateRadarSignatureCells(actor, signature);
				if (signature.Count == 0)
					continue;

				var building = actor.Info.HasTraitInfo<BuildingInfo>();
				if (actor.Info.HasTraitInfo<MobileInfo>() || actor.Info.HasTraitInfo<AircraftInfo>())
				{
					var center = map.CellContaining(actor.CenterPosition).ToMPos(map);
					if (Visible(center))
						mobiles.Add((center, PlayerInk(actor.Owner, signature[0].Color, false)));
					continue;
				}

				var berry = actor.Info.HasTraitInfo<BerryBushInfo>();
				foreach (var (cell, color) in signature)
				{
					var uv = cell.ToMPos(map);
					if (!Visible(uv))
						continue;

					var ink = berry ? Expand565(0x149f) : building ? PlayerInk(actor.Owner, color, true) : color.ToArgb();
					layer[uv.V * stride + uv.U] = ink;
					if (building)
						buildings[uv] = ink;
				}
			}

			foreach (var (cell, ink) in mobiles)
				for (var y = cell.V; y <= cell.V + 1; y++)
					for (var x = cell.U; x <= cell.U + 1; x++)
						if (map.Bounds.Contains(x, y) && (shroud == null || shroud.IsExplored(new MPos(x, y))))
							layer[y * stride + x] = ink;

			bool Visible(MPos uv) => map.Bounds.Contains(uv.U, uv.V)
				&& (shroud == null || (shroud.IsExplored(uv) && shroud.IsVisible(uv)));
		}

		uint TerrainInk(MPos uv, PlayerRadarTerrain cached)
		{
			if (terrainPreview != null && terrainBounds.Contains(uv.U, uv.V))
			{
				var offset = ((uv.V - terrainBounds.Top) * terrainBounds.Width + uv.U - terrainBounds.Left) * terrainPreview.PixelStride;
				var data = terrainPreview.Data;
				return Color.FromArgb(data[offset], data[offset + 1], data[offset + 2]).ToArgb();
			}

			return cached != null && cached.IsInitialized ? cached[uv].Left : PlayerRadarTerrain.GetColor(map, terrainLayers, uv).Left;
		}

		uint PlayerInk(Player owner, Color engineColor, bool building)
		{
			if (owner == viewer && !owner.Spectating)
				return Expand565(building ? 0x05e2u : 0x07c2u);

			if (owner.NonCombatant)
				return Expand565(building ? 0x6b6du : 0x8430u);

			if (campaign && CampaignInk.TryGetValue(owner.PlayerReference.Color, out var ink))
				return Expand565(building ? ink.Building : ink.Mobile);

			return engineColor.ToArgb();
		}

		static uint Dim(uint argb)
		{
			var rgb565 = ((argb >> 8) & 0xf800) | ((argb >> 5) & 0x07e0) | ((argb >> 3) & 0x001f);
			return Expand565((rgb565 & 0xf7de) >> 1);
		}

		static uint Expand565(uint word)
		{
			var r = (word >> 11) & 31;
			var g = (word >> 5) & 63;
			var b = word & 31;
			return 0xff000000 | ((r << 3 | r >> 2) << 16) | ((g << 2 | g >> 4) << 8) | (b << 3 | b >> 2);
		}

		CPos TargetCell(int2 pixel)
		{
			var offset = pixel - EventBounds.Location;
			var scale = (float)ScaleField.GetValue(radar);
			return new MPos(map.Bounds.Left + (int)(offset.X / scale), map.Bounds.Top + (int)(offset.Y / scale)).ToCPos(map);
		}

		public override string GetCursor(int2 pos)
		{
			if (!(bool)OpenField.GetValue(radar) || world.OrderGenerator is not PwUnitOrderGenerator { ActionButton: MouseButton.Right } generator)
				return null;

			var cell = TargetCell(pos);
			var mi = new MouseInput { Button = MouseButton.Right, Modifiers = Game.GetModifierKeys() };
			var cursor = generator.MinimapCursor(world, cell, mi) ?? ChromeMetrics.Get<string>("WorldDefaultCursor");
			return Game.ModData.Cursors.ContainsKey(cursor + "-minimap") ? cursor + "-minimap" : cursor;
		}

		public override bool HandleMouseInput(MouseInput mi)
		{
			var generator = world.OrderGenerator;
			var inside = EventBounds.Contains(mi.Location);
			var enabled = (bool)OpenField.GetValue(radar);

			if (HasMouseFocus && mi.Event == MouseInputEvent.Up && mi.Button == pressedButton)
			{
				var sameMode = generator == pressedGenerator;
				YieldMouseFocus(mi);
				if (inside && enabled && sameMode && (generator is PwAttackMoveOrderGenerator || mi.Button == MouseButton.Right))
					IssueOrders(TargetCell(mi.Location), mi);

				return true;
			}

			if (!inside || !enabled || world.LocalPlayer == null || world.LocalPlayer.Spectating
				|| generator is not (PwUnitOrderGenerator { ActionButton: MouseButton.Right } or PwAttackMoveOrderGenerator))
				return false;

			if (mi.Event == MouseInputEvent.Down && mi.Button is MouseButton.Left or MouseButton.Right && TakeMouseFocus(mi))
			{
				pressedButton = mi.Button;
				pressedGenerator = generator;
				if (generator is PwUnitOrderGenerator && mi.Button == MouseButton.Left)
					worldRenderer.Viewport.Center(map.CenterOfCell(TargetCell(mi.Location)));
				return true;
			}

			if (mi.Event == MouseInputEvent.Move && HasMouseFocus && pressedButton == MouseButton.Left
				&& generator is PwUnitOrderGenerator && generator == pressedGenerator)
				worldRenderer.Viewport.Center(map.CenterOfCell(TargetCell(mi.Location)));

			return mi.Button is MouseButton.Left or MouseButton.Right;
		}

		void IssueOrders(CPos cell, MouseInput mi)
		{
			var generator = world.OrderGenerator;
			var orders = (generator is PwUnitOrderGenerator units ? units.MinimapOrders(world, cell, mi)
				: generator.Order(world, cell, worldRenderer.ScreenPxPosition(map.CenterOfCell(cell)), mi)).ToArray();
			orders.PlayVoiceForOrders();

			var flashed = false;
			foreach (var order in orders)
			{
				if (order == null)
					continue;

				if (!flashed && !order.SuppressVisualFeedback)
				{
					var target = order.VisualFeedbackTarget.Type == TargetType.Invalid ? order.Target : order.VisualFeedbackTarget;
					foreach (var notify in world.WorldActor.TraitsImplementing<INotifyOrderIssued>())
						flashed = notify.OrderIssued(world, order.OrderString, target);
				}

				world.IssueOrder(order);
			}
		}
	}
}
