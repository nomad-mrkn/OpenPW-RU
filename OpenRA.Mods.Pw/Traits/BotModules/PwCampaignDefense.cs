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
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public partial class PwCampaignBotModule : IBotRespondToAttack
	{
		const int AlarmRadius = 256;
		const int GuardRadius = 128;
		const int WorldUnitsPerOriginalPixel = 32;
		// 0x418bf0 truncates each axis to whole pixels. Include the last fractional pixel on both axes.
		const int AlarmReach = (AlarmRadius + 1) * WorldUnitsPerOriginalPixel - 1;

		sealed class Alarm
		{
			public WPos Position;
			public readonly List<Actor> Guards = [];
		}

		readonly Alarm[] alarms = new Alarm[4];

		bool Defending(Actor actor) => alarms.Any(a => a != null && a.Guards.Contains(actor));

		// 0x41dde0 and 0x41de40 record the attacker's position, even when a building spans several cells.
		void IBotRespondToAttack.RespondToAttack(IBot bot, Actor self, AttackInfo e)
		{
			var attacker = e.Attacker;
			if (attacker == null || attacker.IsDead || !attacker.IsInWorld || e.Damage.Value <= 0
				|| player.RelationshipWith(attacker.Owner) != PlayerRelationship.Enemy
				|| !(PwBotUtils.IsWorker(self.Info) || PwBotUtils.IsBuilding(self.Info)))
				return;

			var position = attacker.CenterPosition;
			var free = -1;
			for (var i = 0; i < alarms.Length; i++)
			{
				if (alarms[i] == null)
				{
					if (free < 0)
						free = i;
				}
				else if (PwHunter.OriginalDistance(alarms[i].Position - position) < AlarmRadius)
				{
					alarms[i].Position = position;
					return;
				}
			}

			if (free >= 0)
				alarms[free] = new Alarm { Position = position };
		}

		// 0x4193e8 handles alarms after the attack decision. Keep guards out of subsequent attack waves.
		void RespondToAlarms(IBot bot, List<Actor> home, List<Actor> hunters)
		{
			for (var i = 0; i < alarms.Length; i++)
			{
				var alarm = alarms[i];
				if (alarm == null)
					continue;

				var box = new WVec(AlarmReach, AlarmReach, 0);
				var enemies = world.ActorMap.ActorsInBox(alarm.Position - box, alarm.Position + box)
					.Where(a => a.IsInWorld && !a.IsDead && !PwBotUtils.IsBuilding(a.Info) && a.Info.HasTraitInfo<IPositionableInfo>()
						&& player.RelationshipWith(a.Owner) == PlayerRelationship.Enemy
						&& PwHunter.OriginalDistance(a.CenterPosition - alarm.Position) <= AlarmRadius).ToList();
				var threat = enemies.Sum(Strength);
				if (threat == 0)
				{
					alarms[i] = null;
					continue;
				}

				// State 7 (0x421752) releases guards without an eligible target.
				bool CanEngage(Actor guard) => guard.TraitsImplementing<AttackBase>().Any(attack => !attack.IsTraitDisabled
					&& enemies.Any(enemy => attack.HasAnyValidWeapons(OpenRA.Traits.Target.FromActor(enemy))));

				alarm.Guards.RemoveAll(a => LostMember(a) || !CanEngage(a));
				var strength = alarm.Guards.Sum(Strength);
				// 0x41d795 skips recruitment once matched. Otherwise 0x41d920 aims for twice the threat.
				if (strength < threat)
					foreach (var unit in home)
					{
						if (!IsIdleForOrders(unit) || squad?.Contains(unit) == true || hunters?.Contains(unit) == true
							|| unit.TraitOrDefault<PwHunter>() is { Hunting: true } || Defending(unit) || !CanEngage(unit))
							continue;

						alarm.Guards.Add(unit);
						strength += Strength(unit);
						if (strength >= 2 * threat)
							break;
					}

				var distant = alarm.Guards.Where(a => IsIdleForOrders(a)
					&& PwHunter.OriginalDistance(a.CenterPosition - alarm.Position) > GuardRadius).ToList();
				if (distant.Count != 0)
					AttackMove(bot, distant, world.Map.CellContaining(alarm.Position));
			}
		}
	}
}
