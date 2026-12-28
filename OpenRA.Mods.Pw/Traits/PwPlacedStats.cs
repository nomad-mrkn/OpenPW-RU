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
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	// The campaign installer reads these from the unit's OBC slot (docs/formats/map.md).
	public class PwStatsInit : CompositeActorInit, ISingleInstanceInit
	{
		[Desc("Maximum hit points for this unit. Zero keeps the actor type's health settings.")]
		public readonly int MaxHP;

		[Desc("Starting pixel inside the campaign cell for ground units. Legacy maps use the cell center.")]
		public readonly int2 Pixel = new(16, 16);

		[Desc("Starting hit points when MaxHP is set. Zero starts at full health.")]
		public readonly int HP;

		[Desc("Initial zero-based level. The placed attack and armour already include its stat gains.")]
		public readonly int Level;

		[Desc("Added to its attack.")]
		public readonly int Attack;

		[Desc("Added to its armour.")]
		public readonly int Armor;

		[Desc("Explicit damage percentage used by older maps.")]
		public readonly int Damage = 100;
	}

	[Desc("Gives placed units their own hit points, attack and armour.")]
	public class PwPlacedStatsInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) { return new PwPlacedStats(init.GetOrDefault<PwStatsInit>()); }
	}

	public class PwPlacedStats : IPwStatBonus, IDamageModifier, INotifyCreated, INotifyDamage, ISync
	{
		readonly int attack, armor, damage, maxHP, hp;
		readonly WVec initialOffset;
		internal int PlacedAttack => attack;
		internal int PlacedArmor => armor;

		[VerifySync]
		int powerAttack;

		[VerifySync]
		int powerArmor;

		[VerifySync]
		int excessHP;

		internal static int HealthLimit(Actor actor, IHealth health) =>
			health == null ? 0 : health.MaxHP - (actor.TraitOrDefault<PwPlacedStats>()?.excessHP ?? 0);

		public PwPlacedStats(PwStatsInit init)
		{
			if (init == null)
			{
				damage = 100;
				return;
			}

			if (init.Pixel.X is < 0 or >= 32 || init.Pixel.Y is < 0 or >= 32)
				throw new YamlException($"Unit pixel {init.Pixel} lies outside its starting cell.");

			initialOffset = new WVec((init.Pixel.X - 16) * 32, (init.Pixel.Y - 16) * 32, 0);
			attack = init.Attack;
			armor = init.Armor;
			damage = init.Damage > 0 ? init.Damage : 100;
			maxHP = init.MaxHP;
			hp = init.HP;
		}

		// Health exposes no public setters. Change only this instance, without editing the
		// HealthInfo shared by units of the same type or firing damage events at creation.
		[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<MaxHP>k__BackingField")]
		static extern ref int Maximum(Health health);

		[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<HP>k__BackingField")]
		static extern ref int Current(Health health);

		[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<DisplayHP>k__BackingField")]
		static extern ref int Displayed(Health health);

		internal static void SetInitialHP(Health health, int value) =>
			Current(health) = Displayed(health) = value;

		void INotifyCreated.Created(Actor self)
		{
			// Keep the occupied cell. CenterPositionInit would queue a walk to its center.
			if (initialOffset != WVec.Zero && self.TraitOrDefault<Mobile>() is { } mobile)
				mobile.SetCenterPosition(self, self.World.Map.CenterOfCell(self.Location) + initialOffset);

			if (maxHP <= 0 || self.TraitOrDefault<Health>() is not { } health)
				return;

			// Some placements start above the normal cap. Health clamps every hit to MaxHP.
			excessHP = hp > maxHP ? hp - maxHP : 0;
			Maximum(health) = maxHP + excessHP;
			SetInitialHP(health, hp > 0 ? hp : maxHP);
		}

		void INotifyDamage.Damaged(Actor self, AttackInfo info)
		{
			if (excessHP == 0)
				return;

			// Spend the excess once. Healing can only restore the normal cap.
			var health = self.Trait<Health>();
			var limit = health.MaxHP - excessHP;
			excessHP = Math.Max(0, health.HP - limit);
			Maximum(health) = limit + excessHP;
			info.DamageState = health.DamageState;
		}

		internal void ApplyPowerCheat(Actor actor)
		{
			var levels = actor.TraitOrDefault<PwLevels>();
			var oldAttack = levels?.AttackBonus ?? 0;
			var oldArmor = levels?.ArmorBonus ?? 0;
			levels?.SetMaximumLevel();
			powerAttack += 100 + oldAttack - (levels?.AttackBonus ?? 0);
			powerArmor += 100 + oldArmor - (levels?.ArmorBonus ?? 0);
			if (actor.TraitOrDefault<Health>() is { } health)
			{
				Maximum(health) += 100;
				health.InflictDamage(actor, actor, new Damage(-100), true);
			}

			actor.TraitOrDefault<PwMana>()?.ApplyPowerCheat();
		}

		int IPwStatBonus.AttackBonus => attack + powerAttack;

		int IPwStatBonus.ArmorBonus => armor + powerArmor;

		int IDamageModifier.GetDamageModifier(Actor attacker, Damage damage)
		{
			// Preserve one-point hits on older maps with explicit damage percentages.
			return damage.Value > 0 ? Math.Max(this.damage, 1 + 99 / damage.Value) : this.damage;
		}
	}
}
