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
using System.Globalization;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Traits.Render;
using OpenRA.Mods.Pw.Warheads;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// The original panel uses numeric resources below the portrait and two rows of group icons.
	public class SelectionPanelLogic : ChromeLogic
	{
		const int MaxIcons = 24;
		static readonly Color HealthGood = Color.FromArgb(0, 255, 0);
		static readonly Color HealthHurt = Color.FromArgb(247, 243, 0);
		static readonly Color HealthLow = Color.FromArgb(255, 0, 0);

		readonly World world;
		readonly ModData modData;
		static readonly HotkeyReference NoKey = new();
		readonly WorldRenderer worldRenderer;
		readonly Widget panel;
		InterfaceBarWidget bar;
		PwTrainingStrip training;
		readonly SelectionPortraitWidget portrait;
		readonly ButtonWidget portraitButton;
		readonly LabelWithTooltipWidget healing;
		readonly SlotButtonWidget healButton;
		readonly StretchedImageWidget levelBadge;
		readonly LabelWithTooltipWidget name, hp, mp, level, experience, supply, meatAmount, morale, detector;
		readonly LabelWithTooltipWidget attack, attackBonus, armor, armorBonus;
		readonly SelectionConstructionWidget progress;
		readonly StretchedImageWidget meatIcon;
		readonly ButtonWidget meatButton;
		readonly ButtonWidget[] icons;
		Actor[] shown = Array.Empty<Actor>();

		[ObjectCreator.UseCtor]
		public SelectionPanelLogic(Widget widget, World world, WorldRenderer worldRenderer, ModData modData)
		{
			this.world = world;
			this.modData = modData;
			this.worldRenderer = worldRenderer;
			panel = widget;
			portrait = widget.Get<SelectionPortraitWidget>("PORTRAIT");
			portrait.GetSprite = () => null;
			levelBadge = widget.Get<StretchedImageWidget>("LEVEL_BADGE");
			portraitButton = widget.Get<ButtonWidget>("PORTRAIT_BUTTON");
			portraitButton.OnClick = CenterSelectedActor;
			healing = widget.Get<LabelWithTooltipWidget>("HEALING");
			healButton = widget.Get<SlotButtonWidget>("HEAL_BUTTON");
			name = widget.Get<LabelWithTooltipWidget>("NAME");
			hp = widget.Get<LabelWithTooltipWidget>("HEALTH_VALUE");
			mp = widget.Get<LabelWithTooltipWidget>("MANA_VALUE");
			level = widget.Get<LabelWithTooltipWidget>("LEVEL");
			experience = widget.Get<LabelWithTooltipWidget>("EXPERIENCE");
			attack = widget.Get<LabelWithTooltipWidget>("ATTACK");
			armor = widget.Get<LabelWithTooltipWidget>("ARMOR");
			attackBonus = widget.Get<LabelWithTooltipWidget>("ATTACK_BONUS");
			armorBonus = widget.Get<LabelWithTooltipWidget>("ARMOR_BONUS");
			supply = widget.Get<LabelWithTooltipWidget>("SUPPLY");
			meatAmount = widget.Get<LabelWithTooltipWidget>("MEAT");
			morale = widget.Get<LabelWithTooltipWidget>("MORALE");
			detector = widget.Get<LabelWithTooltipWidget>("DETECTOR");
			progress = widget.Get<SelectionConstructionWidget>("CONSTRUCTION");
			meatIcon = widget.Get<StretchedImageWidget>("MEAT_ICON");
			meatButton = widget.Get<ButtonWidget>("MEAT_BUTTON");
			var template = widget.Get<ButtonWidget>("UNIT_0");
			icons = new ButtonWidget[MaxIcons];
			icons[0] = template;
			for (var i = 1; i < icons.Length; i++)
			{
				var icon = template.Clone();
				icon.Id = $"UNIT_{i}";
				icon.IsVisible = () => icon.Visible;
				foreach (var child in icon.Children)
					child.IsVisible = () => child.Visible;

				widget.AddChild(icon);
				icons[i] = icon;
			}

			for (var i = 0; i < icons.Length; i++)
			{
				var index = i;
				var icon = icons[i];
				icon.Get<SelectionPortraitWidget>("ICON").GetSprite = () => null;
				icon.OnClick = () =>
				{
					if (index < shown.Length && IsSelected(shown[index]))
						world.Selection.Combine(world, new[] { shown[index] }, false, true);
				};
			}
		}

		bool IsSelected(Actor actor) => actor.IsInWorld && !actor.IsDead && world.Selection.Contains(actor);

		void CenterSelectedActor()
		{
			var selected = world.Selection.Actors.Where(IsSelected).Take(2).ToArray();
			if (selected.Length == 1)
				worldRenderer.Viewport.Center(selected[0].CenterPosition);
		}

		static string Name(Actor actor)
		{
			var tooltip = PwCampaignHero.For(actor)?.Info ?? actor.Info.TraitInfos<TooltipInfo>().FirstOrDefault();
			return tooltip != null ? FluentProvider.GetMessage(tooltip.Name) : actor.Info.Name;
		}

		Sprite Sequence(Actor actor, string sequence)
		{
			var image = actor.Info.TraitInfoOrDefault<RenderSpritesInfo>()?.Image ?? actor.Info.Name;
			return world.Map.Sequences.HasSequence(image, sequence) ? world.Map.Sequences.GetSequence(image, sequence).GetSprite(0) : null;
		}

		static Color HealthColor(Actor actor, IHealth health)
		{
			if (actor.Info.HasTraitInfo<BuildingInfo>())
				return PwBuildingDamage.DamageBand(health) switch
				{
					0 => HealthGood,
					1 => HealthHurt,
					_ => HealthLow,
				};

			return health.HP * 3L > 2L * health.MaxHP ? HealthGood : health.HP * 3L > health.MaxHP ? HealthHurt : HealthLow;
		}

		static void SetLevel(StretchedImageWidget badge, PwLevels levels, SelectionPortraitWidget portrait, Sprite sprite,
			int portraitSize, int x, int y, int size)
		{
			badge.Visible = levels != null && sprite != null;
			if (!badge.Visible)
				return;

			// Keep the level value available on the widget and use it as the chrome region name.
			var label = badge.Get<LabelWidget>("VALUE");
			var value = levels.DisplayLevel.ToString(CultureInfo.InvariantCulture);
			label.GetText = () => value;
			badge.GetImageName = label.GetText;

			// SpriteWidget centers the fitted portrait in its bounds. Measure the badge from the art's origin.
			var bounds = portrait.Bounds;
			var scale = portrait.GetScale();
			var left = bounds.X + (bounds.Width - scale * sprite.Size.X) / 2;
			var top = bounds.Y + (bounds.Height - scale * sprite.Size.Y) / 2;
			var sx = scale * sprite.Size.X / portraitSize;
			var sy = scale * sprite.Size.Y / portraitSize;
			int X(int value) => (int)MathF.Round(left + value * sx, MidpointRounding.AwayFromZero);
			int Y(int value) => (int)MathF.Round(top + value * sy, MidpointRounding.AwayFromZero);
			var badgeLeft = X(x);
			var badgeTop = Y(y);
			badge.Bounds = new WidgetBounds(badgeLeft, badgeTop,
				X(x + size) - badgeLeft, Y(y + size) - badgeTop);
		}

		// The P01 guards keep their placement bonuses and the worker keeps its base attack
		// when the morale ring appears. Leave the combat multipliers out of those panel values.
		static int Attack(Actor actor)
		{
			var armament = actor.TraitsImplementing<Armament>().FirstOrDefault();
			var warhead = armament?.Weapon.Warheads.OfType<SubtractArmorDamageWarhead>().FirstOrDefault();
			if (warhead == null)
				return 0;

			var attack = warhead.Damage + actor.TraitsImplementing<IPwStatBonus>().Sum(b => b.AttackBonus);
			return OpenRA.Mods.Common.Util.ApplyPercentageModifiers(attack, actor.TraitsImplementing<IFirepowerModifier>()
				.Where(m => m is not FirepowerMultiplier f || f.Info.RequiresCondition?.Expression != "morale")
				.Select(m => m.GetFirepowerModifier()));
		}

		static int Armor(Actor actor)
		{
			var armor = actor.TraitsImplementing<PwArmor>().Sum(a => a.Value) + actor.TraitsImplementing<IPwStatBonus>().Sum(b => b.ArmorBonus);
			return OpenRA.Mods.Common.Util.ApplyPercentageModifiers(armor, actor.TraitsImplementing<PwArmorMultiplier>()
				.Where(m => m.Info.RequiresCondition?.Expression != "morale").Select(m => m.Modifier));
		}

		public override void Tick()
		{
			bar ??= Ui.Root.GetOrNull<InterfaceBarWidget>("INTERFACE_BAR");
			var selected = world.Selection.Actors.Where(a => a.IsInWorld && !a.IsDead).ToArray();

			// Bind and lay out both panels before choosing which stats fit this tick.
			if (bar != null && training == null && panel.Parent?.GetOrNull("TRAINING_PANEL") is { } root)
				training = new PwTrainingStrip(root, worldRenderer);

			var wide = training?.Refresh(world, panel, bar.SelectionArea, bar.Scale, TrainingSprite) == true;

			// The container stays visible (a hidden widget's logic doesn't tick); its contents come and go.
			if (selected.Length == 0)
			{
				HideSingle();
				Hide(icons);
				shown = [];
				return;
			}

			var r = panel.Bounds;
			var k = bar?.Scale ?? 1f;
			if (selected.Length == 1)
				ShowOne(selected[0], r.Width, k, wide);
			else
				ShowMany(selected, r.Width, k);
		}

		Sprite TrainingSprite(string name)
		{
			var actorInfo = world.Map.Rules.Actors[name];
			var image = actorInfo.TraitInfoOrDefault<RenderSpritesInfo>()?.Image ?? actorInfo.Name;
			var iconSequence = actorInfo.TraitInfo<BuildableInfo>().Icon;
			var sequences = world.Map.Sequences;
			return sequences.Images.Contains(image) && sequences.HasSequence(image, iconSequence)
				? sequences.GetSequence(image, iconSequence).GetSprite(0)
				: null;
		}

		static void Hide(IEnumerable<Widget> widgets)
		{
			foreach (var w in widgets)
				w.Visible = false;
		}

		void HideSingle()
		{
			portrait.Visible = portraitButton.Visible = levelBadge.Visible = false;
			name.Visible = hp.Visible = mp.Visible = level.Visible = experience.Visible = false;
			attack.Visible = attackBonus.Visible = armor.Visible = armorBonus.Visible = false;
			supply.Visible = progress.Visible = false;
			healing.Visible = healButton.Visible = false;
			healButton.Key = NoKey;
			meatAmount.Visible = meatIcon.Visible = meatButton.Visible = morale.Visible = detector.Visible = false;
		}

		void ShowOne(Actor actor, int width, float k, bool wide)
		{
			Hide(icons);
			HideSingle();
			shown = [];

			int Px(int n) => (int)MathF.Round(n * k);
			var font = k >= 1.4f ? "Regular" : k >= 1.15f ? "Small" : "Tiny";
			void Label(LabelWithTooltipWidget label, int x, int y, int w, string text, string tooltip)
			{
				label.Visible = true;
				label.Font = font;
				label.Bounds = new WidgetBounds(Px(x), Px(y), w, Px(10));
				SetStatText(label, text, tooltip);
			}

			portrait.Visible = portraitButton.Visible = true;
			portrait.Bounds = portraitButton.Bounds = new WidgetBounds(Px(2), Px(9), Px(50), Px(50));
			var health = actor.TraitOrDefault<IHealth>();
			var sprite = Sequence(actor, "portrait") ?? Sequence(actor, "icon");
			portrait.Bind(sprite, health);
			var levels = actor.TraitOrDefault<PwLevels>();
			SetLevel(levelBadge, levels, portrait, sprite, 50, 30, 30, 17);

			var title = Name(actor);
			var owner = actor.Owner;
			var description = owner.PlayerName == "Creeps" || owner.NonCombatant ? title : $"{title} ({owner.ResolvedPlayerName})";
			var tags = Tags(actor);
			foreach (var tag in tags)
				description += "\n" + FluentProvider.GetMessage($"tooltip-tag-{tag}");

			Label(name, 58, 9, width - Px(62), title, description);
			void PortraitLabel(LabelWithTooltipWidget label, int row, string text, string tooltip)
			{
				// Center under the portrait, shifting long counters right only when they reach the panel edge.
				var centeredWidth = 2 * portrait.Bounds.X + portrait.Bounds.Width;
				var counterWidth = Math.Min(width, Math.Max(centeredWidth, Game.Renderer.Fonts[font].Measure(text).X));
				Label(label, 0, 0, counterWidth, text, tooltip);
				label.Bounds.Y = panel.Bounds.Height - (2 - row) * label.Bounds.Height;
			}

			if (health != null)
			{
				var key = actor.Info.HasTraitInfo<PwKillPointsInfo>() ? "kp" : "hp";
				var limit = PwPlacedStats.HealthLimit(actor, health);
				var caption = FluentProvider.GetMessage($"label-stat-{key}", "hp", health.HP, "max", limit);
				hp.TextColor = HealthColor(actor, health);
				PortraitLabel(hp, 0, $"{health.HP}/{limit}", caption + "\n" + FluentProvider.GetMessage($"tooltip-stat-{key}"));
			}

			var mana = actor.TraitOrDefault<PwMana>();
			if (mana?.Max > 0)
			{
				var caption = FluentProvider.GetMessage("label-stat-mana", "mana", mana.Mana, "max", mana.Max);
				PortraitLabel(mp, 1, $"{mana.Mana}/{mana.Max}", caption + "\n" + FluentProvider.GetMessage("tooltip-stat-mana"));
			}

			if (actor.TraitOrDefault<UnderConstruction>() is { IsComplete: false } construction)
			{
				progress.Visible = true;
				progress.Bounds = new WidgetBounds(Px(109), Px(25), Math.Min(Px(133), width - Px(109)), Px(9));
				progress.Progress = construction.Progress;
				progress.GetTooltipText = () => FluentProvider.GetMessage("label-stat-construction", "percent", (int)(construction.Progress * 100))
					+ "\n" + FluentProvider.GetMessage("tooltip-stat-construction");
				return;
			}

			// The producer's queue uses the rows below its name beside the portrait.
			if (wide)
				return;

			var column = Px(58);
			var remaining = width - Px(126);
			if (levels != null)
			{
				var number = levels.DisplayLevel;
				var tooltip = FluentProvider.GetMessage("label-stat-level", "level", number, "xp", levels.Experience, "next", levels.ExperiencePerLevel)
					+ "\n" + FluentProvider.GetMessage("tooltip-stat-level");
				Label(level, 62, 22, column, FluentProvider.GetMessage("label-selection-level", "level", number), tooltip);
				Label(experience, 122, 22, remaining, FluentProvider.GetMessage("label-selection-xp", "xp", levels.Experience, "next", levels.ExperiencePerLevel), tooltip);
			}
			else
			{
				var capacity = actor.TraitsImplementing<ProvidesPopulation>().Sum(t => t.Amount);
				if (capacity > 0)
					Label(supply, 62, 22, width - Px(66), FluentProvider.GetMessage("label-selection-supply", "amount", capacity),
						FluentProvider.GetMessage("tooltip-population"));
			}

			// Stock highlights positive bonuses. Keep the effective value for reduced campaign stats.
			void Stat(LabelWithTooltipWidget label, LabelWithTooltipWidget bonus, string key, int x, int space, int basis, int total)
			{
				var text = FluentProvider.GetMessage($"label-stat-{key}", key, total);
				var tooltip = text + "\n" + FluentProvider.GetMessage($"tooltip-stat-{key}");
				if (total > basis)
				{
					var original = FluentProvider.GetMessage($"label-stat-{key}", key, basis);
					var change = "+" + (total - basis).ToString(CultureInfo.InvariantCulture);
					var offset = Game.Renderer.Fonts[font].Measure(original).X;
					if (offset + Game.Renderer.Fonts[font].Measure(change).X <= space)
					{
						Label(label, x, 33, offset, original, tooltip);
						Label(bonus, x, 33, space - offset, change, tooltip);
						bonus.Bounds.X += offset;
						return;
					}
				}

				Label(label, x, 33, space, text, tooltip);
			}

			// P01 shows the hero's type stats while the placed unit deals 40 per hit.
			// Remove only the map's initial offsets, keeping earned bonuses and upgrades.
			var placement = PwCampaignHero.For(actor)?.Info is PwCampaignHeroInfo { HidePlacedBonuses: true }
				? actor.TraitOrDefault<PwPlacedStats>() : null;
			var defense = Armor(actor) - (placement?.PlacedArmor ?? 0);
			var armament = actor.TraitsImplementing<Armament>().FirstOrDefault();
			if (armament != null)
			{
				var damage = armament.Weapon.Warheads.OfType<SubtractArmorDamageWarhead>().FirstOrDefault()?.Damage ?? 0;
				Stat(attack, attackBonus, "attack", 62, defense > 0 ? column : width - Px(66), damage, Attack(actor) - (placement?.PlacedAttack ?? 0));
			}

			if (defense > 0)
				Stat(armor, armorBonus, "armor", 122, remaining, actor.TraitsImplementing<PwArmor>().Sum(a => a.Value), defense);

			var cure = actor.TraitsImplementing<PwSpell>().FirstOrDefault(s => s.Info.AutoHeal);
			if (cure != null && actor.Owner == world.LocalPlayer)
			{
				var titleKey = cure.AutoCast ? "label-selection-healing" : "label-selection-healing-off";
				var hint = FluentProvider.GetMessage("tooltip-selection-healing");
				Label(healing, 62, actor.TraitOrDefault<PwMeatEater>()?.Meat > 0 ? 57 : 42, Px(92), FluentProvider.GetMessage(titleKey), hint);
				healButton.Visible = true;
				if (world.OrderGenerator is PwUnitOrderGenerator && !string.IsNullOrEmpty(cure.Info.Hotkey))
				{
					var key = modData.Hotkeys[cure.Info.Hotkey];
					var value = key.GetValue();
					if (modData.Hotkeys["Patrol"].GetValue() != value && modData.Hotkeys["Hold"].GetValue() != value &&
						modData.Hotkeys["Guard"].GetValue() != value && modData.Hotkeys["GuardAlternate"].GetValue() != value)
						healButton.Key = key;
				}
				healButton.Bounds = healing.Bounds;
				healButton.GetTooltipText = () => hint;
				// Selection and targeting can change between input events before the next panel tick.
				bool CurrentHealer() => world.Selection.Actors.Count == 1 && IsSelected(actor) && actor.Owner == world.LocalPlayer;
				bool CanCast() => CurrentHealer() && world.OrderGenerator is PwUnitOrderGenerator && cure.IsReady(actor);
				healButton.IsDisabled = () => !CanCast();
				healButton.OnRightClick = () =>
				{
					if (CurrentHealer())
						world.IssueOrder(PwSpell.SetAutoCast(actor, cure.Info.Name, !cure.AutoCast));
				};
				healButton.OnClick = () =>
				{
					if (CanCast())
						world.OrderGenerator = new AbilityOrderGenerator(actor, PwSpell.OrderID, cure.CanTarget, cure.Info.Name);
				};
			}

			var meat = actor.TraitOrDefault<PwMeatEater>();
			if (meat?.Meat > 0)
			{
				var tooltip = FluentProvider.GetMessage("tooltip-stat-meat");
				meatIcon.Visible = true;
				meatIcon.Bounds = new WidgetBounds(Px(62), Px(45), Px(14), Px(14));
				meatIcon.GetTooltipText = () => tooltip;
				Label(meatAmount, 79, 47, width - Px(83), FluentProvider.GetMessage("label-stat-meat-amount", "meat", meat.Meat), tooltip);
				if (actor.Owner == world.LocalPlayer)
				{
					meatButton.Visible = true;
					meatButton.Bounds = meatIcon.Bounds;
					meatButton.IsDisabled = () => meat.Meat <= 0;
					meatButton.GetTooltipText = () => FluentProvider.GetMessage("tooltip-drop-meat", "meat", meat.Meat);
					meatButton.OnClick = () => world.IssueOrder(new Order(PwMeatEater.DropOrderID, actor, false));
				}
			}

			if (tags.Contains("morale"))
				Label(morale, 62, meat?.Meat > 0 ? 57 : 45, width - Px(66),
					FluentProvider.GetMessage("label-tag-morale"), FluentProvider.GetMessage("tooltip-tag-morale"));

			if (actor.Info.HasTraitInfo<BuildingInfo>() && tags.Contains("detector"))
				Label(detector, 62, 45, width - Px(66),
					FluentProvider.GetMessage("label-tag-detector"), FluentProvider.GetMessage("tooltip-tag-detector"));
		}

		static void SetStatText(LabelWithTooltipWidget line, string text, string tooltip)
		{
			var display = WidgetUtils.TruncateText(text, line.Bounds.Width, Game.Renderer.Fonts[line.Font]);
			line.GetText = () => display;
			line.GetTooltipText = () => display == text ? tooltip : $"{text}\n{tooltip}";
		}

		// The unit's traits worth naming: it flies, it is invisible to the enemy, it sees invisible units (detection that
		// needs research counts once researched), it carries units.
		static List<string> Tags(Actor actor)
		{
			var list = new List<string>();
			if (actor.TraitOrDefault<Aircraft>() != null)
				list.Add("flying");
			else if (actor.TraitsImplementing<Targetable>().Any(t => t.TargetTypes.Contains("Hover")))
				list.Add("hovering");

			if (actor.TraitsImplementing<Cloak>().Any(c => !c.IsTraitDisabled))
				list.Add("invisible");

			if (actor.TraitsImplementing<DetectCloaked>().Any(d => !d.IsTraitDisabled))
				list.Add("detector");

			if (actor.TraitOrDefault<Cargo>() != null)
				list.Add("transport");

			if (actor.Info.TraitInfos<ProximityExternalConditionInfo>().Any(t => t.Condition == "morale"))
				list.Add("morale");

			return list;
		}

		void ShowMany(Actor[] selected, int width, float k)
		{
			HideSingle();

			shown = selected.Take(MaxIcons).ToArray();
			// Fill each column downwards. Shrink only when a large group would overflow.
			var columns = (shown.Length + 1) / 2;
			var stride = Math.Min((int)MathF.Round(41 * k), width / columns);
			var size = (int)MathF.Round(stride * 38f / 41);
			for (var i = 0; i < icons.Length; i++)
			{
				var icon = icons[i];
				icon.Visible = i < shown.Length;
				if (!icon.Visible)
					continue;

				var actor = shown[i];
				var x = (int)MathF.Round(-2 * k) + i / 2 * stride;
				var y = (int)MathF.Round(4 * k) + i % 2 * stride;
				icon.Bounds = new WidgetBounds(x, y, size, stride);
				var iconWidget = icon.Get<SelectionPortraitWidget>("ICON");
				iconWidget.Bounds = new WidgetBounds(0, 0, size, size);
				var health = actor.TraitOrDefault<IHealth>();
				var sprite = Sequence(actor, "icon") ?? Sequence(actor, "portrait");
				iconWidget.Bind(sprite, health);
				SetLevel(icon.Get<StretchedImageWidget>("LEVEL_BADGE"), actor.TraitOrDefault<PwLevels>(), iconWidget, sprite, 38, 23, 24, 15);
				var mana = actor.TraitOrDefault<PwMana>();
				var back = icon.Get("MANA_BACK");
				var fill = icon.Get("MANA");
				back.Visible = fill.Visible = mana?.Max > 0;
				if (back.Visible)
				{
					// Keep the track in the gap below the portrait, including at compact group sizes.
					var barWidth = size - size % 2;
					var height = Math.Max(1, stride - size - 1);
					back.Bounds = new WidgetBounds(0, size, barWidth, height);
					fill.Bounds = new WidgetBounds(0, size, barWidth * mana.Mana / mana.Max, height);
				}

				var title = Name(actor);
				icon.GetTooltipText = () =>
				{
					var text = health != null ? $"{title} ({health.HP}/{PwPlacedStats.HealthLimit(actor, health)}" : title;
					if (mana?.Max > 0)
						text += FluentProvider.GetMessage("label-portrait-mana", "mana", mana.Mana, "max", mana.Max);

					return health != null ? text + ")" : text;
				};
			}
		}
	}
}
