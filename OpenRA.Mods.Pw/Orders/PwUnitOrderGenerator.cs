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
using OpenRA.Mods.Common.Orders;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Orders
{
	// The default order generator (mod.yaml), with items first: under the mouse, the engine targets the actor with the
	// highest selection priority, and an item isn't selectable, so a building or unit overlapping it always won and the
	// item couldn't be picked up. Here an item that a selected unit can equip (PwItemUser.CanPickUp) is the target
	// whatever else is under the mouse; the other selected units get the order they would for its cell. A group sent to a
	// place gets a spot for each unit (PwGroupMove), except a small worker crew, which keeps the original two-in-a-cell
	// packing (P01, PwWorkerTarget).
	public class PwUnitOrderGenerator : UnitOrderGenerator
	{
		public PwUnitOrderGenerator(World world)
			: base(world) { }

		static Actor ItemAtMouse(World world, int2 worldPixel)
		{
			var users = world.Selection.Actors.Where(a => a.Owner == world.LocalPlayer && !a.Disposed).ToList();
			if (users.Count == 0)
				return null;

			// Two items overlapping: the one whose middle is nearest the mouse.
			return world.ScreenMap.ActorsAtMouse(worldPixel)
				.Where(a => a.Actor.Info.HasTraitInfo<PwItemInfo>() && !world.FogObscures(a.Actor) && users.Any(u => PwItemUser.CanPickUp(u, a.Actor)))
				.MinByOrDefault(a =>
				{
					var r = a.Bounds.BoundingRect;
					return (new int2(r.Left + r.Width / 2, r.Top + r.Height / 2) - worldPixel).LengthSquared;
				}).Actor;
		}

		protected override IEnumerable<Order> OrderInner(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			var item = ItemAtMouse(world, worldPixel);
			if (item != null)
				return TargetOrders(world, cell, mi, Target.FromActor(item));

			// QA29-LIVE-AO: an ordinary world right-click leaves the producer's route alone.
			// Filter before IssueOrder so the APM group and notifications include only actual recipients.
			var contextual = mi.Button == MouseButton.Right && mi.Modifiers == Modifiers.None &&
				world.Selection.Actors.Any(a => a.Info.HasTraitInfo<RallyPointInfo>())
				? TargetOrders(world, cell, mi, TargetForInput(world, cell, worldPixel, mi), allowGroundRally: false)
				: base.OrderInner(world, cell, worldPixel, mi);
			var orders = contextual.Select(o => WithAttackPoint(o, worldPixel)).ToArray();
			if (world.Selection.Actors.Count == 1 && world.Map.Contains(cell) &&
				(world.Selection.Actors.First().Info.TraitInfoOrDefault<PwGroundStrideInfo>() is { PursuitOnly: false } ||
					world.Selection.Actors.First().Info.TraitInfoOrDefault<PwAirStrideInfo>() is { PursuitOnly: false }) && mi.Modifiers == Modifiers.None)
			{
				var position = new WPos(worldPixel.X * 32, worldPixel.Y * 32, 0);
				if (world.Map.CellContaining(position) == cell)
					return orders.Select(o => o?.OrderString == "Move" && !o.Queued && o.Target.Type == TargetType.Terrain &&
						world.Map.CellContaining(o.Target.CenterPosition) == cell ? new Order("Move", o.Subject, Target.FromPos(position), false) : o);
			}

			// P01: a small crew of the same workers keeps the two-in-a-cell packing and pixel targets.
			if (WorkerCrew(cell, orders))
				return GroupMoveOrders(world, cell, worldPixel, mi, orders);

			return PwGroupMove.Spread(world, orders);
		}

		// Keep direct unit orders on their actor. Pack the click as a bounded
		// pixel offset because absolute pixels do not fit CPos on large maps.
		internal static Order WithAttackPoint(Order order, int2 point)
		{
			if (order?.OrderString is not ("Attack" or "ForceAttack") || order.Queued ||
				order.Target.Type != TargetType.Actor || order.ExtraLocation != CPos.Zero)
				return order;

			var center = order.Target.CenterPosition;
			var x = point.X - center.X / 32;
			var y = point.Y - center.Y / 32;
			if (x is >= -64 and <= 64 && y is >= -64 and <= 64)
				order.ExtraLocation = new CPos(x, y, 2);

			return order;
		}

		internal static WPos AttackPoint(Order order)
		{
			var center = order.Target.CenterPosition;
			var offset = order.ExtraLocation;
			if (offset.Layer != 2 || offset.X is < -64 or > 64 || offset.Y is < -64 or > 64)
				return center;

			var point = center + new WVec(offset.X * 32, offset.Y * 32, 0);
			var map = order.Subject.World.Map;
			return map.Contains(map.CellContaining(point)) ? point : center;
		}

		static bool WorkerCrew(CPos cell, Order[] orders)
		{
			if (orders.Length < 3 || orders.Length > 6 || orders[0]?.OrderString != "CreateGroup")
				return false;

			for (var i = 1; i < orders.Length; i++)
				if (orders[i]?.OrderString != "Move" || orders[i].Target.Type != TargetType.Terrain ||
					orders[i].Subject.TraitOrDefault<Mobile>() == null ||
					!orders[i].Subject.Info.HasTraitInfo<PwWorkerSpacingInfo>() ||
					orders[i].Subject.Info != orders[1].Subject.Info)
					return false;

			return true;
		}

		static Order[] GroupMoveOrders(World world, CPos cell, int2 worldPixel, MouseInput mi, Order[] orders)
		{
			// A mixed selection can produce gather, attack or transport orders. Keep it intact.
			if (orders.Length < 3 || orders[0]?.OrderString != "CreateGroup")
				return orders;

			for (var i = 1; i < orders.Length; i++)
				if (orders[i]?.OrderString != "Move" || orders[i].Target.Type != TargetType.Terrain ||
					world.Map.CellContaining(orders[i].Target.CenterPosition) != cell || orders[i].Subject.TraitOrDefault<Mobile>() == null)
					return orders;

			// The P01 workers receive two adjacent rows, with two targets in one cell.
			// Assign compact ranks by actor id without reordering the command packet.
			var count = orders.Length - 1;
			var workerTarget = count <= 5 && mi.Modifiers == Modifiers.None &&
				orders.Skip(1).All(o => !o.Queued && !o.IsImmediate && o.GroupedActors == null && o.ExtraActors == null &&
					o.ExtraLocation == CPos.Zero && o.ExtraData == 0 && o.TargetString == null &&
					o.Subject.Info == orders[1].Subject.Info && o.Subject.Info.HasTraitInfo<PwWorkerSpacingInfo>()) &&
				TargetForInput(world, cell, worldPixel, mi).Type == TargetType.Terrain;

			var width = (int)Math.Ceiling(Math.Sqrt(count));
			var height = (count + width - 1) / width;
			var capacity = orders.Skip(1).All(o => o.Subject.Trait<Mobile>().Info.LocomotorInfo.SharesCell) ? 2 : 1;
			var reserved = new Dictionary<CPos, int>();
			var workers = new Dictionary<CPos, Order>();
			var rank = 0;
			foreach (var i in Enumerable.Range(1, count).OrderBy(i => orders[i].Subject.ActorID))
			{
				var order = orders[i];
				var actor = order.Subject;
				var mobile = actor.Trait<Mobile>();
				var row = rank / width;
				var rowLength = Math.Min(width, count - row * width);
				var column = rank % width / capacity;
				var columns = (rowLength + capacity - 1) / capacity;
				var preferred = cell + new CVec(column - columns / 2, row - height / 2);
				rank++;

				// Let movement resolve other actors. Hidden occupants must not affect orders.
				bool Available(CPos c)
				{
					if (!world.Map.Contains(c) || reserved.GetValueOrDefault(c) >= capacity)
						return false;

					if (!actor.Owner.Shroud.IsExplored(c))
						return mobile.Info.LocomotorInfo.MoveIntoShroud;

					return mobile.CanStayInCell(c) && mobile.PathFinder.PathExistsForLocomotor(mobile.Locomotor, actor.Location, c);
				}

				if (!Available(preferred))
				{
					var radius = Math.Min(width, world.Map.Grid.MaximumTileSearchRange);
					preferred = world.Map.FindTilesInCircle(cell, radius).FirstOrDefault(Available, cell);
					if (!Available(preferred))
						continue;
				}

				reserved[preferred] = reserved.GetValueOrDefault(preferred) + 1;
				if (preferred != cell)
					orders[i] = new Order("Move", actor, Target.FromCell(world, preferred), order.Queued);

				if (capacity != 2 || actor.TraitOrDefault<PwWorkerSpacing>() == null)
					continue;

				if (workers.TryGetValue(preferred, out var first))
				{
					first.ExtraActors = [actor];
					orders[i].ExtraActors = [first.Subject];
				}
				else
				{
					var target = Target.FromCell(world, preferred, SubCell.First);
					workers.Add(preferred, orders[i] = new Order("Move", actor, target, order.Queued));
				}
			}

			if (workerTarget)
				PwWorkerTarget.Apply(world, cell, worldPixel, orders);

			return orders;
		}

		internal IEnumerable<Order> MinimapOrders(World world, CPos cell, MouseInput mi) =>
			TargetOrders(world, cell, mi, Target.FromCell(world, cell));

		internal string MinimapCursor(World world, CPos cell, MouseInput mi)
		{
			var target = Target.FromCell(world, cell);
			return world.Selection.Actors.Select(a => OrderForUnit(a, target, cell, mi))
				.Where(o => o?.Cursor != null).MaxByOrDefault(o => o.Order.OrderPriority)?.Cursor;
		}

		IEnumerable<Order> TargetOrders(World world, CPos cell, MouseInput mi, Target target, bool allowGroundRally = true)
		{
			var orders = world.Selection.Actors
				.Select(a => OrderForUnit(a, target, cell, mi))
				.Where(o => o != null && (allowGroundRally || target.Type != TargetType.Terrain || o.Order.OrderID != "SetRallyPoint"))
				.ToList();

			var actorsInvolved = orders.Select(o => o.Actor).Distinct().ToArray();
			if (actorsInvolved.Length == 0)
				yield break;

			// As the base class: the player's actions-per-minute count reads this.
			yield return new Order("CreateGroup", actorsInvolved[0].Owner.PlayerActor, false, actorsInvolved);

			foreach (var o in orders)
			{
				var order = o.Trait.IssueOrder(o.Actor, o.Order, o.Target, mi.Modifiers.HasModifier(Modifiers.Shift));
				if (order != null)
					yield return order;
			}
		}

		public override string GetCursor(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			var item = ItemAtMouse(world, worldPixel);
			if (item == null)
			{
				var cursor = base.GetCursor(world, cell, worldPixel, mi);
				if (cursor is not ("select" or "move" or "move-blocked") ||
					!world.Selection.Actors.Any(a => a.Owner == world.LocalPlayer && a.Info.HasTraitInfo<BuilderInfo>()))
					return cursor;

				// Stock shows the shovel even when another worker already owns the site.
				// Keep the single-builder check in CanResume for actual orders.
				var site = TargetForInput(world, cell, worldPixel, mi);
				if (site.Type == TargetType.Actor && site.Actor.Owner == world.LocalPlayer &&
					site.Actor.TraitOrDefault<UnderConstruction>() is { IsComplete: false } &&
					world.Selection.Actors.Any(a => a.Owner == world.LocalPlayer && a.TraitOrDefault<Builder>()?.CanBuild(site.Actor.Info.Name) == true))
					return "repair";

				return cursor;
			}

			var target = Target.FromActor(item);
			return world.Selection.Actors
				.Select(a => OrderForUnit(a, target, cell, mi))
				.Where(o => o != null && o.Cursor != null)
				.MaxByOrDefault(o => o.Order.OrderPriority)?.Cursor ?? base.GetCursor(world, cell, worldPixel, mi);
		}

		// Classic mouse: a left click over such an item orders the pick-up instead of selecting what lies under it.
		public override bool InputOverridesSelection(World world, int2 xy, MouseInput mi)
		{
			return ItemAtMouse(world, xy) != null || base.InputOverridesSelection(world, xy, mi);
		}
	}
}
