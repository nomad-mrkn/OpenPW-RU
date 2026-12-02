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
using OpenRA.Graphics;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Graphics;
using OpenRA.Mods.Common.Orders;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Orders;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Orders
{
	// Placement mode after a build palette button: shows the building see-through under the cursor (its
	// ActorPreviewPlaceBuildingPreview, centred on the cursor as the engine's placement does), with its footprint red where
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

		// The building's top-left cell: with a preview, the one that puts the building's centre under the cursor.
		CPos TopLeft(CPos cell)
		{
			if (preview == null)
				return cell;

			var viewport = worldRenderer.Viewport;
			return viewport.ViewToWorld(viewport.WorldToViewPx(viewport.ViewToWorldPx(Viewport.LastMousePos) + preview.TopLeftScreenOffset));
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

			var topLeft = TopLeft(cell);
			if (!Builder.CanPlace(world, builder, actorInfo, buildingInfo, topLeft))
				yield break;

			world.CancelInputMode();
			yield return new Order(Builder.OrderID, builder, Target.FromCell(world, topLeft), false)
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

		IEnumerable<IRenderable> IOrderGenerator.Render(WorldRenderer wr, World world) { yield break; }

		// The building see-through; its footprint red over it where it can't be placed (the whole footprint: placement
		// can fail for the footprint as a whole, too close to a berry bush).
		// The overlay pass preserves the preview's draw order.
		IEnumerable<IRenderable> IOrderGenerator.RenderAboveShroud(WorldRenderer wr, World world)
		{
			MakePreview(wr);
			if (BuilderGone || preview == null)
				return [];

			var topLeft = TopLeft(wr.Viewport.ViewToWorld(Viewport.LastMousePos));
			var cellType = Builder.CanPlace(world, builder, actorInfo, buildingInfo, topLeft) ? PlaceBuildingCellType.Valid : PlaceBuildingCellType.Invalid;
			var footprint = buildingInfo.Tiles(topLeft).ToDictionary(t => t, _ => cellType);
			return preview.Render(wr, topLeft, footprint);
		}

		IEnumerable<IRenderable> IOrderGenerator.RenderAnnotations(WorldRenderer wr, World world)
		{
			MakePreview(wr);
			if (BuilderGone)
				yield break;

			var cell = TopLeft(wr.Viewport.ViewToWorld(Viewport.LastMousePos));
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
			return Builder.CanPlace(world, builder, actorInfo, buildingInfo, TopLeft(cell)) ? worldDefaultCursor : "move-blocked";
		}

		bool IOrderGenerator.HandleKeyPress(KeyInput e) { return false; }

		void IOrderGenerator.Deactivate() { }
	}
}
