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

using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public abstract class PwTimedBotModule<T> : ConditionalTrait<T>, IBotEnabled, IBotTick, ITick where T : ConditionalTraitInfo
	{
		readonly int interval;
		bool active;

		protected int Ticks { get; private set; }

		protected PwTimedBotModule(T info, int interval)
			: base(info)
		{
			this.interval = interval;
		}

		void IBotEnabled.BotEnabled(IBot bot)
		{
			active = true;
		}

		void ITick.Tick(Actor self)
		{
			// ModularBot skips decisions while replaying saved orders. Restore only the scan clock.
			if (active && self.World.IsLoadingGameSave && !IsTraitDisabled)
				Ticks++;
		}

		void IBotTick.BotTick(IBot bot)
		{
			if (++Ticks % interval == 0)
				Scan(bot);
		}

		protected abstract void Scan(IBot bot);
	}
}
