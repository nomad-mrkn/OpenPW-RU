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
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Orders
{
	// A group sent to one place: each unit gets a cell of its own around it, instead of all of them the same one. With
	// the same cell for all, the first units stop there and the engine lets the others stop where they are blocked
	// behind them, up to 8 cells away: the group ends as a long tail. PwMoveFinish takes the units blocked on the way
	// the rest of theirs.
	public static class PwGroupMove
	{
		// In the ExtraData of a Move order to a spot of the unit's own.
		public const uint OwnSpot = 1;

		// How far from the place, in cells, spots are looked for.
		const int MaxRadius = 12;

		// The orders with the Move ones (two or more, to the same cell) changed to a spot for each unit. Others stay as
		// they are, as do those of units left without a spot.
		public static Order[] Spread(World world, IEnumerable<Order> given)
		{
			var orders = given.ToArray();
			var moves = Enumerable.Range(0, orders.Length)
				.Where(i => orders[i]?.OrderString == "Move" && orders[i].Target.Type == TargetType.Terrain
					&& orders[i].Subject.TraitOrDefault<Mobile>() != null)
				.ToArray();

			if (moves.Length < 2)
				return orders;

			var target = world.Map.CellContaining(orders[moves[0]].Target.CenterPosition);
			if (moves.Any(i => world.Map.CellContaining(orders[i].Target.CenterPosition) != target))
				return orders;

			var units = moves.Select(i => orders[i].Subject).ToHashSet();
			var spots = Spots(world, target, units);

			// The units keep their places relative to each other, so that they don't cross on the way: the rows of spots
			// from north to south get the units from north to south, each row from west to east.
			var waiting = new Queue<int>(moves
				.OrderBy(i => orders[i].Subject.CenterPosition.Y).ThenBy(i => orders[i].Subject.CenterPosition.X).ThenBy(i => orders[i].Subject.ActorID));

			foreach (var row in spots.GroupBy(c => c.Y).OrderBy(g => g.Key))
			{
				var cells = row.OrderBy(c => c.X).ToArray();
				var rank = Enumerable.Range(0, cells.Length).Select(_ => waiting.Dequeue())
					.OrderBy(i => orders[i].Subject.CenterPosition.X).ThenBy(i => orders[i].Subject.ActorID).ToArray();

				for (var j = 0; j < cells.Length; j++)
				{
					// The mark on the ground stays where the player clicked.
					var o = orders[rank[j]];
					orders[rank[j]] = new Order("Move", o.Subject, Target.FromCell(world, cells[j]), o.Target, o.Queued) { ExtraData = OwnSpot };
				}
			}

			return orders;
		}

		// As many cells as units (fewer when there is no room), the nearest to the place that can be walked to from it
		// step by step: a cell across a cliff or a wall, near as it looks, is left out.
		static List<CPos> Spots(World world, CPos target, HashSet<Actor> units)
		{
			// One unit of each way of moving speaks for the rest.
			var movers = units.Select(a => a.Trait<Mobile>()).GroupBy(m => m.Locomotor).Select(g => g.First()).ToArray();
			var player = units.First().Owner;

			bool Passable(CPos c)
			{
				if (!world.Map.Contains(c) || movers.Any(m => !m.CanStayInCell(c)))
					return false;

				// Under the fog only the terrain counts, so that the orders don't give away what stands there.
				return !player.Shroud.IsVisible(c) || movers.All(m => m.CanEnterCell(c, null, BlockedByActor.Immovable));
			}

			// Not where another unit already stands idle.
			bool Free(CPos c) => !player.Shroud.IsVisible(c)
				|| world.ActorMap.GetActorsAt(c).All(a => units.Contains(a) || !a.IsIdle || !a.CanBeViewedByPlayer(player));

			var found = new List<CPos>();
			if (!Passable(target))
			{
				// The place itself can't be stood on (a cliff, a building): around the nearest cell that can.
				target = movers[0].NearestMoveableCell(target);
				if (!Passable(target))
					return found;
			}

			// Ring by ring, until there are cells enough to choose the nearest from.
			var seen = new HashSet<CPos> { target };
			var ring = new List<CPos> { target };
			for (var r = 0; r <= MaxRadius && ring.Count > 0 && found.Count < 2 * units.Count; r++)
			{
				found.AddRange(ring.Where(Free));
				ring = ring.SelectMany(c => CVec.Directions.Select(d => c + d)).Where(c => seen.Add(c) && Passable(c)).ToList();
			}

			return found.OrderBy(c => (c - target).LengthSquared).ThenBy(c => c.Y).ThenBy(c => c.X).Take(units.Count).ToList();
		}
	}
}
