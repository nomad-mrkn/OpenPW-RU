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

	public sealed class PwReleaseCheats : IResolveOrder, ISync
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

		[VerifySync]
		bool revealed;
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
					var selected = PowerTarget(world, player);
					if (selected == null)
						return false;

					order = new Order(PowerOrder, subject, false) { ExtraData = selected.ActorID };
					break;
				case "where am i ?":
					order = new Order(RevealOrder, subject, false);
					break;
				case "unlock buildings.":
					order = new Order(UnlockBuildingsOrder, subject, false);
					break;
				default:
					if (CampaignRequest(text) is not { } stage || CampaignStage(Game.ModData.MapCache[world.Map.Uid], stage) == null)
						return false;

					order = new Order(StageOrder, subject, false) { ExtraData = stage };
					break;
			}

			world.IssueOrder(order);
			return true;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			var world = self.World;
			var player = self.Owner;

			// Recorded simulation orders apply during replay and save reconstruction.
			if (order.OrderString is not (BerryOrder or PowerOrder or RevealOrder or UnlockBuildingsOrder or StageOrder)
				|| !CanUseCheats(world, player)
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
					if (!changingStage && !world.IsReplay && !world.IsLoadingGameSave
						&& CampaignStage(Game.ModData.MapCache[world.Map.Uid], order.ExtraData) is { } stage)
					{
						changingStage = true;

						// As the original's skip takes the win path, the mission before the destination counts as won, which opens
						// the destination in the campaign menu (skip: the current mission; go stage #N: mission N - 1; the
						// ending: the last). Test maps leave the player's progress alone.
						if (stage.Story is { } won && !won.Categories.Contains("Test"))
							PwCampaignProgress.MarkWon(Path.GetFileName(won.Path.TrimEnd('/', '\\')));

						Game.RunAfterTick(() =>
						{
							if (Game.IsCurrentWorld(world))
								PwReleaseCheatChatLogic.ShowCampaignTransition(world, stage.Story, stage.Next);
						});
					}

					break;
			}
		}

		// The unit "i got a power." raises: of the player's own selected units that can take it, the strongest (the
		// original ranks a selection this way: HP + mana + attack + armour; it adds a sixth field, seen as 0), and of
		// equals the oldest.
		static Actor PowerTarget(World world, Player player) =>
			world.Selection.Actors.Where(a => CanRaisePower(a, player)).OrderBy(a => a.ActorID).MaxByOrDefault(Strength);

		static long Strength(Actor actor)
		{
			var health = actor.TraitOrDefault<IHealth>();
			var mana = actor.TraitOrDefault<PwMana>();
			var weapon = actor.TraitsImplementing<Armament>().FirstOrDefault()?.Weapon;
			var attack = weapon?.Warheads.OfType<Warheads.SubtractArmorDamageWarhead>().FirstOrDefault()?.Damage ?? 0;
			var armor = actor.TraitsImplementing<PwArmor>().Sum(a => a.Value);
			var bonuses = actor.TraitsImplementing<IPwStatBonus>().Sum(b => b.AttackBonus + b.ArmorBonus);
			return (long)PwPlacedStats.HealthLimit(actor, health) + (mana?.Max ?? 0) + (mana?.Mana ?? 0) + attack + armor + bonuses;
		}

		static bool CanRaisePower(Actor actor, Player player)
		{
			return actor is { IsInWorld: true, IsDead: false } && actor.Owner == player && actor.Info.HasTraitInfo<PwPlacedStatsInfo>();
		}

		internal static uint? CampaignRequest(string text)
		{
			if (text == "skip the scenario.")
				return SkipStage;

			if (text == "show ending story.")
				return EndingStage;

			if (!text.StartsWith(StagePrefix, StringComparison.Ordinal)
				|| !uint.TryParse(text.AsSpan(StagePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var stage)
				|| stage is < 1 or > 12 || text != StagePrefix + stage.ToStringInvariant())
				return null;

			return stage;
		}

		static string CampaignFolder(MapPreview map)
		{
			return map.Status == MapStatus.Available && map.Visibility.HasFlag(MapVisibility.MissionSelector)
				&& map.Categories.Contains("Campaign") && map.Path != null ? Path.GetFileName(map.Path.TrimEnd('/', '\\')) : null;
		}

		internal static MapPreview FindCampaignMap(string folder) =>
			Game.ModData.MapCache.FirstOrDefault(m => CampaignFolder(m) == folder);

		internal static (MapPreview Story, MapPreview Next)? CampaignStage(MapPreview map, uint requested)
		{
			var folder = CampaignFolder(map);
			if (requested > EndingStage || folder == null)
				return null;

			var dash = folder.LastIndexOf('-');
			if (dash <= 0 || !uint.TryParse(folder.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var current)
				|| current is < 1 or > 12 || folder != PwCampaignProgress.Folder(folder[..dash], (int)current))
				return null;

			var race = folder[..dash];
			var next = requested == SkipStage ? current + 1 : requested;
			MapPreview Find(uint number) => FindCampaignMap(PwCampaignProgress.Folder(race, (int)number));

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
