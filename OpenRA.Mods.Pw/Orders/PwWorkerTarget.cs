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
using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Orders
{
	internal static class PwWorkerTarget
	{
		// CHR +0x370 footprint in pixels. The formation adds a two-pixel gap.
		const int Gap = 2;
		const int Cell = 32, Pixel = 1024 / Cell;
		const byte PixelOffset = 1;

		static int2 Pixels(WPos p) => new(p.X / Pixel, p.Y / Pixel);

		// The original compares the area of the padded footprints with their enclosing rectangle.
		static int2[] Expand(int2 click, int2[] positions, PwWorkerSpacingInfo info)
		{
			var count = positions.Length;
			var width = info.Width.Length / Pixel + Gap;
			var height = info.Height.Length / Pixel + Gap;
			var left = positions.Min(p => p.X) + info.Origin.X;
			var top = positions.Min(p => p.Y) + info.Origin.Y;
			var right = positions.Max(p => p.X) + info.Origin.X + width;
			var bottom = positions.Max(p => p.Y) + info.Origin.Y + height;
			var area = (right - left) * (bottom - top);
			var packed = count * width * height;
			if ((click.X < left || click.X > right || click.Y < top || click.Y > bottom) && packed >= area / 4)
			{
				var center = new int2((left + right) / 2, (top + bottom) / 2);
				return positions.Select(p => click + p - center).ToArray();
			}

			if (count > 3 || packed >= area)
				return null;

			var radius = (int)Math.Round(Math.Sqrt(packed)) / 2;
			var start = click - new int2(radius, radius);
			return positions.Select((_, i) => start + new int2(i % 2 * width, i / 2 * height)).ToArray();
		}

		static bool OnMap(Map map, int2 p) =>
			p.X >= 0 && p.Y >= 0 && p.X < map.MapSize.Width * Cell && p.Y < map.MapSize.Height * Cell &&
			map.Contains(new CPos(p.X / Cell, p.Y / Cell));

		static bool Worker(Actor actor) => actor != null && actor.IsInWorld && !actor.IsDead && !actor.Disposed &&
			actor.TraitOrDefault<PwWorkerSpacing>() != null;

		// CPos packs two signed 12-bit coordinates. Absolute map pixels already overflow on P01.
		// Bound the displacement from a native rank in either direction.
		static bool Fits(int2 offset) => Math.Abs((long)offset.X) <= 4 * Cell && Math.Abs((long)offset.Y) <= 4 * Cell;

		internal static bool TryDecode(Order order, out int2 pixel)
		{
			pixel = default;
			if (order?.OrderString != "Move" || order.Queued || order.IsImmediate || order.ExtraLocation.Layer != PixelOffset ||
				order.ExtraData == 0 || order.GroupedActors != null || order.TargetString != null ||
				order.Target.Type != TargetType.Terrain || !Worker(order.Subject) || order.ExtraData > order.Subject.ActorID)
				return false;

			var delta = new int2(order.ExtraLocation.X, order.ExtraLocation.Y);
			var map = order.Subject.World.Map;
			var center = Pixels(order.Target.CenterPosition);
			var goal = center + delta;
			if (order.Target.CenterPosition.X < 0 || order.Target.CenterPosition.Y < 0 ||
				!Fits(delta) || !OnMap(map, center) || !OnMap(map, goal))
				return false;

			pixel = goal;
			return true;
		}

		internal static void Apply(World world, CPos cell, int2 click, Order[] orders)
		{
			var count = orders.Length - 1;
			var owner = world.LocalPlayer;
			var map = world.Map;

			bool Open(CPos c) => map.Contains(c) &&
				!world.ActorMap.GetActorsAt(c).Any(a => a.OccupiesSpace is Building && a.CanBeViewedByPlayer(owner));

			if (count is < 2 or > 5 || owner == null || world.Selection.Actors.Count != count ||
				orders[0].Subject != owner.PlayerActor || orders[0].ExtraActors == null ||
				!orders[0].ExtraActors.SequenceEqual(orders.Skip(1).Select(o => o.Subject)) ||
				!OnMap(map, click) || new CPos(click.X / Cell, click.Y / Cell) != cell || !Open(cell))
				return;

			var moves = orders.Skip(1).OrderBy(o => o.Subject.ActorID).ToArray();
			if (moves.Select(o => o.Subject).Distinct().Count() != count)
				return;

			for (var i = 0; i < count; i++)
			{
				var move = moves[i];
				var actor = move.Subject;
				if (!Worker(actor) || actor.Info != moves[0].Subject.Info || actor.Owner != owner || !actor.IsIdle || !world.Selection.Actors.Contains(actor) ||
					move.Queued || move.ExtraData != 0 || move.ExtraLocation != CPos.Zero)
					return;

				var mobile = actor.Trait<Mobile>();
				if (mobile.IsTraitDisabled || mobile.IsTraitPaused || mobile.IsImmovable || !mobile.Info.LocomotorInfo.SharesCell)
					return;

				if (!Open(map.CellContaining(move.Target.CenterPosition)))
					return;
			}

			var goals = Expand(click, moves.Select(o => Pixels(o.Subject.CenterPosition)).ToArray(),
				moves[0].Subject.Info.TraitInfo<PwWorkerSpacingInfo>());
			if (goals == null)
				return;

			var offsets = new CPos[count];
			for (var i = 0; i < count; i++)
			{
				var delta = goals[i] - Pixels(moves[i].Target.CenterPosition);
				if (!Fits(delta) || !OnMap(map, goals[i]))
					return;

				var target = new CPos(goals[i].X / Cell, goals[i].Y / Cell);
				var actor = moves[i].Subject;
				var mobile = actor.Trait<Mobile>();
				if (!Open(target) || (!owner.Shroud.IsExplored(target) ? !mobile.Info.LocomotorInfo.MoveIntoShroud :
					!mobile.CanExistInCell(target) || !mobile.CanStayInCell(target) ||
					!mobile.PathFinder.PathExistsForLocomotor(mobile.Locomotor, actor.Location, target)))
					return;

				offsets[i] = new CPos(delta.X, delta.Y, PixelOffset);
			}

			// Preserve the existing cell targets, shared-cell partners and packet order for Mobile.
			for (var i = 0; i < count; i++)
			{
				// Independent selections can arrive on the same network tick.
				moves[i].ExtraData = moves[0].Subject.ActorID;
				moves[i].ExtraLocation = offsets[i];
			}
		}
	}
}
