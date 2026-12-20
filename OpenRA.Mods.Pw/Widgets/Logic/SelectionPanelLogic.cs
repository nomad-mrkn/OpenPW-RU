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
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Warheads;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// The left panel of the interface bar: what is selected. One actor: its large portrait (the image's "portrait"
	// sequence), name, health bar, and its numbers (HP, level and experience, attack, armour, the meat it carries, mana,
	// a building's construction). Several: their small portraits with health and mana bars, and the level badge
	// (chrome/level-badges.png, levels 1-10) in the top-right corner of each portrait; a click selects that one alone.
	// Every part has a tooltip. InterfaceBarLogic places the panel; this lays it out inside, scaled with the bar.
	public class SelectionPanelLogic : ChromeLogic
	{
		const int MaxIcons = 24;
		static readonly Color HealthGood = Color.FromArgb(85, 214, 160);
		static readonly Color HealthHurt = Color.FromArgb(230, 200, 30);
		static readonly Color HealthLow = Color.FromArgb(220, 40, 30);

		readonly World world;
		readonly WorldRenderer worldRenderer;
		readonly Widget panel;
		InterfaceBarWidget bar;
		readonly SelectionPortraitWidget portrait;
		readonly ButtonWidget portraitButton;
		readonly Widget portraitFrame;
		readonly StretchedImageWidget levelBadge;
		readonly ColorBlockWidget healthBack, healthFill;
		readonly ColorBlockWidget manaBack, manaFill;
		readonly LabelWithTooltipWidget name;
		readonly LabelWithTooltipWidget tags;
		readonly LabelWithTooltipWidget[] lines;
		readonly StretchedImageWidget meatIcon;
		readonly ButtonWidget meatButton;
		readonly ButtonWidget[] icons;
		Actor[] shown = Array.Empty<Actor>();

		[ObjectCreator.UseCtor]
		public SelectionPanelLogic(Widget widget, World world, WorldRenderer worldRenderer)
		{
			this.world = world;
			this.worldRenderer = worldRenderer;
			panel = widget;
			portrait = widget.Get<SelectionPortraitWidget>("PORTRAIT");
			portrait.GetSprite = () => null;
			portraitFrame = widget.Get("PORTRAIT_FRAME");
			levelBadge = widget.Get<StretchedImageWidget>("LEVEL_BADGE");
			portraitButton = widget.Get<ButtonWidget>("PORTRAIT_BUTTON");
			portraitButton.OnClick = CenterSelectedActor;
			healthBack = widget.Get<ColorBlockWidget>("HEALTH_BACK");
			healthFill = widget.Get<ColorBlockWidget>("HEALTH_FILL");
			manaBack = widget.Get<ColorBlockWidget>("MANA_BACK");
			manaFill = widget.Get<ColorBlockWidget>("MANA_FILL");
			name = widget.Get<LabelWithTooltipWidget>("NAME");
			tags = widget.Get<LabelWithTooltipWidget>("TAGS");
			meatIcon = widget.Get<StretchedImageWidget>("MEAT_ICON");
			meatButton = widget.Get<ButtonWidget>("MEAT_BUTTON");
			lines = Enumerable.Range(0, 7).Select(i => widget.Get<LabelWithTooltipWidget>($"LINE_{i}")).ToArray();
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

		static string Name(ActorInfo info)
		{
			var tooltip = info.TraitInfos<TooltipInfo>().FirstOrDefault();
			return tooltip != null ? FluentProvider.GetMessage(tooltip.Name) : info.Name;
		}

		Sprite Sequence(Actor actor, string sequence)
		{
			var image = actor.Info.TraitInfoOrDefault<RenderSpritesInfo>()?.Image ?? actor.Info.Name;
			return world.Map.Sequences.HasSequence(image, sequence) ? world.Map.Sequences.GetSequence(image, sequence).GetSprite(0) : null;
		}

		static Color HealthColor(IHealth health) =>
			health.HP * 2 > health.MaxHP ? HealthGood : health.HP * 4 > health.MaxHP ? HealthHurt : HealthLow;

		static void SetLevel(StretchedImageWidget badge, PwLevels levels, SelectionPortraitWidget portrait, Sprite sprite,
			int portraitSize, int x, int y, int size)
		{
			badge.Visible = levels != null && sprite != null;
			if (!badge.Visible)
				return;

			// Keep the level value available on the widget and use it as the chrome region name.
			var label = badge.Get<LabelWidget>("VALUE");
			var value = PwLevels.Shown(levels.Level).ToString(CultureInfo.InvariantCulture);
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

		static int FillWidth(int width, int value, int max) =>
			(int)MathF.Round(width * Math.Clamp((float)value / Math.Max(1, max), 0f, 1f), MidpointRounding.AwayFromZero);

		// The attack it deals per hit: its weapon's attack plus levels and upgrades, with morale and other modifiers.
		static int Attack(Actor actor)
		{
			var armament = actor.TraitsImplementing<Armament>().FirstOrDefault();
			var warhead = armament?.Weapon.Warheads.OfType<SubtractArmorDamageWarhead>().FirstOrDefault();
			if (warhead == null)
				return 0;

			var attack = warhead.Damage + actor.TraitsImplementing<IPwStatBonus>().Sum(b => b.AttackBonus);
			return OpenRA.Mods.Common.Util.ApplyPercentageModifiers(attack, actor.TraitsImplementing<IFirepowerModifier>().Select(m => m.GetFirepowerModifier()));
		}

		static int Armor(Actor actor)
		{
			var armor = actor.TraitsImplementing<PwArmor>().Sum(a => a.Value) + actor.TraitsImplementing<IPwStatBonus>().Sum(b => b.ArmorBonus);
			return OpenRA.Mods.Common.Util.ApplyPercentageModifiers(armor, actor.TraitsImplementing<PwArmorMultiplier>().Select(m => m.Modifier));
		}

		public override void Tick()
		{
			bar ??= Ui.Root.GetOrNull<InterfaceBarWidget>("INTERFACE_BAR");
			var selected = world.Selection.Actors.Where(a => a.IsInWorld && !a.IsDead).ToArray();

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
				ShowOne(selected[0], r.Width, r.Height, k);
			else
				ShowMany(selected, r.Width, r.Height, k);
		}

		static void Hide(IEnumerable<Widget> widgets)
		{
			foreach (var w in widgets)
				w.Visible = false;
		}

		void HideSingle()
		{
			portrait.Visible = portraitFrame.Visible = portraitButton.Visible = levelBadge.Visible = false;
			name.Visible = tags.Visible = healthBack.Visible = healthFill.Visible = false;
			manaBack.Visible = manaFill.Visible = meatIcon.Visible = meatButton.Visible = false;
			Hide(lines);
		}

		void ShowOne(Actor actor, int width, int height, float k)
		{
			Hide(icons);
			meatIcon.Visible = meatButton.Visible = false;
			shown = [];

			var size = (int)(52 * k);
			var pad = Math.Max(2, (int)(7 * k));
			portrait.Visible = portraitFrame.Visible = portraitButton.Visible = true;
			var portraitY = (height - size) / 2;
			portraitFrame.Bounds = portraitButton.Bounds = new WidgetBounds(pad, portraitY, size, size);
			portrait.Bounds = new WidgetBounds(pad + 2, portraitY + 2, size - 4, size - 4);
			var health = actor.TraitOrDefault<IHealth>();
			var sprite = Sequence(actor, "portrait") ?? Sequence(actor, "icon");
			portrait.Bind(sprite, health);
			var levels = actor.TraitOrDefault<PwLevels>();
			SetLevel(levelBadge, levels, portrait, sprite, 50, 30, 30, 17);

			var x = pad * 2 + size;
			var textWidth = width - x - pad;

			// What it is besides its numbers, in gold at the right of the name row; the name takes the rest.
			var tagList = Tags(actor);
			var tagText = string.Join(", ", tagList.Select(t => FluentProvider.GetMessage($"label-tag-{t}")));
			tags.Visible = tagList.Count > 0;
			var tagWidth = Math.Min(textWidth / 2, Game.Renderer.Fonts[tags.Font].Measure(tagText).X);
			var nameWidth = textWidth - tagWidth - (tags.Visible ? pad : 0);
			tags.Bounds = new WidgetBounds(x + textWidth - tagWidth, pad / 2, tagWidth, 18);
			tags.GetText = () => WidgetUtils.TruncateText(tagText, tagWidth, Game.Renderer.Fonts[tags.Font]);
			tags.GetTooltipText = () => string.Join("\n", tagList.Select(t => FluentProvider.GetMessage($"tooltip-tag-{t}")));

			name.Visible = true;
			name.Bounds = new WidgetBounds(x, pad / 2, nameWidth, 18);
			var title = Name(actor.Info);
			var owner = actor.Owner;
			name.GetText = () => WidgetUtils.TruncateText(title, nameWidth, Game.Renderer.Fonts[name.Font]);
			name.GetTooltipText = () => owner.PlayerName == "Creeps" || owner.NonCombatant ? title : $"{title} ({owner.ResolvedPlayerName})";

			healthBack.Visible = healthFill.Visible = health != null;
			var mana = actor.TraitOrDefault<PwMana>();
			var manaMax = mana?.Max ?? 0;
			manaBack.Visible = manaFill.Visible = manaMax > 0;
			var resourceY = name.Bounds.Y + name.Bounds.Height + 1;
			var resourceHeight = Math.Max(13, (int)(13 * k));
			var trackHeight = Math.Max(3, (int)(5 * k));

			// Compact stats under the resource tracks, with a full-width row for level and experience.
			var entries = new List<(string Text, string Tooltip)>();
			var meatEntryIndex = -1;
			var manaEntryIndex = -1;
			if (health != null)
			{
				// A Demon's health is its kill points.
				var kp = actor.Info.HasTraitInfo<PwKillPointsInfo>();
				entries.Add((FluentProvider.GetMessage(kp ? "label-stat-kp" : "label-stat-hp", "hp", health.HP, "max", health.MaxHP),
					FluentProvider.GetMessage(kp ? "tooltip-stat-kp" : "tooltip-stat-hp")));
			}

			if (actor.TraitsImplementing<Armament>().Any())
				entries.Add((FluentProvider.GetMessage("label-stat-attack", "attack", Attack(actor)), FluentProvider.GetMessage("tooltip-stat-attack")));

			if (actor.TraitsImplementing<PwArmor>().Any())
				entries.Add((FluentProvider.GetMessage("label-stat-armor", "armor", Armor(actor)), FluentProvider.GetMessage("tooltip-stat-armor")));

			var meat = actor.TraitOrDefault<PwMeatEater>();
			if (meat != null)
			{
				meatEntryIndex = entries.Count;
				entries.Add((FluentProvider.GetMessage("label-stat-meat-amount", "meat", meat.Meat),
					FluentProvider.GetMessage("tooltip-stat-meat")));
			}

			if (manaMax > 0)
			{
				manaEntryIndex = entries.Count;
				entries.Add((FluentProvider.GetMessage("label-stat-mana", "mana", mana.Mana, "max", manaMax), FluentProvider.GetMessage("tooltip-stat-mana")));
			}

			var construction = actor.TraitOrDefault<UnderConstruction>();
			if (construction != null && !construction.IsComplete)
				entries.Add((FluentProvider.GetMessage("label-stat-construction", "percent", (int)(construction.Progress * 100)),
					FluentProvider.GetMessage("tooltip-stat-construction")));

			if (levels != null)
				entries.Add((FluentProvider.GetMessage("label-stat-level", "level", PwLevels.Shown(levels.Level), "xp", levels.Experience, "next", levels.ExperiencePerLevel),
					FluentProvider.GetMessage("tooltip-stat-level")));

			var resourceRows = (health != null ? 1 : 0) + (manaMax > 0 ? 1 : 0);
			var top = resourceY + resourceRows * resourceHeight + 2;
			var levelRows = levels == null ? 0 : 1;
			var detailRows = (entries.Count - resourceRows - levelRows + 1) / 2 + levelRows;
			var lineHeight = Math.Clamp((height - top - 2) / Math.Max(1, detailRows), 1, resourceHeight);
			var detailIndex = 0;
			for (var i = 0; i < lines.Length; i++)
			{
				var line = lines[i];
				line.Visible = i < entries.Count;
				if (!line.Visible)
					continue;

				var (text, tooltip) = entries[i];
				var hasHealth = i == 0 && health != null;
				if (hasHealth || i == manaEntryIndex)
				{
					var y = resourceY + (!hasHealth && health != null ? resourceHeight : 0);
					var textSpace = Math.Min(textWidth, Game.Renderer.Fonts[line.Font].Measure(text).X + pad);
					var resourceBack = hasHealth ? healthBack : manaBack;
					var resourceFill = hasHealth ? healthFill : manaFill;
					var color = hasHealth ? HealthColor(health) : manaFill.Color;
					var trackWidth = textWidth - textSpace;
					var trackY = y + (resourceHeight - trackHeight) / 2;
					resourceBack.Bounds = new WidgetBounds(x + textSpace, trackY, trackWidth, trackHeight);
					resourceFill.Bounds = new WidgetBounds(x + textSpace, trackY,
						FillWidth(trackWidth, hasHealth ? health.HP : mana.Mana, hasHealth ? health.MaxHP : manaMax), trackHeight);
					resourceFill.GetColor = () => color;
					line.Bounds = new WidgetBounds(x, y, textSpace, resourceHeight);
					line.GetColor = () => color;
					SetStatText(line, text, tooltip);
					continue;
				}

				var levelLine = levels != null && i == entries.Count - 1;
				var lineX = x + (levelLine ? 0 : detailIndex % 2 * (textWidth / 2));
				var lineY = top + (levelLine ? (detailIndex + 1) / 2 : detailIndex / 2) * lineHeight;
				var lineWidth = levelLine ? textWidth : textWidth / 2 - 2;
				detailIndex++;
				if (i == meatEntryIndex)
				{
					var iconSize = (int)(14 * k);
					meatIcon.Visible = true;
					meatIcon.Bounds = new WidgetBounds(lineX, lineY + (lineHeight - iconSize) / 2, iconSize, iconSize);
					meatIcon.GetTooltipText = () => tooltip;

					// One's own unit drops its meat with a click on the icon.
					if (actor.Owner == world.LocalPlayer)
					{
						meatButton.Visible = true;
						meatButton.Bounds = meatIcon.Bounds;
						meatButton.IsDisabled = () => meat.Meat <= 0;
						meatButton.GetTooltipText = () => FluentProvider.GetMessage("tooltip-drop-meat", "meat", meat.Meat);
						meatButton.OnClick = () => world.IssueOrder(new Order(PwMeatEater.DropOrderID, actor, false));
					}

					lineX += iconSize + pad;
					lineWidth -= iconSize + pad;
				}

				line.Bounds = new WidgetBounds(lineX, lineY, lineWidth, lineHeight);
				line.GetColor = () => line.TextColor;
				SetStatText(line, text, tooltip);
			}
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

			return list;
		}

		void ShowMany(Actor[] selected, int width, int height, float k)
		{
			HideSingle();

			shown = selected.Take(MaxIcons).ToArray();
			var pad = Math.Max(2, (int)(4 * k));
			var size = (int)(45 * k);
			int Columns(int w) => Math.Max(1, (width - pad) / (w + pad));
			int Rows(int h) => Math.Max(1, (height - pad) / (h + pad));
			if (shown.Length > Columns(size) * Rows(size))
				size = (int)(31 * k);

			var columns = Columns(size);
			var rows = Rows(size);
			for (var i = 0; i < icons.Length; i++)
			{
				var icon = icons[i];
				icon.Visible = i < shown.Length && i < columns * rows;
				if (!icon.Visible)
					continue;

				var actor = shown[i];
				icon.Bounds = new WidgetBounds(pad + i % columns * (size + pad), pad + i / columns * (size + pad), size, size);
				var iconWidget = icon.Get<SelectionPortraitWidget>("ICON");
				// The small badge extends a pixel below the 38px art. Leave room before the mana track.
				iconWidget.Bounds = new WidgetBounds(2, 0, size - 4, Math.Min(size - 9, (size - 8) * 38 / 39));
				var health = actor.TraitOrDefault<IHealth>();
				var sprite = Sequence(actor, "icon") ?? Sequence(actor, "portrait");
				iconWidget.Bind(sprite, health);
				SetLevel(icon.Get<StretchedImageWidget>("LEVEL_BADGE"), actor.TraitOrDefault<PwLevels>(), iconWidget, sprite, 38, 23, 24, 15);
				SetGroupTrack(icon, "HP", size, size - 5, health?.HP ?? 0, health?.MaxHP ?? 0,
					health == null ? HealthGood : HealthColor(health));
				var mana = actor.TraitOrDefault<PwMana>();
				SetGroupTrack(icon, "MANA", size, size - 8, mana?.Mana ?? 0, mana?.Max ?? 0, manaFill.Color);

				var title = Name(actor.Info);
				icon.GetTooltipText = () =>
				{
					var text = health != null ? $"{title} ({health.HP}/{health.MaxHP}" : title;
					if (mana?.Max > 0)
						text += FluentProvider.GetMessage("label-portrait-mana", "mana", mana.Mana, "max", mana.Max);

					return health != null ? text + ")" : text;
				};
			}
		}

		static void SetGroupTrack(Widget icon, string id, int size, int y, int value, int max, Color color)
		{
			var track = icon.Get<ColorBlockWidget>(id + "_BACK");
			var fill = icon.Get<ColorBlockWidget>(id);
			track.Visible = fill.Visible = max > 0;
			track.Bounds = new WidgetBounds(2, y, size - 4, 2);
			fill.Bounds = new WidgetBounds(2, y, FillWidth(size - 4, value, max), 2);
			fill.GetColor = () => color;
		}
	}
}
