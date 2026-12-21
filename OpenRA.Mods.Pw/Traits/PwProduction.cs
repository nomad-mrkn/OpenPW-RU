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

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Leave occupied exits alone while another exit is open.")]
	public class PwProductionInfo : ProductionInfo
	{
		public override object Create(ActorInitializer init) => new PwProduction(init, this);
	}

	public class PwProduction(ActorInitializer init, PwProductionInfo info) : Production(init, info)
	{
		protected override Exit SelectExit(Actor self, ActorInfo producee, string productionType, Func<Exit, bool> canUse)
		{
			var mobile = producee.TraitInfoOrDefault<MobileInfo>();
			if (mobile == null)
				return base.SelectExit(self, producee, productionType, canUse);

			// The engine predicate nudges blockers even on rejected exits. Probe
			// passability first, retaining the engine's priority, shuffle and rally order.
			List<CPos> blocked = null;
			bool Check(Exit exit)
			{
				var cell = self.Location + exit.Info.ExitCell;
				if (mobile.CanEnterCell(self.World, self, cell, ignoreActor: self))
					return canUse(exit);

				(blocked ??= []).Add(cell);
				return false;
			}

			var selected = base.SelectExit(self, producee, productionType, Check);
			if (selected == null && blocked != null)
				self.NotifyBlocker(blocked);

			return selected;
		}
	}
}
