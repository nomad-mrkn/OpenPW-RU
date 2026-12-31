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
using System.Globalization;
using System.IO;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("Records trained units, placed buildings and berry deliveries for campaign and skirmish results.")]
	public sealed class PwMatchStatisticsInfo : TraitInfo<PwMatchStatistics> { }

	public sealed class PwMatchStatistics : INotifyCreated, IWorldLoaded, INotifyKilled
	{
		Player player;
		bool startingForcesCounted;
		uint? alliance;
		long productionCost;
		long combatCredit;
		internal int Produced { get; private set; }
		internal int Built { get; private set; }
		internal int UnfinishedBuildingsLost { get; private set; }
		internal int WildlifeKilled { get; private set; }
		internal int WildBuildingsDestroyed { get; private set; }
		internal long Berries { get; private set; }
		internal long Total => productionCost + combatCredit + Berries;

		void INotifyCreated.Created(Actor self) => player = self.Owner;

		void IWorldLoaded.WorldLoaded(World world, WorldRenderer wr)
		{
			var campaign = PwCampaignProgress.IsCampaign(world.Map);
			if (player.NonCombatant || !(world.Map.Visibility.HasFlag(MapVisibility.Lobby) || campaign))
				return;

			startingForcesCounted = true;
			// WorldLoaded visits player actors in world.Players order. Read one snapshot for the whole mission.
			if (campaign && world.Players.First(p => !p.NonCombatant) == player)
				LoadStartingScores(world);
			if (alliance.HasValue)
				return;

			// Older conversions and skirmishes have only the starting actors.
			foreach (var a in world.Actors)
			{
				if (a.Owner != player || !a.Info.HasTraitInfo<UpdatesPlayerStatisticsInfo>())
					continue;

				if (a.Info.HasTraitInfo<BuildingInfo>())
					Placed(a.Info);
				else if (a.Info.HasTraitInfo<IPositionableInfo>())
					Trained(a.Info);
			}
		}

		static void LoadStartingScores(World world)
		{
			var remaining = world.Players.Where(p => !p.NonCombatant).ToDictionary(p => p.InternalName);
			var scores = new List<(Player Player, int Produced, int Built, long Points, uint Mask)>();
			try
			{
				using var stream = world.Map.Package.GetStream("campaign-score.txt");
				if (stream == null)
					return;

				using var reader = new StreamReader(stream);
				while (reader.ReadLine() is string line)
				{
					var fields = line.Split(' ');
					if (fields.Length != 5 || !remaining.Remove(fields[0], out var owner) ||
						!int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var produced) ||
						!int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var built) ||
						!long.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var points) ||
						!uint.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out var mask))
						return;

					scores.Add((owner, produced, built, points, mask));
				}
			}
			catch (Exception e)
			{
				// Folder and archive packages can fail while opening or decoding an optional file.
				Log.Write("debug", $"Cannot read campaign-score.txt, counting starting actors: {e.Message}");
				return;
			}

			// Mixing actor costs and saved points would also break the alliance comparison.
			if (remaining.Count != 0)
				return;

			foreach (var row in scores)
			{
				var stats = row.Player.PlayerActor.Trait<PwMatchStatistics>();
				stats.Produced = row.Produced;
				stats.Built = row.Built;
				stats.productionCost = row.Points;
				stats.alliance = row.Mask;
			}
		}

		// Pw.exe 0x412442 compares the whole alliance mask, even for asymmetric alliances.
		internal (bool Winner, long Score) Ranking(Player local)
		{
			if (alliance == null || local == null)
				return (player.WinState == WinState.Won, Total);

			if (local.PlayerActor.Trait<PwMatchStatistics>().alliance != alliance)
				return (false, Total);

			var offset = local.WinState switch { WinState.Won => 100000000, WinState.Lost => -100000000, _ => 0 };
			return (false, Total + offset);
		}

		internal void FoundationPlaced(ActorInfo info)
		{
			if (startingForcesCounted && info.HasTraitInfo<UpdatesPlayerStatisticsInfo>())
				Placed(info);
		}

		// Pw.exe 0x461657 and 0x46165e credit the building and its cost together at allocation.
		void Placed(ActorInfo info)
		{
			Built++;
			productionCost += info.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0;
		}

		internal void Trained(ActorInfo info)
		{
			Produced++;
			productionCost += info.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0;
		}

		// Pw.exe 0x4619b5 uses the attacker's type cost, including for a razing.
		// The score at 0x4134f6 excludes the win/loss offset used for ordering.
		void INotifyKilled.Killed(Actor self, AttackInfo e)
		{
			if (player.WinState != WinState.Undefined || e.Attacker == null || self == e.Attacker ||
				!self.Info.HasTraitInfo<UpdatesPlayerStatisticsInfo>())
				return;

			// Pw.exe 0x456eb1 skips Ruin for foundations, but the attacker still earns Razing.
			if (self.Info.HasTraitInfo<BuildingInfo>() && self.TraitOrDefault<UnderConstruction>()?.IsComplete == false)
				UnfinishedBuildingsLost++;

			if (e.Attacker.Owner.NonCombatant)
				return;

			var killer = e.Attacker.Owner.PlayerActor.TraitOrDefault<PwMatchStatistics>();
			if (killer == null)
				return;

			killer.combatCredit += e.Attacker.Info.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0;

			// PlayerStatistics skips noncombatant victims. Pw.exe counts owner 8 alongside
			// other victims, including the rooted plants (types 160-163) as buildings.
			if (!player.NonCombatant || player.InternalName != "Creeps")
				return;

			if (self.Info.HasTraitInfo<BuildingInfo>())
				killer.WildBuildingsDestroyed++;
			else if (self.Info.HasTraitInfo<IPositionableInfo>())
				killer.WildlifeKilled++;
		}

		// Count only actual deliveries. Starting cash, refunds and debug grants are excluded.
		internal void Harvest(int amount) => Berries += amount;
	}
}
