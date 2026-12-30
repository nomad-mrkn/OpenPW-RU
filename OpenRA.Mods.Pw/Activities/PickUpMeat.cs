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

using OpenRA.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;

namespace OpenRA.Mods.Pw.Activities
{
	// Walk onto the meat's cell (it takes up no space) and take all of its meat into the carried store
	// (Pw.exe 0x4630b3 compares the actor's cell origin with the item's).
	public class PickUpMeat : Activity
	{
		const int MaxMoveAttempts = 3;

		readonly Actor meat;
		readonly IMove move;
		int moveAttempts;

		public PickUpMeat(Actor self, Actor meat)
		{
			this.meat = meat;
			move = self.Trait<IMove>();
		}

		public override bool Tick(Actor self)
		{
			if (IsCanceling || !PwMeatEater.IsMeat(meat))
				return true;

			if (self.Location != meat.Location)
			{
				if (moveAttempts++ >= MaxMoveAttempts)
					return true;

				QueueChild(move.MoveTo(meat.Location, 0));
				return false;
			}

			self.Trait<PwMeatEater>().Store(meat.Trait<PwMeat>().Take(meat));
			return true;
		}
	}
}
