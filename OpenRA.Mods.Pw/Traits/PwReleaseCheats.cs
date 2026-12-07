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

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Enables the original Primitive Wars cheat commands in private single-player games.")]
	public sealed class PwReleaseCheatsInfo : TraitInfo<PwReleaseCheats>, Requires<PlayerResourcesInfo> { }

	public sealed class PwReleaseCheats : IResolveOrder
	{
		const string BerryOrder = "PwCheatGrantBerries";
		const string PowerOrder = "PwCheatPower";
		const string RevealOrder = "PwCheatReveal";
		const string UnlockBuildingsOrder = "PwCheatUnlockBuildings";
		const string StageOrder = "PwCheatStage";
		const string StagePrefix = "go stage #";
		const uint SkipStage = 0;
		const uint EndingStage = 13;

		bool changingStage;
		[VerifySync] bool revealed;
		bool buildingsUnlocked;

		internal static bool BuildingsUnlocked(Player player) =>
			player.PlayerActor.TraitOrDefault<PwReleaseCheats>()?.buildingsUnlocked == true;

		internal static bool TrySubmit(World world, string text)
		{
			var player = world.LocalPlayer;
			if (world.IsReplay || world.IsLoadingGameSave || !CanUseCheats(world, player)
				|| !PwPrivateCheatSession.AllowsCheats(world))
				return false;

			var subject = player.PlayerActor;
			Order order;
			switch (text)
			{
				case "eat berry berry.":
					order = new Order(BerryOrder, subject, false);
					break;
				case "i got a power.":
					var selected = ((PwPrimarySelection)world.Selection).Primary;
					if (!CanRaisePower(selected, player))
						return false;

					order = new Order(PowerOrder, subject, false) { ExtraData = selected.ActorID };
					break;
				case "where am i ?":
					order = new Order(RevealOrder, subject, false);
					break;
				case "unlock buildings.":
					order = new Order(UnlockBuildingsOrder, subject, false);
					break;
				case "skip the scenario.":
					order = new Order(StageOrder, subject, false) { ExtraData = SkipStage };
					break;
				case "show ending story.":
					order = new Order(StageOrder, subject, false) { ExtraData = EndingStage };
					break;
				default:
					if (!text.StartsWith(StagePrefix, StringComparison.Ordinal)
						|| !uint.TryParse(text.AsSpan(StagePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var stage)
						|| stage is < 1 or > 12 || text != StagePrefix + stage.ToStringInvariant())
						return false;

					order = new Order(StageOrder, subject, false) { ExtraData = stage };
					break;
			}

			if (order.OrderString == StageOrder && CampaignStage(world, order.ExtraData) == null)
				return false;

			world.IssueOrder(order);
			return true;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			var world = self.World;
			var player = self.Owner;

			// Recorded simulation orders apply during replay and save reconstruction.
			if (order.OrderString is not (BerryOrder or PowerOrder or RevealOrder or UnlockBuildingsOrder or StageOrder)
				|| changingStage || !CanUseCheats(world, player)
				|| (!world.IsReplay && player != world.LocalPlayer) || !PwPrivateCheatSession.AllowsCheats(world))
				return;

			switch (order.OrderString)
			{
				case BerryOrder:
					self.Trait<PlayerResources>().GiveCash(10000);
					break;
				case UnlockBuildingsOrder:
					buildingsUnlocked = true;
					break;
				case PowerOrder:
					var actor = world.GetActorById(order.ExtraData);
					if (CanRaisePower(actor, player))
						actor.Trait<PwPlacedStats>().ApplyPowerCheat(actor);

					break;
				case RevealOrder:
					revealed = !revealed;
					if (revealed)
						player.Shroud.AddSource(this, Shroud.SourceType.Visibility, world.Map.ProjectedCells);
					else
						player.Shroud.RemoveSource(this);
					break;
				case StageOrder:
					// Playback reconstructs this mission only. A campaign transition starts a new session.
					if (!world.IsReplay && !world.IsLoadingGameSave && CampaignStage(world, order.ExtraData) is { } stage)
					{
						changingStage = true;
						Game.RunAfterTick(() =>
						{
							if (Game.IsCurrentWorld(world))
								PwReleaseCheatChatLogic.ShowCampaignTransition(world, stage.Story, stage.Next);
						});
					}

					break;
			}
		}

		static bool CanRaisePower(Actor actor, Player player)
		{
			return actor is { IsInWorld: true, IsDead: false } && actor.Owner == player && actor.Info.HasTraitInfo<PwPlacedStatsInfo>();
		}

		static (MapPreview Story, MapPreview Next)? CampaignStage(World world, uint requested)
		{
			if (requested > EndingStage || !world.Map.Visibility.HasFlag(MapVisibility.MissionSelector))
				return null;

			var folder = Path.GetFileName(world.Map.Package.Name.TrimEnd('/', '\\'));
			var dash = folder.LastIndexOf('-');
			if (dash < 0 || !uint.TryParse(folder.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var current)
				|| current is < 1 or > 12)
				return null;

			var race = folder[..dash];
			var next = requested == SkipStage ? current + 1 : requested;
			MapPreview Find(uint number)
			{
				var name = PwCampaignProgress.Folder(race, (int)number);
				return Game.ModData.MapCache.FirstOrDefault(m => m.Status == MapStatus.Available
					&& m.Visibility.HasFlag(MapVisibility.MissionSelector) && m.Path != null
					&& Path.GetFileName(m.Path.TrimEnd('/', '\\')) == name);
			}

			var destination = next == EndingStage ? null : Find(next);
			if (destination == null && next != EndingStage)
				return null;

			// The original shows the outgoing stage after assigning (requested stage - 2) to its zero-based index.
			var story = next == 1 ? null : Find(next - 1);
			return (story, destination);
		}

		static bool CanUseCheats(World world, Player player)
		{
			return !world.IsGameOver && player is { IsBot: false, NonCombatant: false, WinState: WinState.Undefined };
		}
	}
}
