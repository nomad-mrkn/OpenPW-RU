#region Copyright & License Information
/*
 * Copyright (c) The OpenRA Developers and Contributors
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Enables the original Primitive Wars cheat commands in private single-player games.")]
	public sealed class PwReleaseCheatsInfo : TraitInfo<PwReleaseCheats>, Requires<PlayerResourcesInfo> { }

	public sealed class PwReleaseCheats : IResolveOrder
	{
		const string BerryPhrase = "eat berry berry.";
		const string BerryOrder = "PwCheatGrantBerries";

		internal static bool TrySubmit(World world, string text)
		{
			var player = world.LocalPlayer;
			if (text != BerryPhrase || world.IsReplay || world.IsLoadingGameSave
				|| !CanGrantBerries(world, player) || !PwPrivateCheatSession.AllowsCheats(world))
				return false;

			world.IssueOrder(new Order(BerryOrder, player.PlayerActor, false));
			return true;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			var world = self.World;
			var player = self.Owner;

			// A synchronized order also reproduces the resource change on replay playback.
			if (order.OrderString == BerryOrder && CanGrantBerries(world, player)
				&& (world.IsReplay || player == world.LocalPlayer) && PwPrivateCheatSession.AllowsCheats(world))
				self.Trait<PlayerResources>().GiveCash(10000);
		}

		static bool CanGrantBerries(World world, Player player)
		{
			return !world.IsGameOver && player is { IsBot: false, NonCombatant: false, WinState: WinState.Undefined };
		}
	}
}
