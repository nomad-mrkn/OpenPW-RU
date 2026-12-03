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
using System.Reflection;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	// A campaign unit's own stats (OBC +0x18 hit points, +0x1c attack, +0x20 armour; docs/formats/map.md), as the
	// installer writes them: what they add to its type's, and its type's hit points against its own.
	public class PwStatsInit : CompositeActorInit, ISingleInstanceInit
	{
		[Desc("Added to its attack.")]
		public readonly int Attack;

		[Desc("Added to its armour.")]
		public readonly int Armor;

		[Desc("Percent of the damage it takes: its type's hit points x 100 / its own.")]
		public readonly int Damage = 100;
	}

	[Desc("Placed units with stats of their own (the campaign's story units: A-tamantar, 800 hit points as a Wizard): ",
		"their attack and armour differ from their type's by PwStatsInit's, and as their hit points are their type's, ",
		"they take damage in proportion to what they should have.")]
	public class PwPlacedStatsInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) { return new PwPlacedStats(init.GetOrDefault<PwStatsInit>()); }
	}

	public class PwPlacedStats : IPwStatBonus, IDamageModifier, ISync
	{
		// The pinned Health trait exposes no setter for the ceiling used by healing and repair.
		static readonly FieldInfo MaxHP = typeof(Health).GetField("<MaxHP>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
			?? throw new InvalidOperationException("Health.MaxHP backing field not found. Update PwPlacedStats for this engine.");

		readonly int attack, armor, damage;
		[VerifySync] int powerAttack;
		[VerifySync] int powerArmor;

		public PwPlacedStats(PwStatsInit init)
		{
			if (init == null)
			{
				damage = 100;
				return;
			}

			attack = init.Attack;
			armor = init.Armor;
			damage = init.Damage > 0 ? init.Damage : 100;
		}

		internal void ApplyPowerCheat(Actor actor)
		{
			var levels = actor.TraitOrDefault<PwLevels>();
			var oldAttack = levels?.AttackBonus ?? 0;
			var oldArmor = levels?.ArmorBonus ?? 0;
			levels?.ApplyPowerCheat();
			powerAttack += 100 + oldAttack - (levels?.AttackBonus ?? 0);
			powerArmor += 100 + oldArmor - (levels?.ArmorBonus ?? 0);
			if (actor.TraitOrDefault<Health>() is { } health)
			{
				MaxHP.SetValue(health, health.MaxHP + 100);
				health.InflictDamage(actor, actor, new Damage(-100), true);
			}

			actor.TraitOrDefault<PwMana>()?.ApplyPowerCheat();
		}

		int IPwStatBonus.AttackBonus => attack + powerAttack;

		int IPwStatBonus.ArmorBonus => armor + powerArmor;

		int IDamageModifier.GetDamageModifier(Actor attacker, Damage damage) => this.damage;
	}
}
