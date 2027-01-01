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
using OpenRA.Mods.Common.Traits.BotModules.Squads;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("AI defence against anything that attacks it, wild creatures included (the stock squad manager is set to leave",
		"them alone so its attacks go for the other players): when an enemy damages a building or worker,",
		"available army units attack the aggressor. Hostile wild creatures (with an AttackBase) that",
		"come near the base or its workers are attacked before they strike.")]
	public class PwDefenseBotModuleInfo : ConditionalTraitInfo
	{
		[Desc("Radius for proactive wildlife clearing.")]
		public readonly int DefenseRadius = 14;

		[Desc("Maximum proactive wildlife patrol size.")]
		public readonly int MaxDefenders = 6;

		[Desc("Ticks before the same attacker is answered again.")]
		public readonly int ResponseInterval = PwTime.Ticks(75);

		[Desc("Ticks between scans for hostile wild creatures near the base and its workers.")]
		public readonly int ScanInterval = PwTime.Ticks(50);

		[Desc("Hostile wild creatures within this many cells of the bot's buildings or workers are attacked first.")]
		public readonly int ClearRadius = 8;

		public override object Create(ActorInitializer init) { return new PwDefenseBotModule(init.Self, this); }
	}

	public class PwDefenseBotModule : ConditionalTrait<PwDefenseBotModuleInfo>, IBotTick, IBotRespondToAttack
	{
		readonly World world;
		readonly Player player;

		const int AlarmPixels = 256;
		sealed class Alarm
		{
			public WPos Position;
			public PwDefenseBotModule Host;
			public readonly List<Actor> Guards = [];
		}

		readonly Alarm[] alarms = new Alarm[4];
		readonly HashSet<Alarm> hosted = [];
		readonly Dictionary<Actor, int> answered = [];
		int ticks;

		internal int GuardCount(CPos cell) => alarms.FirstOrDefault(a => a != null &&
			PwHunter.OriginalDistance(a.Position - world.Map.CenterOfCell(cell)) <= AlarmPixels)?.Guards.Count ?? 0;

		internal IEnumerable<Actor> Guards => alarms.Where(a => a != null).SelectMany(a => a.Guards);

		// 32 native squad slots per player. The victim retains command of its own units.
		bool HasSlot => hosted.Count + player.PlayerActor.TraitsImplementing<SquadManagerBotModule>()
			.Where(m => !m.IsTraitDisabled).Sum(m => m.Squads.Count(s => s.IsValid)) < 32;

		PwDefenseBotModule FindHost() => HasSlot ? this : world.Players
			.Where(p => p != player && p.IsBot && !p.NonCombatant && p.WinState == WinState.Undefined
				&& p.RelationshipWith(player) == PlayerRelationship.Ally)
			.SelectMany(p => p.PlayerActor.TraitsImplementing<PwDefenseBotModule>())
			.FirstOrDefault(m => !m.IsTraitDisabled && m.HasSlot);

		public PwDefenseBotModule(Actor self, PwDefenseBotModuleInfo info)
			: base(info)
		{
			world = self.World;
			player = self.Owner;
		}

		void IBotRespondToAttack.RespondToAttack(IBot bot, Actor self, AttackInfo e)
		{
			var attacker = e.Attacker;
			if (attacker == null || attacker.IsDead || !attacker.IsInWorld || e.Damage.Value <= 0
				|| player.RelationshipWith(attacker.Owner) != PlayerRelationship.Enemy)
				return;

			if (!(PwBotUtils.IsWorker(self.Info) || PwBotUtils.IsBuilding(self.Info)))
				return;

			// 0x41dde0 / 0x41de40 merge before consuming a free slot.
			var position = attacker.CenterPosition;
			var index = System.Array.FindIndex(alarms, a => a != null
				&& PwHunter.OriginalDistance(a.Position - position) < AlarmPixels);
			if (index < 0)
				index = System.Array.IndexOf(alarms, null);
			if (index < 0)
				return;

			var alarm = alarms[index] ??= new Alarm();
			alarm.Position = position;
			ScanAlarm(bot, index);
		}

		void IBotTick.BotTick(IBot bot)
		{
			if (++ticks % Info.ScanInterval != 0)
				return;

			foreach (var gone in answered.Keys.Where(a => a.IsDead || a.Disposed).ToList())
				answered.Remove(gone);

			for (var i = 0; i < alarms.Length; i++)
				ScanAlarm(bot, i);

			// Hostile wild creatures near what the bot must keep (its buildings and workers).
			var kept = PwBotUtils.Owned(world, player)
				.Where(a => a.IsInWorld && (PwBotUtils.IsBuilding(a.Info) || PwBotUtils.IsWorker(a.Info)))
				.Select(a => a.CenterPosition).ToList();
			if (kept.Count == 0)
				return;

			var clear = WDist.FromCells(Info.ClearRadius).Length;
			var hostiles = world.ActorsHavingTrait<AttackBase>()
				.Where(a => !a.IsDead && a.IsInWorld && a.Owner.NonCombatant && player.RelationshipWith(a.Owner) == PlayerRelationship.Enemy
					&& !world.FogObscures(a) && kept.Any(k => (a.CenterPosition - k).Length <= clear));

			foreach (var hostile in hostiles)
				Answer(bot, hostile);
		}

		void ScanAlarm(IBot bot, int i)
		{
			var alarm = alarms[i];
			if (alarm == null)
				return;

			var box = new WVec((AlarmPixels + 1) * 32, (AlarmPixels + 1) * 32, 0);
			var threats = world.ActorMap.ActorsInBox(alarm.Position - box, alarm.Position + box)
				.Where(a => a.IsInWorld && !a.IsDead && !PwBotUtils.IsBuilding(a.Info)
					&& PwHunter.OriginalDistance(a.CenterPosition - alarm.Position) <= AlarmPixels
					&& a.Info.HasTraitInfo<IPositionableInfo>() && player.RelationshipWith(a.Owner) == PlayerRelationship.Enemy
					&& (!a.Owner.NonCombatant || a.Info.HasTraitInfo<AttackBaseInfo>()))
				.OrderBy(a => (a.CenterPosition - alarm.Position).HorizontalLengthSquared).ToList();
			if (threats.Count == 0)
			{
				alarm.Host?.hosted.Remove(alarm);
				alarms[i] = null;
			}
			else
				Answer(bot, threats[0], alarm, threats.Sum(PwCampaignBotModule.Strength));
		}

		bool Reserved(Actor actor) =>
			PwDetectorBotModule.Holds(player, actor)
			|| actor.Info.HasTraitInfo<CargoInfo>()
			|| player.PlayerActor.TraitsImplementing<SquadManagerBotModule>().Where(m => !m.IsTraitDisabled)
				.SelectMany(m => m.Squads).Any(s => (s.Type == SquadType.Assault || s.Type == SquadType.Rush)
					&& s.IsValid && s.Units.Contains(actor));

		void Answer(IBot bot, Actor attacker, Alarm alarm = null, int threat = 0)
		{
			if (threat == 0 && answered.TryGetValue(attacker, out var last) && ticks - last < Info.ResponseInterval)
				return;

			if (alarm != null && alarm.Host == null)
			{
				alarm.Host = FindHost();
				if (alarm.Host == null)
					return;

				alarm.Host.hosted.Add(alarm);
			}

			var where = alarm?.Position ?? attacker.CenterPosition;
			var radius = WDist.FromCells(Info.DefenseRadius).Length;
			alarm?.Guards.RemoveAll(a => a.IsDead || !a.IsInWorld || a.Owner != player || Reserved(a));
			var strength = alarm?.Guards.Sum(PwCampaignBotModule.Strength) ?? 0;
			if (threat == 0)
				threat = PwCampaignBotModule.Strength(attacker);

			var target = Target.FromActor(attacker);
			bool CanAttack(Actor a) => a.TraitsImplementing<AttackBase>().Any(ab => !ab.IsTraitDisabled && ab.HasAnyValidWeapons(target));
			if (alarm != null)
				foreach (var guard in alarm.Guards.Where(a => a.IsIdle && CanAttack(a)))
					bot.QueueOrder(new Order("Attack", guard, target, false));

			// 0x41d795 / 0x41d920 recruit to twice the threat only when undermatched.
			if (alarm != null && strength >= threat)
				return;

			var available = PwBotUtils.Owned(world, player)
				.Where(a => a.IsInWorld && PwBotUtils.IsArmy(a.Info)
					&& (alarm != null || (a.IsIdle && (a.CenterPosition - where).Length <= radius
						&& a.TraitOrDefault<PwHunter>() is not { Hunting: true }))
					&& !Reserved(a) && !alarms.Any(point => point != null && point.Guards.Contains(a)) && CanAttack(a))
				.OrderBy(a => (a.CenterPosition - where).LengthSquared);

			var defenders = (alarm == null ? available.Take(Info.MaxDefenders) : available).ToList();
			if (defenders.Count == 0)
				return;

			answered[attacker] = ticks;
			foreach (var d in defenders)
			{
				if (d.TraitOrDefault<PwHunter>() is { Hunting: true })
					bot.QueueOrder(PwHunter.Toggle(d, false));

				bot.QueueOrder(new Order("Attack", d, target, false));
				alarm?.Guards.Add(d);
				strength += PwCampaignBotModule.Strength(d);
				if (alarm != null && strength >= 2L * threat)
					break;
			}
		}
	}
}
