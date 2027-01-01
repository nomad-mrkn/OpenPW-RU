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

using System.Collections.Generic;
using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.BotModules.Squads;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("Assign new hunters by strength at home. Stop hunting when leaving the base radius or joining a ground attack.")]
	public class PwHuntingBotModuleInfo : ConditionalTraitInfo
	{
		[Desc("Ticks between checks.")]
		public readonly int ScanInterval = PwTime.Ticks(50);

		[Desc("Assign a hunter while hunter strength as a percentage of home strength is below this threshold.")]
		public readonly int HuntPercent = 20;

		[Desc("Consider units within this many cells of the main building.")]
		public readonly int HuntRadius = 14;

		[Desc("Workers hunt too.")]
		public readonly bool HuntWithWorkers = false;

		public override object Create(ActorInitializer init) { return new PwHuntingBotModule(init.Self, this); }
	}

	public class PwHuntingBotModule : PwTimedBotModule<PwHuntingBotModuleInfo>
	{
		readonly World world;
		readonly Player player;
		readonly HashSet<Actor> assigned = [];

		public PwHuntingBotModule(Actor self, PwHuntingBotModuleInfo info)
			: base(info, info.ScanInterval)
		{
			world = self.World;
			player = self.Owner;
		}

		protected override void Scan(IBot bot)
		{
			var owned = PwBotUtils.Owned(world, player).Where(a => a.IsInWorld).ToList();
			var main = owned.FirstOrDefault(a => PwBotUtils.IsDropOff(a.Info)) ?? owned.FirstOrDefault(a => PwBotUtils.IsBuilding(a.Info));
			if (main == null)
				return;

			var radius = WDist.FromCells(Info.HuntRadius).Length;
			// Assembly and attack (states 10-12) do not contribute to home or hunt strength (states 3-5).
			var attacking = player.PlayerActor.TraitsImplementing<SquadManagerBotModule>()
				.Where(m => !m.IsTraitDisabled).SelectMany(m => m.Squads)
				.Where(s => s.IsValid && s.Type is SquadType.Assault or SquadType.Rush)
				.SelectMany(s => s.Units).ToHashSet();
			assigned.RemoveWhere(a => a.IsDead || !a.IsInWorld || a.Owner != player
				|| attacking.Contains(a) || (a.CenterPosition - main.CenterPosition).HorizontalLength > radius);
			var huntingStrength = 0;
			var homeStrength = 0;
			var recruits = new List<Actor>();
			foreach (var unit in owned)
			{
				if (!(PwBotUtils.IsArmy(unit.Info) || (Info.HuntWithWorkers && PwBotUtils.IsWorker(unit.Info))))
					continue;

				var hunter = unit.TraitOrDefault<PwHunter>();
				if (attacking.Contains(unit) || (unit.CenterPosition - main.CenterPosition).HorizontalLength > radius)
				{
					if (hunter is { Hunting: true, IsTraitDisabled: false })
						bot.QueueOrder(PwHunter.Toggle(unit, false));

					continue;
				}

				if (hunter is { Hunting: true })
					huntingStrength += PwCampaignBotModule.Strength(unit);
				else if (hunter is { IsTraitDisabled: false } && !assigned.Contains(unit))
					recruits.Add(unit);
				else
					homeStrength += PwCampaignBotModule.Strength(unit);
			}

			// 0x421d60 sums teams 5 and 3/4 separately. 0x4221f2 tests before adding each recruit.
			if (recruits.Count == 0 || !world.Actors.Any(a => PwHunter.IsPrey(main, a)))
				return;

			foreach (var unit in recruits)
			{
				assigned.Add(unit);
				var strength = PwCampaignBotModule.Strength(unit);
				if (PwBotUtils.CanRecruitHunter(unit.Info) && huntingStrength * 100 / (homeStrength + 1) < Info.HuntPercent)
				{
					bot.QueueOrder(PwHunter.Toggle(unit, true));
					huntingStrength += strength;
				}
				else
					homeStrength += strength;
			}
		}
	}
}
