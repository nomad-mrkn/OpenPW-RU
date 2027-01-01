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
	static class PwGatheringPoint
	{
		static readonly CVec[] Directions = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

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
