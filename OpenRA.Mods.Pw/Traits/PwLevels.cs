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
using System.Linq;
using OpenRA.Mods.Common.Effects;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	// Flat attack and armour added to an actor (levels, upgrades), on top of its weapon damage and PwArmor.
	public interface IPwStatBonus
	{
		int AttackBonus { get; }
		int ArmorBonus { get; }
	}

	// Exact range added to an actor's weapon in original pixels (levels, upgrades).
	public interface IPwRangeBonus
	{
		int RangeBonusPixels { get; }
	}

	[Desc("Levels 0-9 (docs/game/rules.md, Pw.exe FUN_00458adc): a kill gives experience, every XpPerLevel experience is a ",
		"level. Attack and armour grow evenly to their caps by level 9; Level.lvt adds a shorter attack delay, range and ",
		"spell power.")]
	public class PwLevelsInfo : TraitInfo
	{
		[Desc("Experience per level (.chr 0x1e8).")]
		public readonly int XpPerLevel = 10;

		public readonly int MaxLevel = 9;

		[Desc("Attack gained by MaxLevel: cap minus base (.chr 0x16c - 0x158).")]
		public readonly int AttackGain = 0;

		[Desc("Armour gained by MaxLevel: cap minus base (.chr 0x170 - 0x15c).")]
		public readonly int ArmorGain = 0;

		[Desc("The attack delay part of the weapons' ReloadDelay (.chr 0x13cc), which DelayReduction shortens.")]
		public readonly int AttackDelay = 0;

		[Desc("Per level 0-9: % taken off AttackDelay (Level.lvt row 0).")]
		public readonly int[] DelayReduction = Array.Empty<int>();

		[Desc("Per level 0-9: attack range bonus in pixels (Level.lvt row 1).")]
		public readonly int[] RangeBonus = Array.Empty<int>();

		[Desc("Per level 0-9: % added to the effect of its spells (Level.lvt row 2; C, Pw.exe 0x478db8).")]
		public readonly int[] SpellPower = Array.Empty<int>();

		[Desc("Played over the unit when it gains a level (the original's Level Up art, JW2_11 record 23).")]
		public readonly string LevelUpImage = "spell-level-up";

		[SequenceReference(nameof(LevelUpImage))]
		public readonly string LevelUpSequence = "effect";

		[PaletteReference]
		public readonly string LevelUpPalette = "effect";

		[Desc("Sound played where the unit gains a level.")]
		public readonly string LevelUpSound = "spell-level-up-0.wav";

		public override object Create(ActorInitializer init) { return new PwLevels(init, this); }
	}

	public class PwLevels : IPwStatBonus, IPwRangeBonus, IReloadModifier, IRangeModifier, ITransformActorInitModifier
	{
		readonly PwLevelsInfo info;
		readonly int placedLevel;
		readonly Actor self;
		Armament[] armaments;

		public int Level { get; private set; }

		// The level as players see it: the data counts levels 0-9, the original shows them as 1-10 (its help file, Levelup.htm).
		public static int Shown(int level) => level + 1;
		public int DisplayLevel => placedLevel > 0 ? Shown(Level) :
			Math.Min(Shown(info.MaxLevel), Level + (PwCampaignHero.For(self)?.StartingLevel ?? 1));
		public int Experience { get; private set; }

		internal void SetMaximumLevel()
		{
			Level = info.MaxLevel;
			Experience = 0;
		}

		// Experience per level, less the player's "Reduce Level Up Exp." upgrade.
		public int ExperiencePerLevel => Math.Max(1, info.XpPerLevel - PwUpgrades.Bonus(self, u => u.LevelCost));

		public PwLevels(ActorInitializer init, PwLevelsInfo info)
		{
			self = init.Self;
			this.info = info;

			placedLevel = Math.Clamp(init.GetOrDefault<PwStatsInit>()?.Level ?? 0, 0, info.MaxLevel);

			// Carried over when the unit becomes another type (an item picked up).
			Level = init.GetValue<PwLevelInit, int>(placedLevel);
			Experience = init.GetValue<PwExperienceInit, int>(0);
		}

		void ITransformActorInitModifier.ModifyTransformActorInit(Actor self, TypeDictionary init)
		{
			init.Add(new PwLevelInit(Level));
			init.Add(new PwExperienceInit(Experience));
		}

		// Cumulative even shares: gain(L) = ⌊d·(L+1)/9⌋ − ⌊d·L/9⌋ per level, so ⌊d·L/9⌋ in all.
		// OBC attack and armour already include all gains up to the placed level.
		int Share(int total) => total * Level / info.MaxLevel - total * placedLevel / info.MaxLevel;

		public int AttackBonus => Share(info.AttackGain);

		// Percent added to its spells' effect at its level.
		public int SpellPower => At(info.SpellPower, Level);
		public int ArmorBonus => Share(info.ArmorGain);
		int IPwRangeBonus.RangeBonusPixels => At(info.RangeBonus, Level);

		static int At(int[] table, int level) => level < table.Length ? table[level] : 0;

		public void GiveExperience(int amount)
		{
			if (amount <= 0 || Level >= info.MaxLevel)
				return;

			var previousLevel = Level;
			Experience += amount;
			while (Level < info.MaxLevel && Experience >= ExperiencePerLevel)
			{
				Experience -= ExperiencePerLevel;
				Level++;
			}

			// No experience past the top level: what is left over from the last level-up goes too.
			if (Level >= info.MaxLevel)
				Experience = 0;

			if (Level == previousLevel)
				return;

			// Only where the viewer can see the unit: not under fog, not an enemy's invisible unit.
			var viewer = self.World.RenderPlayer;
			if (viewer != null && !self.CanBeViewedByPlayer(viewer))
				return;

			if (!string.IsNullOrEmpty(info.LevelUpSound))
				Game.Sound.Play(SoundType.World, info.LevelUpSound, self.CenterPosition);

			if (!string.IsNullOrEmpty(info.LevelUpImage))
				self.World.AddFrameEndTask(w => w.Add(new SpriteEffect(self, w, info.LevelUpImage, info.LevelUpSequence, info.LevelUpPalette)));
		}

		Armament[] Armaments => armaments ??= self.TraitsImplementing<Armament>().ToArray();

		int IReloadModifier.GetReloadModifier()
		{
			var reduction = At(info.DelayReduction, Level);
			var reload = Armaments.FirstOrDefault()?.Weapon.ReloadDelay ?? 0;
			if (reduction == 0 || reload <= 0)
				return 100;

			// The reduction is a percentage of the original attack delay (.chr 0x13cc), a whole number
			// of original ticks. Round the percentage modifier up so Armament's integer percentage
			// never shortens the reload below that exact world-tick count.
			var delay = Math.Min(info.AttackDelay, reload);
			var originalDelay = delay / PwTime.TicksPerOriginal;
			var shortenedOriginal = originalDelay - originalDelay * reduction / 100;
			var shortened = reload - (delay - shortenedOriginal * PwTime.TicksPerOriginal);
			return Math.Max(1, (shortened * 100 + reload - 1) / reload);
		}

		int IRangeModifier.GetRangeModifier()
		{
			var bonus = At(info.RangeBonus, Level);
			var range = Armaments.FirstOrDefault()?.Weapon.Range.Length ?? 0;
			if (bonus == 0 || range <= 0)
				return 100;

			return (range + bonus * 32) * 100 / range;
		}
	}

	public class PwLevelInit : ValueActorInit<int>, ISingleInstanceInit
	{
		public PwLevelInit(int value)
			: base(value) { }
	}

	public class PwExperienceInit : ValueActorInit<int>, ISingleInstanceInit
	{
		public PwExperienceInit(int value)
			: base(value) { }
	}

	[Desc("A kill of this actor gives its killer experience (Pw.exe FUN_00458adc): its population (.chr 0x184), unless ",
		"the killer is an ally.")]
	public class PwGivesExperienceInfo : TraitInfo
	{
		[Desc("Experience given. -1 uses the UsesPopulation amount.")]
		public readonly int Experience = -1;

		public override object Create(ActorInitializer init) { return new PwGivesExperience(this); }
	}

	public class PwGivesExperience : INotifyKilled
	{
		readonly PwGivesExperienceInfo info;

		public PwGivesExperience(PwGivesExperienceInfo info)
		{
			this.info = info;
		}

		void INotifyKilled.Killed(Actor self, AttackInfo e)
		{
			var killer = e.Attacker;
			if (killer == null || killer.Disposed || killer.Owner.IsAlliedWith(self.Owner))
				return;

			var amount = info.Experience >= 0 ? info.Experience : self.Info.TraitInfoOrDefault<UsesPopulationInfo>()?.Amount ?? 0;
			killer.TraitOrDefault<PwLevels>()?.GiveExperience(amount);
		}
	}
}
