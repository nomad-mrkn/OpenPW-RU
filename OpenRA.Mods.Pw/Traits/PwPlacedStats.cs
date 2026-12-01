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

	public class PwPlacedStats : IPwStatBonus, IDamageModifier
	{
		readonly int attack, armor, damage;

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

		int IPwStatBonus.AttackBonus => attack;

		int IPwStatBonus.ArmorBonus => armor;

		int IDamageModifier.GetDamageModifier(Actor attacker, Damage damage) => this.damage;
	}
}
