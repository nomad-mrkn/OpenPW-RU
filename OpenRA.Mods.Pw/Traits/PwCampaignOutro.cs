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
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.ServerTraits;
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

		bool started;
		bool submitted;
		ISound endingVoice;
		internal bool Interactive { get; private set; }
		internal long NarrationReadyAt { get; private set; }

		// The local result widget owns the story in a solo campaign. Keep the recorded order
		// and the script timeout for replays, unattended runs, and older campaign packages.
		static bool HasResultPages(Player player) =>
			!Game.IsHeadless && CanSubmit(player) && PwPrivateCheatSession.IsPrivateGame(player.World)
			&& PwCampaignProgress.IsCampaign(player.World.Map) && player.World.WorldActor.TraitOrDefault<PwBriefing>() != null;

		// Arm at victory, before the cue. Older recordings can acknowledge during the cue.
		public void Arm(Player player, int objective)
		{
			if (pendingObjective != null || started || player.World.IsGameOver || player.WinState != WinState.Undefined
				|| player.IsBot || player.NonCombatant || player.PlayerActor.Trait<PwCampaignOutro>() != this)
				return;

			var objectives = player.PlayerActor.Trait<MissionObjectives>().Objectives;
			if (objective >= 0 && objective < objectives.Count && objectives[objective].State == ObjectiveState.Incomplete)
			{
				pendingObjective = objective;
				// An optional cue or a remaining primary objective does not settle the match.
				var current = objectives[objective];
				if (current.Required && objectives.All(o => !o.Required || o == current || o.State == ObjectiveState.Completed))
					player.PlayerActor.TraitOrDefault<PwMatchStatistics>()?.FreezeCampaign(WinState.Won);

				// campaign.lua starts the 4.86 s victory cue at Arm and allows five seconds before speech.
				// This timestamp only schedules local sound. It never controls an order or an objective.
				NarrationReadyAt = Game.RunTime + 5000;
			}
		}

		static bool CanSubmit(Player player)
		{
			var world = player.World;
			return world.LocalPlayer == player && player.WinState == WinState.Undefined
				&& !world.IsReplay && !world.IsLoadingGameSave && !world.IsGameOver;
		}

		public void Begin(Player player, int objective)
		{
			Arm(player, objective);
			if (started || pendingObjective != objective || player.PlayerActor.Trait<PwCampaignOutro>() != this)
				return;

			started = true;
			var world = player.World;
			if (Game.IsHeadless || !CanSubmit(player) || HasResultPages(player))
				return;

			PlayVoice(world);
		}

		internal void PlayVoice(World world)
		{
			if (Game.IsHeadless || world.IsReplay || world.IsLoadingGameSave || endingVoice != null)
				return;

			try
			{
				if (world.Map.Rules.Music.TryGetValue("outro", out var track) && track.Exists)
					endingVoice = PwRaceMusic.PlayNarration(world, track);
			}
			catch (Exception e)
			{
				// A local decoder or sound device failure must not abort the simulation.
				Log.Write("debug", $"Campaign outro playback failed: {e}");
			}
		}

		public void Notify(Player player)
		{
			if (pendingObjective == null || submitted || !CanSubmit(player) || player.PlayerActor.Trait<PwCampaignOutro>() != this)
				return;

			submitted = true;
			player.World.IssueOrder(new Order(OrderId, player.PlayerActor, false));
		}

		void ITickRender.TickRender(WorldRenderer wr, Actor self)
		{
			// Freeze the result before the player reads the recap. An early acknowledgement
			// during the victory cue is already part of the replay protocol.
			if (pendingObjective != null && !submitted && HasResultPages(self.Owner))
			{
				Interactive = true;
				Notify(self.Owner);
				return;
			}

			// A missing voice (including a skipped save catch-up) is ready on the first live frame.
			if (!started || pendingObjective == null || submitted || Game.IsHeadless || endingVoice is { Complete: false })
				return;

			Notify(self.Owner);
		}

		void INotifyActorDisposing.Disposing(Actor self) => StopVoice();

		internal void StopVoice()
		{
			if (endingVoice is { Complete: false })
				Game.Sound.StopSound(endingVoice);
			endingVoice = null;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			// The script arms only the winner. The packet cannot choose an objective.
			if (order.OrderString != OrderId || order.IsImmediate || order.Subject != self || self.Owner.PlayerActor != self
				|| pendingObjective is not int id || self.World.IsGameOver || self.Owner.WinState != WinState.Undefined)
				return;

			pendingObjective = null;
			started = false;
			submitted = false;
			StopVoice();
			var objectives = self.Trait<MissionObjectives>();
			if (objectives.Objectives[id].State == ObjectiveState.Incomplete)
				objectives.MarkCompleted(self.Owner, id);
		}
	}
}
