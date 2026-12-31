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
using System.Numerics;
using OpenRA.Graphics;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Graphics;
using OpenRA.Mods.Common.Orders;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Traits.Render;
using OpenRA.Orders;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Orders
{
	// Placement mode after a build palette button: shows the building under the cursor (top-left cell at the pointer),
	// with its footprint red where
	// it can't go, and sends the chosen worker to build there on a confirming click; the other button cancels
	// (TargetingButtons). A building without a preview shows its footprint's outline instead (white or red).
	// Ported from OpenSYW.
	public class BuildAtCellOrderGenerator : IOrderGenerator
	{
		readonly string worldDefaultCursor = ChromeMetrics.Get<string>("WorldDefaultCursor");
		readonly Actor builder;
		readonly string actorType;
		readonly ActorInfo actorInfo;
		readonly BuildingInfo buildingInfo;
		readonly IPlaceBuildingPreviewGeneratorInfo previewInfo;

		// Made on the first frame drawn, as it needs the world renderer.
		WorldRenderer worldRenderer;
		IPlaceBuildingPreview preview;

		public BuildAtCellOrderGenerator(World world, Actor builder, string actorType)
		{
			this.builder = builder;
			this.actorType = actorType;
			actorInfo = world.Map.Rules.Actors[actorType];
			buildingInfo = actorInfo.TraitInfo<BuildingInfo>();
			previewInfo = actorInfo.TraitInfoOrDefault<IPlaceBuildingPreviewGeneratorInfo>();
		}

		void MakePreview(WorldRenderer wr)
		{
			if (worldRenderer != null)
				return;

			worldRenderer = wr;
			if (previewInfo == null)
				return;

			var owner = builder.Owner;
			var init = new TypeDictionary { new FactionInit(owner.Faction.InternalName), new OwnerInit(owner) };
			foreach (var api in actorInfo.TraitInfos<IActorPreviewInitInfo>())
				foreach (var o in api.ActorPreviewInits(actorInfo, ActorPreviewType.PlaceBuilding))
					init.Add(o);

			preview = previewInfo.CreatePreview(wr, actorInfo, init);
		}

		bool BuilderGone => builder.IsDead || builder.Disposed || !builder.IsInWorld;

		MouseButton IOrderGenerator.ActionButton => TargetingButtons.Confirm;

		IEnumerable<Order> IOrderGenerator.Order(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			if (TargetingButtons.IsCancel(mi))
			{
				world.CancelInputMode();
				yield break;
			}

			if (!TargetingButtons.IsConfirm(mi))
				yield break;

			if (BuilderGone)
			{
				world.CancelInputMode();
				yield break;
			}

			if (!Builder.CanPlace(world, builder, actorInfo, buildingInfo, cell))
			{
				Game.Sound.PlayNotification(world.Map.Rules, world.LocalPlayer, "Sounds", "CannotPlace", null);
				yield break;
			}

			world.CancelInputMode();
			yield return new Order(Builder.OrderID, builder, Target.FromCell(world, cell), false)
			{
				TargetString = actorType,
				SuppressVisualFeedback = true,
			};
		}

		void IOrderGenerator.Tick(World world)
		{
			if (BuilderGone)
				world.CancelInputMode();
			else
				preview?.Tick();
		}

		void IOrderGenerator.SelectionChanged(World world, IEnumerable<Actor> selected) { }

		// Keep the engine's red footprint for invalid sites, including those too close to a berry bush.
		IEnumerable<IRenderable> IOrderGenerator.Render(WorldRenderer wr, World world)
		{
			MakePreview(wr);
			if (BuilderGone || preview == null)
				return [];

			var topLeft = wr.Viewport.ViewToWorld(Viewport.LastMousePos);
			var cellType = Builder.CanPlace(world, builder, actorInfo, buildingInfo, topLeft) ? PlaceBuildingCellType.Valid : PlaceBuildingCellType.Invalid;
			var footprint = buildingInfo.Tiles(topLeft).ToDictionary(t => t, _ => cellType);
			var renderables = preview.Render(wr, topLeft, footprint);
			return cellType == PlaceBuildingCellType.Valid ? TintBase(renderables) : renderables;
		}

		static IEnumerable<IRenderable> TintBase(IEnumerable<IRenderable> renderables)
		{
			foreach (var r in renderables)
			{
				if (r is not SpriteRenderable sprite || PwTeamColorSprites.GetSprite(sprite) is not { } source)
				{
					yield return r;
					continue;
				}

				yield return sprite.WithAlpha(1f);

				// Sample the same alpha mask below the roof. SpriteRenderable rounds each half-height
				// down when centering, so the cropped frame needs its own integer offset.
				var b = source.Bounds;
				var scale = source.TextureScale;
				var height = b.Height - (int)(source.Size.Y / 2) / scale;
				var rows = Math.Clamp((int)MathF.Round(height), 1, b.Height);
				var lower = new Rectangle(b.X, b.Bottom - rows, b.Width, rows);
				var dy = (b.Height - rows) * scale + (int)(rows * scale / 2) - (int)(source.Size.Y / 2);
				var offset = source.Offset + new Vector3(0, dy, 0);
				var mask = new Sprite(source.Sheet, lower, source.ZRamp, offset, source.Channel, BlendMode.Additive, scale);
				// Upscaled edges carry fractional alpha. ReplaceColor makes even a 1/255
				// texel opaque, so boost premultiplied blue on HD sheets instead.
				var tint = scale == 1f ? new Vector3(0.05f, 0.07f, 1f) : new Vector3(0.12f, 0.2f, 7f);
				var modifiers = scale == 1f ? TintModifiers.ReplaceColor : TintModifiers.None;
				yield return new SpriteRenderable(mask, sprite.Pos - sprite.Offset, sprite.Offset, sprite.ZOffset + 1,
					null, 1f, 1f, tint, modifiers, true);
			}
		}

		IEnumerable<IRenderable> IOrderGenerator.RenderAboveShroud(WorldRenderer wr, World world) { yield break; }

		IEnumerable<IRenderable> IOrderGenerator.RenderAnnotations(WorldRenderer wr, World world)
		{
			MakePreview(wr);
			if (BuilderGone)
				yield break;

			var cell = wr.Viewport.ViewToWorld(Viewport.LastMousePos);
			if (preview != null)
			{
				foreach (var r in preview.RenderAnnotations(wr, cell))
					yield return r;

				yield break;
			}

			var tiles = buildingInfo.Tiles(cell).ToList();
			if (tiles.Count == 0)
				yield break;

			var color = Builder.CanPlace(world, builder, actorInfo, buildingInfo, cell) ? Color.White : Color.Red;
			var half = new WVec(512, 512, 0);
			var topLeft = world.Map.CenterOfCell(new CPos(tiles.Min(t => t.X), tiles.Min(t => t.Y))) - half;
			var bottomRight = world.Map.CenterOfCell(new CPos(tiles.Max(t => t.X), tiles.Max(t => t.Y))) + half;
			var corners = new[]
			{
				topLeft, new WPos(bottomRight.X, topLeft.Y, topLeft.Z), bottomRight, new WPos(topLeft.X, bottomRight.Y, topLeft.Z),
			};

			yield return new PolygonAnnotationRenderable(corners, topLeft, 2, color);
		}

		string IOrderGenerator.GetCursor(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			return Builder.CanPlace(world, builder, actorInfo, buildingInfo, cell) ? worldDefaultCursor : "move-blocked";
		}

		bool IOrderGenerator.HandleKeyPress(KeyInput e) { return false; }

		void IOrderGenerator.Deactivate() { }
	}
}
