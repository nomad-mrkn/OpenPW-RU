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
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	static class PwGatheringPoint
	{
		static readonly CVec[] Directions = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

		// The cell nearest the given one that a ground unit can stand on and reach. A move ordered onto a cell it can
		// never reach (a building's own cell, water, a cliff) searches the whole map for a path, again and again, and
		// with a large attack that stalled the game. Null: none within ReachRadius.
		internal static CPos? Reachable(Actor unit, Mobile mobile, CPos near, int reachRadius)
		{
			var world = unit.World;
			var pathFinder = world.WorldActor.Trait<PathFinder>();
			foreach (var cell in world.Map.FindTilesInCircle(near, reachRadius))
				if (mobile.CanEnterCell(cell, null, BlockedByActor.Immovable)
					&& pathFinder.PathMightExistForLocomotorBlockedByImmovable(mobile.Locomotor, unit.Location, cell))
					return cell;

			return null;
		}

		// 0x41cc10 returns the enemy's main building, else any building (mask 0x6773c4 == 1), as the
		// route target; only a unit target (0x41cd30) takes the straight line at 0x41ce78.
		internal static CPos Assembly(Actor main, Actor target, Actor walker, int reachRadius, int percent, Action<CPos> recordDefense = null)
		{
			var destination = target.World.Map.CellContaining(target.CenterPosition);
			if (main == null || !PwBotUtils.IsBuilding(target.Info) || walker?.TraitOrDefault<Mobile>() is not Mobile mobile
				|| Reachable(walker, mobile, destination, reachRadius) is not CPos goal
				|| Reachable(walker, mobile, main.World.Map.CellContaining(main.CenterPosition), reachRadius) is not CPos start)
				return destination;

			return OnRoute(walker, mobile, start, goal, percent, recordDefense) ?? destination;
		}

		static CPos? OnRoute(Actor walker, Mobile mobile, CPos start, CPos goal, int percent, Action<CPos> recordDefense)
		{
			var world = walker.World;
			var path = world.WorldActor.Trait<PathFinder>().FindPathToTargetCell(walker, [start], goal, BlockedByActor.Immovable);
			// Only terrain walkability (MAP1 bit 29) counts toward clearance. Buildings still block the route.
			bool Clear(CPos cell) => world.Map.Contains(cell) && mobile.CanEnterCell(cell, null, BlockedByActor.None);

			// 0x41dfcd retains the old point on failure. Alarm orders use a separate position.
			if (recordDefense != null && Find(path, 15, Clear) is CPos defense)
				recordDefense(defense);

			return Find(path, percent, Clear);
		}

		// 0x41d09b: take the first highest positive score in a ten-step window. The original
		// records steps away from home. OpenRA includes the starting cell and puts it last.
		internal static CPos? Find(IReadOnlyList<CPos> path, int percent, Func<CPos, bool> clear)
		{
			var steps = path.Count - 1;
			var first = Math.Max(0, steps * percent / 100 - 10);
			CPos? best = null;
			var bestScore = 0;
			for (var i = first; i < Math.Min(steps, first + 10); i++)
			{
				var candidate = path[steps - 1 - i];
				var score = Clearance(candidate, clear);
				if (score > bestScore)
				{
					best = candidate;
					bestScore = score;
				}
			}

			return best;
		}

		// 0x41d2f0 counts completed legs of an outward spiral, stopping at the first blocked cell.
		static int Clearance(CPos cell, Func<CPos, bool> clear)
		{
			const int MaxLegs = 80;
			for (var leg = 0; leg < MaxLegs; leg++)
			{
				var direction = Directions[leg % 4];
				for (var step = 0; step <= leg / 2; step++)
				{
					cell += direction;
					if (!clear(cell))
						return leg;
				}
			}

			return MaxLegs;
		}
	}
}
