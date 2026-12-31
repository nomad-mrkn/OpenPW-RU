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
	[Desc("Records completed units, buildings and berry deliveries for campaign and skirmish results.")]
	public sealed class PwMatchStatisticsInfo : TraitInfo<PwMatchStatistics> { }

	public sealed class PwMatchStatistics : INotifyCreated, IWorldLoaded, INotifyKilled
	{
		Player player;
		long productionCost;
		long combatCredit;
		internal int Produced { get; private set; }
		internal int Built { get; private set; }
		internal int WildlifeKilled { get; private set; }
		internal int WildBuildingsDestroyed { get; private set; }
		internal long Berries { get; private set; }
		internal long Total => productionCost + combatCredit + Berries;

		void INotifyCreated.Created(Actor self) => player = self.Owner;

		void IWorldLoaded.WorldLoaded(World world, WorldRenderer wr)
		{
			if (player.NonCombatant || !(world.Map.Visibility.HasFlag(MapVisibility.Lobby) || PwCampaignProgress.IsCampaign(world.Map)))
				return;

			// Starting forces precede the player actors' WorldLoaded callbacks.
			foreach (var a in world.Actors)
			{
				if (a.Owner != player || !a.Info.HasTraitInfo<UpdatesPlayerStatisticsInfo>())
					continue;

				if (a.Info.HasTraitInfo<BuildingInfo>())
				{
					if (a.TraitOrDefault<UnderConstruction>()?.IsComplete != false)
						Completed(PwCompletionIndicators.Kind.Construction, a.Info);
				}
				else if (a.Info.HasTraitInfo<IPositionableInfo>())
					Completed(PwCompletionIndicators.Kind.Training, a.Info);
			}
		}

		internal void Completed(PwCompletionIndicators.Kind kind, ActorInfo info)
		{
			if (kind == PwCompletionIndicators.Kind.Training)
				Produced++;
			else if (kind == PwCompletionIndicators.Kind.Construction)
				Built++;
			else
				return;

			productionCost += info.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0;
		}

		// Pw.exe 0x4619b5 uses the attacker's type cost, including for a razing.
		// The score at 0x4134f6 excludes the win/loss offset used for ordering.
		void INotifyKilled.Killed(Actor self, AttackInfo e)
		{
			if (player.WinState != WinState.Undefined || e.Attacker == null || self == e.Attacker ||
				!self.Info.HasTraitInfo<UpdatesPlayerStatisticsInfo>() || e.Attacker.Owner.NonCombatant)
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
