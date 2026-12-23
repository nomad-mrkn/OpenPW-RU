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

namespace OpenRA.Mods.Pw.Traits
{
	// CHR type 0 uses the last clear predecessor on the way past a building.
	// A failed or obscured route falls back to the native Move.
	static class PwWorkerWaypoint
	{
		const int SearchBudget = 3072;
		const int MaxFrontier = 1024;
		const int MaxPath = 512;
		static readonly CVec[] Neighbors =
		[
			new(0, -1), new(1, 0), new(0, 1), new(-1, 0),
			new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)
		];

		internal static CPos? Find(CPos start, CPos goal, Func<CPos, bool> ground, Func<CPos, bool> building)
		{
			bool Clear(CPos c) => ground(c) && !building(c);

			if (start == goal || start.Layer != 0 || goal.Layer != 0 || !ground(start) || !Clear(goal))
				return null;

			// Callers supply the known region and its obstacles (buildings or terrain).
			if (FirstObstacle(start, goal, Clear) is not CPos hit || !ground(hit))
				return null;

			var frontier = new List<CPos> { start };
			var labels = new Dictionary<CPos, int> { [start] = 1 };
			var remaining = SearchBudget;
			int Score(CPos cell) => Math.Abs(goal.X - cell.X) + Math.Abs(goal.Y - cell.Y);
			while (frontier.Count > 0)
			{
				// The original ranks by distance to the goal alone. On ties the
				// first entry wins, then the last entry fills the vacated slot.
				var best = 0;
				for (var i = 1; i < frontier.Count; i++)
					if (Score(frontier[i]) < Score(frontier[best]))
						best = i;

				var current = frontier[best];
				frontier[best] = frontier[^1];
				frontier.RemoveAt(frontier.Count - 1);
				foreach (var offset in Neighbors)
				{
					var next = current + offset;
					if (labels.ContainsKey(next))
						continue;

					if (--remaining < 0)
						return null;

					if (!Clear(next))
						continue;

					if (frontier.Count == MaxFrontier)
						return null;

					labels.Add(next, labels[current] + 1);
					if (next == goal)
						return Shortcut(start, goal, labels, Clear);

					frontier.Add(next);
				}
			}

			return null;
		}

		static CPos? Shortcut(CPos start, CPos goal, Dictionary<CPos, int> labels, Func<CPos, bool> clear)
		{
			// Walk down the smallest adjacent label, which can skip the
			// discovery parent. Probe predecessors from the start in order.
			var path = new Stack<CPos>();
			var current = goal;
			while (current != start)
			{
				if (path.Count == MaxPath)
					return null;

				var best = current;
				foreach (var offset in Neighbors)
				{
					var next = current + offset;
					if (labels.TryGetValue(next, out var label) && label < labels[best])
						best = next;
				}

				path.Push(best);
				current = best;
			}

			CPos? waypoint = null;
			foreach (var cell in path)
			{
				if (FirstObstacle(start, cell, clear) != null)
					break;

				if (cell != start)
					waypoint = cell;
			}

			return waypoint;
		}

		internal static CPos? FirstObstacle(CPos from, CPos to, Func<CPos, bool> clear)
		{
			var dx = Math.Abs(to.X - from.X);
			var dy = Math.Abs(to.Y - from.Y);
			var x = new CVec(Math.Sign(to.X - from.X), 0);
			var y = new CVec(0, Math.Sign(to.Y - from.Y));
			var major = Math.Max(dx, dy);
			var minor = Math.Min(dx, dy);
			// Start with one minor increment. The strict comparison affects
			// which building corner the direct probe touches.
			var error = minor;
			while (from != to)
			{
				from += dx > dy ? x : y;
				error += minor;
				if (error > major)
				{
					from += dx > dy ? y : x;
					error -= major;
				}

				if (!clear(from))
					return from;
			}

			return null;
		}
	}
}
