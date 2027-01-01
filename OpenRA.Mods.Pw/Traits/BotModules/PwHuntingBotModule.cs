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
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("Assign hunters by roster strength. Release hunters on defense or attack duty.")]
	public class PwHuntingBotModuleInfo : ConditionalTraitInfo
	{
		[Desc("Ticks between checks.")]
		public readonly int ScanInterval = PwTime.Ticks(50);

		[Desc("Assign a hunter while hunter strength as a percentage of home strength is below this threshold.")]
		public readonly int HuntPercent = 20;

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

		internal static bool BelowQuota(int hunting, int home, int percent) => 100L * hunting / (home + 1L) < percent;

		protected override void Scan(IBot bot)
		{
			var owned = PwBotUtils.Owned(world, player).Where(a => a.IsInWorld).ToList();
			var deployed = player.PlayerActor.TraitsImplementing<SquadManagerBotModule>()
				.Where(m => !m.IsTraitDisabled).SelectMany(m => m.Squads)
				.Where(s => s.IsValid).SelectMany(s => s.Units).ToHashSet();
			foreach (var defense in player.PlayerActor.TraitsImplementing<PwDefenseBotModule>().Where(m => !m.IsTraitDisabled))
				deployed.UnionWith(defense.Guards);

			assigned.RemoveWhere(a => a.IsDead || !a.IsInWorld || a.Owner != player || deployed.Contains(a));
			var huntingStrength = 0;
			var homeStrength = 0;
			var recruits = new List<Actor>();
			foreach (var unit in owned)
			{
				if (!(PwBotUtils.IsArmy(unit.Info) || (Info.HuntWithWorkers && PwBotUtils.IsWorker(unit.Info))))
					continue;

				var hunter = unit.TraitOrDefault<PwHunter>();
				if (deployed.Contains(unit))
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
			// 0x422205 requires the hunt flag (0x41d1c0 sets it only while prey exists): with no prey
			// a unit joins the home roster (0x422239-0x422286) and is re-evaluated on a later pass,
			// so prey-less scans must not consume the recruit list.
			if (recruits.Count == 0)
				return;

			var prey = world.Actors.Any(a => PwHunter.IsPrey(player.PlayerActor, a));
			if (!prey)
				return;

			foreach (var unit in recruits)
			{
				assigned.Add(unit);
				var strength = PwCampaignBotModule.Strength(unit);
				if (PwBotUtils.CanRecruitHunter(unit.Info) && BelowQuota(huntingStrength, homeStrength, Info.HuntPercent))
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
