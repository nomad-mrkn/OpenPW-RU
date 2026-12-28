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
using System.Linq;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("While Hunt is active, idle units look for usable pickups and then wildlife they can attack.",
		"Movement preserves Hunt. A player attack order clears it.")]
	public class PwHunterInfo : ConditionalTraitInfo, Requires<AttackBaseInfo>
	{
		[Desc("Prey search radius (original CHR 0x19c).")]
		public readonly WDist Radius = WDist.FromCells(8);

		[Desc("Ticks between search opportunities.")]
		public readonly int ScanInterval = PwTime.Ticks(32);

		[Desc("Delay from arrival at a campaign herd to the first idle search.")]
		public readonly int CampaignSearchDelay = PwTime.Ticks(111);

		[Desc("Ticks a creature or pickup it gave up on is left alone.")]
		public readonly int GiveUpTicks = PwTime.Ticks(500);

		[GrantedConditionReference]
		[Desc("Condition granted while hunting is on (none by default).")]
		public readonly string HuntingCondition = null;

		[VoiceReference]
		public readonly string Voice = "Action";

		public override object Create(ActorInitializer init) { return new PwHunter(init, this); }
	}

	[Desc("A creature eligible for Hunt (original CHR kind 1). Lower priority values are selected first.")]
	public class PwHuntPreyInfo : TraitInfo<PwHuntPreyInfo.Unused>
	{
		public class Unused { }

		public readonly int Priority = 100;
	}

	// Hunting is carried over when a unit equips an item and transforms.
	public class PwHuntingInit : ValueActorInit<bool>, ISingleInstanceInit
	{
		public PwHuntingInit(bool value)
			: base(value) { }
	}

	public class PwHunter : ConditionalTrait<PwHunterInfo>, IResolveOrder, IOrderVoice, INotifyIdle, ITransformActorInitModifier
	{
		public const string OrderID = "PwHunt";

		const int PickupRadius = 6;
		const int WorldUnitsPerOriginalPixel = 32;
		const uint CampaignRoute = 2;

		readonly Dictionary<Actor, int> givenUp = new();
		int token = Actor.InvalidConditionToken;
		Actor prey;
		Actor fetching;
		int? firstSearch;

		public bool Hunting { get; private set; }

		public PwHunter(ActorInitializer init, PwHunterInfo info)
			: base(info)
		{
			if (init.GetValue<PwHuntingInit, bool>(false))
				SetHunting(init.Self, true);
		}

		void ITransformActorInitModifier.ModifyTransformActorInit(Actor self, TypeDictionary inits)
		{
			if (Hunting)
				inits.Add(new PwHuntingInit(true));
		}

		public static Order Toggle(Actor self, bool on) => new(OrderID, self, false) { ExtraData = on ? 1u : 0u };

		internal static Order Dispatch(Actor self) => new(OrderID, self, false) { ExtraData = CampaignRoute };

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (IsTraitDisabled)
				return;

			// Bots control Hunt through their own hunting module.
			if (Hunting && !self.Owner.IsBot && order.OrderString is "Attack" or "ForceAttack" or "AttackMove" or "AssaultMove")
				SetHunting(self, false);
			else if (order.OrderString == OrderID)
			{
				// Stop the outstanding route on activation. A subsequent explicit
				// Move keeps Hunt armed, including after a pickup transformation.
				if (order.ExtraData != 0 && !Hunting && !self.Owner.IsBot)
					self.CancelActivity();

				SetHunting(self, order.ExtraData != 0);
				firstSearch = self.Owner.IsBot && order.ExtraData == CampaignRoute ? -1 : null;
			}
			else if (firstSearch.HasValue && order.OrderString == "AttackMove")
				firstSearch = -1;
		}

		void SetHunting(Actor self, bool on)
		{
			if (Hunting == on)
				return;

			Hunting = on;
			prey = fetching = null;
			if (Hunting && token == Actor.InvalidConditionToken && !string.IsNullOrEmpty(Info.HuntingCondition))
				token = self.GrantCondition(Info.HuntingCondition);
			else if (!Hunting && token != Actor.InvalidConditionToken)
				token = self.RevokeCondition(token);
		}

		string IOrderVoice.VoicePhraseForOrder(Actor self, Order order) =>
			order.OrderString == OrderID && order.ExtraData != 0 ? Info.Voice : null;

		// Keep the attack announcement filter on meat-dropping prey. Hunt also targets marked wildlife without meat.
		public static bool IsPrey(Actor self, Actor a) =>
			a != null && !a.IsDead && a.IsInWorld && a.Owner.NonCombatant && a.Info.HasTraitInfo<PwDropsMeatInfo>()
			&& self.Owner.RelationshipWith(a.Owner) == PlayerRelationship.Enemy;

		static bool IsEnemyWildlife(Actor self, Actor a) => a.IsInWorld && !a.IsDead && a.Owner.NonCombatant
			&& self.Owner.RelationshipWith(a.Owner) == PlayerRelationship.Enemy && a.Info.HasTraitInfo<PwHuntPreyInfo>();

		internal static int OriginalDistance(WVec delta)
		{
			var x = Math.Abs(delta.X) / WorldUnitsPerOriginalPixel;
			var y = Math.Abs(delta.Y) / WorldUnitsPerOriginalPixel;
			return Math.Max(x, y) + Math.Min(x, y) / 4;
		}

		void INotifyIdle.TickIdle(Actor self)
		{
			if (!Hunting || IsTraitDisabled || PwHold.IsHolding(self)
				|| (!self.IsIdle && self.CurrentActivity is not FlyIdle { NextActivity: null }))
				return;

			// A campaign party waits after the last leg, then searches once
			// before resuming the normal actor-staggered scan interval.
			if (firstSearch.HasValue)
			{
				if (firstSearch < 0)
					firstSearch = self.World.WorldTick + Info.CampaignSearchDelay;
				if (self.World.WorldTick < firstSearch)
					return;

				firstSearch = null;
			}
			else if ((self.World.WorldTick + self.ActorID) % Info.ScanInterval != 0)
				return;

			var attacks = self.TraitsImplementing<AttackBase>().Where(a => !a.IsTraitDisabled && !a.IsTraitPaused).ToArray();
			if (attacks.Length == 0)
				return;

			var now = self.World.WorldTick;
			var eater = self.TraitOrDefault<PwMeatEater>();
			if (prey != null && IsEnemyWildlife(self, prey))
				givenUp[prey] = now + Info.GiveUpTicks;
			if (fetching != null && (PwItemUser.CanPickUp(self, fetching) || eater?.CanFindMeat(fetching) == true))
				givenUp[fetching] = now + Info.GiveUpTicks;
			prey = fetching = null;

			foreach (var a in givenUp.Where(g => g.Value <= now || g.Key.IsDead).Select(g => g.Key).ToList())
				givenUp.Remove(a);

			// The pickup search measures the maximum axis distance between cell origins.
			var canUseItems = self.Info.HasTraitInfo<PwItemUserInfo>();
			if (canUseItems || eater != null)
			{
				var center = self.World.Map.CenterOfCell(self.Location);
				var span = new WVec(1024 * PickupRadius, 1024 * PickupRadius, 0);
				fetching = self.World.ActorMap.ActorsInBox(center - span, center + span)
					.Where(a => !givenUp.ContainsKey(a) && (eater?.CanFindMeat(a) == true
						|| canUseItems && PwItemUser.CanPickUp(self, a) && !a.Trait<PwItem>().IsClaimedByOther(self)))
					.OrderBy(a => (a.CenterPosition - center).HorizontalLengthSquared).ThenBy(a => a.ActorID)
					.FirstOrDefault();
				if (fetching != null)
				{
					self.QueueActivity(PwMeatEater.IsMeat(fetching) ? new PickUpMeat(self, fetching) : new PickUpItem(self, fetching));
					return;
				}
			}

			var position = self.CenterPosition;
			var radius = Info.Radius.Length / WorldUnitsPerOriginalPixel;
			var reach = Info.Radius.Length + WorldUnitsPerOriginalPixel - 1;
			var box = new WVec(reach, reach, 0);
			prey = self.World.ActorMap.ActorsInBox(position - box, position + box)
				.Where(a => IsEnemyWildlife(self, a) && !givenUp.ContainsKey(a))
				.Select(a => (Actor: a, Distance: OriginalDistance(a.CenterPosition - position)))
				.Where(p => p.Distance <= radius && p.Actor.CanBeViewedByPlayer(self.Owner)
					&& attacks.Any(ab => ab.HasAnyValidWeapons(Target.FromActor(p.Actor))))
				.OrderBy(p => p.Actor.Info.TraitInfo<PwHuntPreyInfo>().Priority)
				.ThenBy(p => p.Distance).ThenBy(p => p.Actor.ActorID)
				.Select(p => p.Actor)
				.FirstOrDefault();

			if (prey == null)
				return;

			var target = Target.FromActor(prey);
			var attack = attacks.First(ab => ab.HasAnyValidWeapons(target));
			if (attack is PwMeleeAttack melee)
				self.QueueActivity(melee.Hunt(self, target));
			else
				attack.AttackTarget(target, AttackSource.Default, true, true);
		}
	}
}
