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
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("The named campaign hero's tooltip, overhead label and starting portrait level.")]
	public class PwCampaignHeroInfo : TooltipInfo
	{
		[Desc("Name offset in UI pixels from the top decoration anchor.")]
		public readonly int2 LabelOffset = int2.Zero;

		public readonly int StartingLevel = 1;

		[Desc("Hide the placed attack and armor modifiers in this hero's selection panel.")]
		public readonly bool HidePlacedBonuses = false;

		[Desc("Initial mana from the mission's placed unit record. Omit to keep the ordinary starting amount.")]
		public readonly int? StartingMana;

		public override object Create(ActorInitializer init) => new PwCampaignHero(init.Self, this);
	}

	public class PwCampaignHero : Tooltip, IRenderAnnotations
	{
		public readonly int StartingLevel;
		bool initialized;

		public PwCampaignHero(Actor self, PwCampaignHeroInfo info)
			: base(self, info)
		{
			StartingLevel = info.StartingLevel;
		}

		protected override void TraitEnabled(Actor self)
		{
			if (!initialized && Info is PwCampaignHeroInfo { StartingMana: int mana })
				self.Trait<PwMana>().SetShare(0, mana);

			initialized = true;
		}

		internal static PwCampaignHero For(Actor actor) =>
			actor.TraitOrDefault<PwCampaignHero>() is { IsTraitDisabled: false } hero ? hero : null;

		internal static bool CanLabel(Actor self) =>
			!self.IsDead && self.IsInWorld && Ui.WidgetsVisible && !self.World.FogObscures(self);

		// UITextRenderable always draws a one-pixel outline, even for transparent contrast colors.
		sealed class HeroLabel(SpriteFont font, WPos pos, int2 origin, string text, int zOffset = 0)
			: IRenderable, IFinalizedRenderable
		{
			public WPos Pos => pos;
			public int ZOffset => zOffset;
			public bool IsDecoration => true;
			public IRenderable WithZOffset(int offset) => new HeroLabel(font, pos, origin, text, offset);
			public IRenderable OffsetBy(in WVec vec) => new HeroLabel(font, pos + vec, origin, text, zOffset);
			public IRenderable AsDecoration() => this;
			public IFinalizedRenderable PrepareRender(WorldRenderer wr) => this;
			public void Render(WorldRenderer wr) => font.DrawText(text, origin.ToVector2(), Color.White);
			public void RenderDebugGeometry(WorldRenderer wr) { }
			public Rectangle ScreenBounds(WorldRenderer wr) => Rectangle.Empty;
		}

		internal static IRenderable Label(Actor self, WorldRenderer wr, string text, int2 offset)
		{
			var font = Game.Renderer.Fonts["Small"];
			var top = self.Trait<ISelectionDecorations>().GetDecorationOrigin(self, wr, "Top", int2.Zero);
			var size = font.Measure(text);
			var origin = top + offset - new int2(size.X / 2, size.Y);
			return new HeroLabel(font, self.CenterPosition, origin, text);
		}

		IEnumerable<IRenderable> IRenderAnnotations.RenderAnnotations(Actor self, WorldRenderer wr)
		{
			if (!IsTraitDisabled && CanLabel(self))
				yield return Label(self, wr, FluentProvider.GetMessage(Info.Name), ((PwCampaignHeroInfo)Info).LabelOffset);
		}

		bool IRenderAnnotations.SpatiallyPartitionable => true;
	}

	[Desc("Label a verified story actor with the one speaker shared by the configured exchanges.")]
	public sealed class PwCampaignSpeakerInfo : TraitInfo
	{
		[FieldLoader.Require] public readonly string Mission;
		[FieldLoader.Require] public readonly string MapUid;
		[Desc("Revision that stores the first speaker separately from each exchange.")]
		public readonly string SplitSpeakerMapUid;
		[FieldLoader.Require] public readonly string PlacedActor;
		[FieldLoader.Require] public readonly string Owner;
		[FieldLoader.Require] public readonly ImmutableArray<string> Exchanges = [];

		[Desc("Name offset in UI pixels from the top decoration anchor.")]
		public readonly int2 LabelOffset = int2.Zero;

		public override object Create(ActorInitializer init) => new PwCampaignSpeaker(this);
	}

	public sealed class PwCampaignSpeaker(PwCampaignSpeakerInfo info) : IRenderAnnotations
	{
		string label;

		// The same character can speak in different positions within each multiline exchange.
		internal static string SharedSpeaker(IEnumerable<string> exchanges)
		{
			HashSet<string> common = null;
			var count = 0;
			foreach (var exchange in exchanges)
			{
				var names = exchange.Split('\n').Select(line => line.Trim())
					.Where(line => line.EndsWith(" -", StringComparison.Ordinal))
					.Select(line => line[..^2].Trim()).Where(name => name.Length is > 0 and < 40);
				if (common == null)
					common = new HashSet<string>(names, StringComparer.Ordinal);
				else
					common.IntersectWith(names);

				if (common.Count == 0)
					return "";

				count++;
			}

			return count >= 2 && common.Count == 1 ? common.Single() : "";
		}

		internal static string ReadExchange(string key, bool split)
		{
			const string Prefix = "transmission-";
			if (!FluentProvider.TryGetMessage(key, out var text) || string.IsNullOrWhiteSpace(text))
				return "";

			if (!split)
				return text;

			if (!key.StartsWith(Prefix, StringComparison.Ordinal) ||
				!FluentProvider.TryGetMessage("speaker-" + key[Prefix.Length..], out var speaker) ||
				string.IsNullOrWhiteSpace(speaker) || speaker.Any(char.IsControl))
				return "";

			return $"{speaker} -\n{text}";
		}

		internal static string LocalizeSpeaker(string mission, string mapUid, string speaker)
		{
			if (string.IsNullOrWhiteSpace(speaker) || string.IsNullOrWhiteSpace(mapUid) || string.IsNullOrWhiteSpace(mission))
				return speaker;

			// Only the mod can translate the speaker identified by the map exchanges.
			var mod = MapCache.UnknownMap;
			var key = $"pw-briefing-{mission}";
			if (!PwBriefingInfo.MatchesMap(key, mapUid) ||
				!mod.TryGetMessage(key + ".source-label", out var source) || source != speaker ||
				!mod.TryGetMessage(key + ".speaker-label", out var name) || string.IsNullOrWhiteSpace(name) ||
				name.Length >= 40 || name.Trim() != name || name.Any(char.IsControl))
				return speaker;

			return name;
		}

		IEnumerable<IRenderable> IRenderAnnotations.RenderAnnotations(Actor self, WorldRenderer wr)
		{
			var map = self.World.Map;
			var split = !string.IsNullOrEmpty(info.SplitSpeakerMapUid) && map.Uid == info.SplitSpeakerMapUid;
			if ((!split && map.Uid != info.MapUid) || Path.GetFileName(map.Package?.Name.TrimEnd('/', '\\')) != info.Mission ||
				self.Owner.InternalName != info.Owner || !PwCampaignHero.CanLabel(self) ||
				self.World.WorldActor.TraitOrDefault<SpawnMapActors>()?.Actors.GetValueOrDefault(info.PlacedActor) != self)
				yield break;

			if (label == null)
			{
				var speaker = SharedSpeaker(info.Exchanges.Distinct().Select(key => ReadExchange(key, split)));
				label = LocalizeSpeaker(info.Mission, map.Uid, speaker);
			}

			if (label.Length != 0)
				yield return PwCampaignHero.Label(self, wr, label, info.LabelOffset);
		}

		bool IRenderAnnotations.SpatiallyPartitionable => true;
	}

	[Desc("Mana for abilities and spells (.chr stat 4: the Chief's 100, an Elf's 100 or 200), refilling over time; ",
		"researched mana (PwUpgrade.Mana: Study Mana Potion Secret) raises the most it holds.")]
	public class PwManaInfo : TraitInfo
	{
		public readonly int Max = 100;

		[Desc("Mana regained every RegenInterval ticks: as the original, 1 every 16 ticks for every unit with mana, up to ",
			"its most (Pw.exe 0x46090a, on game ticks whose counter is a multiple of 16).")]
		public readonly int RegenAmount = 1;

		public readonly int RegenInterval = PwTime.Ticks(16);

		public override object Create(ActorInitializer init) { return new PwMana(init.Self, this); }
	}

	public class PwMana : ITick
	{
		readonly Actor self;
		readonly PwManaInfo info;
		int powerBonus;

		public PwMana(Actor self, PwManaInfo info)
		{
			this.self = self;
			this.info = info;
			Mana = info.Max;
		}

		public int Mana { get; private set; }
		public int Max => info.Max + PwUpgrades.Bonus(self, u => u.Mana) + powerBonus;

		public void Give(int amount) => Mana = Math.Min(Max, Mana + amount);

		internal void ApplyPowerCheat()
		{
			if (Max == 0)
				return;

			powerBonus += 100;
			Mana += 100;
		}

		// A share of its most, in percent (a unit Resurrect raises), and an amount besides (the tests).
		public void SetShare(int percent, int extra = 0) => Mana = Math.Min(Max, Max * percent / 100 + extra);

		public bool Spend(int amount)
		{
			if (Mana < amount)
				return false;

			Mana -= amount;
			return true;
		}

		void ITick.Tick(Actor self)
		{
			if (Mana >= Max || self.World.WorldTick % info.RegenInterval != 0)
				return;

			Give(info.RegenAmount);
		}
	}

	[Desc("Spreads mana (the ManaSpread: .chr 0x1f8 bit 0x4, and its name; the range and interval are the mod's): every Interval ",
		"ticks, transfer Amount from the source to each allied caster in Range.")]
	public class PwManaAuraInfo : TraitInfo, Requires<PwManaInfo>
	{
		public readonly WDist Range = WDist.FromCells(4);

		public readonly int Amount = 1;

		public readonly int Interval = PwTime.Ticks(8);

		public override object Create(ActorInitializer init) { return new PwManaAura(this); }
	}

	public class PwManaAura : ITick
	{
		readonly PwManaAuraInfo info;
		int ticks;

		public PwManaAura(PwManaAuraInfo info)
		{
			this.info = info;
		}

		void ITick.Tick(Actor self)
		{
			if (++ticks < info.Interval)
				return;

			ticks = 0;
			// Mana fill (slot 20, Pw.exe 0x4785d3-0x47861f) transfers only into missing mana.
			var source = self.Trait<PwMana>();
			foreach (var a in self.World.FindActorsInCircle(self.CenterPosition, info.Range))
			{
				if (a == self || a.IsDead || !a.Owner.IsAlliedWith(self.Owner) || a.TraitOrDefault<PwMana>() is not { } target)
					continue;

				var amount = Math.Min(info.Amount, target.Max - target.Mana);
				if (amount > 0 && source.Spend(amount))
					target.Give(amount);
			}
		}
	}

	[Desc("The Chief's Fall out (JW2_11 Fall out.maz): aimed at an enemy unit, it wears the target's life down to 1 ",
		"(PwFallOutVictim). Costs Cost mana; usable once the upgrade Upgrade is researched.")]
	public class PwFallOutInfo : TraitInfo, Requires<PwManaInfo>
	{
		public readonly int Cost = 80;

		public readonly WDist Range = WDist.FromCells(6);

		[Desc("Upgrade level that unlocks it (Improve Fall out for Chief).")]
		public readonly string Upgrade = "primitive-upgrade-fall-out-for-chief-1";

		[Desc("Image whose icon sequence is the button.")]
		public readonly string Image = "ability-fall-out";

		public readonly string Sound = "spell-fall-out-0.wav";

		[Desc("Caster art and sequence played when Fall out is cast (record 0's 11 caster frames).")]
		public readonly string CastImage = "spell-fall-out";

		[SequenceReference(nameof(CastImage))]
		public readonly string CastSequence = "cast";

		[VoiceReference]
		public readonly string Voice = "Action";

		public override object Create(ActorInitializer init) { return new PwFallOut(this); }
	}

	public class PwFallOut : IResolveOrder, IOrderVoice
	{
		public const string OrderID = "PwFallOut";

		public readonly PwFallOutInfo Info;

		public PwFallOut(PwFallOutInfo info)
		{
			Info = info;
		}

		public bool IsUnlocked(Actor self) =>
			self.Owner.PlayerActor.TraitOrDefault<PwUpgrades>()?.IsResearched(Info.Upgrade) ?? false;

		public bool IsReady(Actor self) => IsUnlocked(self) && self.Trait<PwMana>().Mana >= Info.Cost;

		public static bool CanTarget(Actor self, Actor target) =>
			target != null && !target.IsDead && target.IsInWorld && target.Info.HasTraitInfo<PwFallOutVictimInfo>()
			&& self.Owner.RelationshipWith(target.Owner) != PlayerRelationship.Ally;

		string IOrderVoice.VoicePhraseForOrder(Actor self, Order order)
		{
			return order.OrderString == OrderID ? Info.Voice : null;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString == OrderID && order.Target.Type == TargetType.Actor && CanTarget(self, order.Target.Actor) && IsReady(self))
				self.QueueActivity(order.Queued, new CastFallOut(self, order.Target.Actor));
		}
	}

	[Desc("Can be struck by Fall out: loses Damage HP every Interval ticks until it has 1 left, showing Condition meanwhile.")]
	public class PwFallOutVictimInfo : TraitInfo, Requires<IHealthInfo>
	{
		public readonly int Damage = 1;
		public readonly int Interval = PwTime.Ticks(1);

		[GrantedConditionReference]
		public readonly string Condition = "fallout";

		public override object Create(ActorInitializer init) { return new PwFallOutVictim(init.Self, this); }
	}

	public class PwFallOutVictim : ITick
	{
		readonly PwFallOutVictimInfo info;
		readonly IHealth health;
		int token = Actor.InvalidConditionToken;
		int ticks;

		public PwFallOutVictim(Actor self, PwFallOutVictimInfo info)
		{
			this.info = info;
			health = self.Trait<IHealth>();
		}

		public bool Active => token != Actor.InvalidConditionToken;

		public void Strike(Actor self)
		{
			if (!Active && health.HP > 1)
				token = self.GrantCondition(info.Condition);
		}

		void ITick.Tick(Actor self)
		{
			if (!Active || ++ticks < info.Interval)
				return;

			ticks = 0;
			if (health.HP > 1)
				self.InflictDamage(self, new Damage(Math.Min(info.Damage, health.HP - 1)));

			if (health.HP <= 1)
				token = self.RevokeCondition(token);
		}
	}
}
