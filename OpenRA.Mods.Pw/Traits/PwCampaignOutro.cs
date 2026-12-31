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

using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("Record the end of campaign narration as a player order for replays.")]
	public sealed class PwCampaignOutroInfo : TraitInfo<PwCampaignOutro>, Requires<MissionObjectivesInfo> { }

	public sealed class PwCampaignOutro : IResolveOrder, ITickRender, INotifyActorDisposing
	{
		const string OrderId = "PwCampaignOutroFinished";
		int? pendingObjective;

		ISound endingVoice;

		public void Begin(Player player, int objective)
		{
			pendingObjective = objective;
			var world = player.World;
			if (world.LocalPlayer == player && world.Map.Rules.Music.TryGetValue("outro", out var track) && track.Exists)
				endingVoice = PwRaceMusic.PlayNarration(world, track);
		}

		void ITickRender.TickRender(WorldRenderer wr, Actor self)
		{
			// The local sound device must never complete an objective directly.
			if (endingVoice is not { Complete: true })
				return;

			endingVoice = null;
			var world = self.World;
			if (world.LocalPlayer == self.Owner && !world.IsReplay && !world.IsLoadingGameSave && !world.IsGameOver)
				world.IssueOrder(new Order(OrderId, self, false));
		}

		void INotifyActorDisposing.Disposing(Actor self)
		{
			if (endingVoice is { Complete: false })
				Game.Sound.StopSound(endingVoice);
			endingVoice = null;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			// The script arms only the winner. The packet cannot choose an objective.
			if (order.OrderString != OrderId || order.IsImmediate || pendingObjective is not int id)
				return;

			pendingObjective = null;
			self.Trait<MissionObjectives>().MarkCompleted(self.Owner, id);
		}
	}
}
