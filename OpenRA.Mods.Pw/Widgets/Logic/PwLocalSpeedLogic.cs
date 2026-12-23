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

using System.Linq;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Network;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// The local server still sends timing corrections. Keep the requested interval on
	// this world's player HUD, without changing the recorded timestep or order latency.
	public sealed class PwLocalSpeedLogic : ChromeLogic
	{
		readonly OrderManager orders;
		public GameSpeed Selected { get; private set; }

		[ObjectCreator.UseCtor]
		public PwLocalSpeedLogic(World world, OrderManager orderManager)
		{
			if (world.Type == WorldType.Regular && world.LocalPlayer != null && !world.IsReplay
				&& world.LobbyInfo.NonBotClients.Count() == 1 && PwPrivateCheatSession.IsPrivateGame(world))
				orders = orderManager;
		}

		public bool CanChange => orders != null && !orders.World.IsLoadingGameSave && !orders.World.IsGameOver;

		public void Select(GameSpeed speed)
		{
			if (!CanChange)
				return;

			Selected = speed;
			Tick();
		}

		public override void Tick()
		{
			if (Selected == null || !CanChange || orders.SuggestedTimestep == Selected.Timestep)
				return;

			// SuggestedTimestep truncates the scaled interval to whole milliseconds.
			orders.ReceiveTickScale((Selected.Timestep + 0.5f) / orders.World.Timestep);
		}
	}
}
