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
using System.Reflection;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// Positions the command grid, utility buttons and radar in the bottom HUD.
	public class InterfaceBarLogic : ChromeLogic
	{
		const int SlotSize = 40;

		// The camera zooms out this much past the default view (the engine stops there otherwise, as it does for
		// players; spectators get 0.5).
		const float ZoomOutScale = 0.75f;
		const int ChatAboveWindowBottom = 56;
		const int ChatGap = 4;
		static readonly string[] ButtonImages = ["menu", "allies", "msg"];

		readonly World world;
		readonly InterfaceBarWidget bar;
		readonly RadarWidget radar;
		readonly (Widget Icon, LabelWidget Label)[] counters;
		readonly LabelWithTooltipWidget limit;
		readonly PwExposure exposure;
		readonly Widget noHQPanel, noHQBack;
		readonly LabelWidget noHQTitle, noHQRowTemplate;
		readonly List<LabelWidget> noHQRows = [];
		readonly Widget commands;
		Rectangle radarArea;
		readonly ButtonWidget[] slots;
		readonly ButtonWidget[] buttons;
		readonly Widget worldRoot, menuRoot, chatRoot;
		Widget noticePanel;
		Widget notices;
		WidgetBounds originalNoticeBounds;
		Widget openPanel;

		[ObjectCreator.UseCtor]
		public InterfaceBarLogic(Widget widget, World world, WorldRenderer worldRenderer)
		{
			this.world = world;
			worldRenderer.Viewport.UnlockMinimumZoom(ZoomOutScale);
			bar = widget.Get<InterfaceBarWidget>("INTERFACE_BAR");
			var collection = $"bar-{world.LocalPlayer?.Faction.InternalName}";
			if (ChromeProvider.Collections.ContainsKey(collection))
				bar.Collection = collection;
			radar = widget.Get<RadarWidget>("RADAR");
			commands = widget.Get("COMMAND_PANEL");
			slots = commands.Children.OfType<ButtonWidget>()
				.Where(b => b.Id.StartsWith("SLOT_", System.StringComparison.Ordinal))
				.OrderBy(b => int.Parse(b.Id.AsSpan(5), System.Globalization.CultureInfo.InvariantCulture))
				.ToArray();
			foreach (var slot in slots)
			{
				var icon = slot.Get<SpriteWidget>("ICON");
				icon.GetScale = () => Math.Min(bar.Scale, icon.Bounds.Width / 38f);
				slot.Get<SpriteWidget>("ICON").GetSprite ??= () => null;
			}

			buttons = new[]
			{
				widget.Get<ButtonWidget>("OPTIONS_BUTTON"),
				widget.Get<ButtonWidget>("ALLIES_BUTTON"),
				widget.Get<ButtonWidget>("MSG_BUTTON"),
			};
			for (var i = 0; i < buttons.Length; i++)
			{
				var button = buttons[i];
				var image = ButtonImages[i];
				var art = button.Get<StretchedImageWidget>("ART");
				art.ImageCollection = bar.Collection + "-buttons";
				// The engine highlights Menu for new mission objectives even when the button is idle.
				art.GetImageName = () => button.Depressed || (button is not MenuButtonWidget && button.IsHighlighted()) ? image + "-pressed" : image;
			}

			// Only these two themes have English lettering on the menu image.
			if (world.LocalPlayer?.Faction.InternalName is "primitive" or "tyrano"
				&& Game.ModData.FileSystemLoader is PwFileSystemLoader { UiLocale: "ru" })
			{
				var menu = buttons[0];
				var caption = FluentProvider.GetMessage("button-bar-menu").ToUpperInvariant();
				menu.Get<StretchedImageWidget>("ART").IsVisible = () => false;
				menu.Font = "Bold";
				menu.Contrast = true;
				menu.GetText = () => caption;
				menu.GetColor = () => menu.Depressed ? Color.White : Color.FromArgb(255, 202, 126);
			}

			var cash = widget.Get<LabelWithTooltipWidget>("CASH");
			cash.GetText = () =>
			{
				var resources = world.LocalPlayer?.PlayerActor.TraitOrDefault<PlayerResources>();
				return resources == null ? "" : FluentProvider.GetMessage("label-berries", "amount", resources.Cash + resources.Resources);
			};
			cash.GetTooltipText = () => FluentProvider.GetMessage("tooltip-berries");
			var cashIcon = widget.Get<StretchedImageWidget>("CASH_ICON");
			cashIcon.GetTooltipText = cash.GetTooltipText;

			var population = widget.Get<LabelWithTooltipWidget>("POPULATION");
			population.GetText = () => world.LocalPlayer is { } p ? PwPopulation.Displayed(p).ToStringInvariant() : "";
			population.GetColor = () => world.LocalPlayer is { } p && PwPopulation.Displayed(p) > PwPopulation.Capacity(p)
				? Color.Red : population.TextColor;
			limit = widget.Get<LabelWithTooltipWidget>("POPULATION_LIMIT");
			limit.GetText = () => world.LocalPlayer is { } p ? "/" + PwPopulation.Capacity(p).ToStringInvariant() : "";
			population.GetTooltipText = () => FluentProvider.GetMessage("tooltip-population");
			var populationIcon = widget.Get<StretchedImageWidget>("POPULATION_ICON");
			limit.GetTooltipText = populationIcon.GetTooltipText = population.GetTooltipText;
			counters = new (Widget, LabelWidget)[] { (cashIcon, cash), (populationIcon, population) };

			// The players without a main building and their time before being exposed (PwExposure), at the top left:
			// one row each (name, race, time), the player's own red, allies' orange, enemies' green.
			exposure = world.WorldActor.TraitOrDefault<PwExposure>();
			noHQPanel = widget.Get("NO_HQ_PANEL");
			noHQBack = noHQPanel.Get("BACK");
			noHQTitle = noHQPanel.Get<LabelWidget>("TITLE");
			noHQRowTemplate = noHQPanel.Get<LabelWidget>("ROW");
			noHQPanel.RemoveChild(noHQRowTemplate);
			var title = FluentProvider.GetMessage("label-no-hq-panel-title");
			noHQTitle.GetText = () => title;
			noHQPanel.IsVisible = () => noHQRows.Any(r => r.IsVisible());

			worldRoot = Ui.Root.Get("WORLD_ROOT");
			menuRoot = Ui.Root.Get("MENU_ROOT");
			chatRoot = widget.GetOrNull("CHAT_ROOT");
			buttons[1].OnClick = () => OpenMenuPanel(IngameInfoPanel.Objectives);
			buttons[2].OnClick = () => OpenMenuPanel(IngameInfoPanel.Chat);

			Layout();
		}

		public override void Tick() => Layout();

		static WidgetBounds Bounds(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);

		void Layout()
		{
			bar.Layout();

			LayoutNotices();
			LayoutChat();

			var hole = bar.RadarArea;
			if (hole != radarArea)
			{
				radarArea = hole;
				radar.Bounds = Bounds(hole);
				RefreshRadar();
			}

			// Lay out from the right so long totals expand toward the center without overlapping.
			var iconSize = (int)(14 * bar.Scale);
			var right = bar.Bounds.Width;
			var y = (int)(5 * bar.Scale);
			var textY = y + (iconSize - 20) / 2;
			for (var i = counters.Length - 1; i >= 0; i--)
			{
				var (icon, label) = counters[i];
				var width = Game.Renderer.Fonts[label.Font].Measure(label.GetText()).X;
				var suffix = i == 1 ? Game.Renderer.Fonts[limit.Font].Measure(limit.GetText()).X : 0;
				right -= Math.Max((int)(70 * bar.Scale), iconSize + 6 + width + suffix);
				icon.Bounds = new WidgetBounds(right, y, iconSize, iconSize);
				var textX = right + iconSize + 2;
				label.Bounds = new WidgetBounds(textX, textY, width, 20);
				if (i == 1)
					limit.Bounds = new WidgetBounds(textX + width, textY, suffix, 20);
			}

			LayoutNoHQPanel();

			commands.Bounds = Bounds(bar.CommandArea);

			for (var i = 0; i < buttons.Length; i++)
			{
				var plaque = bar.Area(ButtonImages[i]);
				buttons[i].Bounds = Bounds(plaque);
				buttons[i].Get("ART").Bounds = new WidgetBounds(0, 0, plaque.Width, plaque.Height);
			}

			// Keep command cells in the same row and column at every bar scale.
			var columns = CommandPanelLogic.SlotColumns;
			var cellWidth = commands.Bounds.Width / columns;
			var cellHeight = commands.Bounds.Height / CommandPanelLogic.SlotRows;
			var size = Math.Min((int)(SlotSize * bar.Scale), Math.Min(cellWidth, cellHeight));
			for (var i = 0; i < slots.Length; i++)
			{
				var slot = slots[i];
				var cell = CommandPanelLogic.GridCell(i);
				slot.Bounds = new WidgetBounds(cell % columns * cellWidth + (cellWidth - size) / 2,
					cell / columns * cellHeight + (cellHeight - size) / 2, size, size);
				slot.Get<SpriteWidget>("ICON").Bounds = new WidgetBounds(1, 1, size - 2, size - 2);
				slot.Get("DIM").Bounds = new WidgetBounds(1, 1, size - 2, size - 2);
				slot.Get("OUTLINE").Bounds = new WidgetBounds(0, 0, size, size);
				slot.Get<LabelWidget>("PROGRESS").Bounds = new WidgetBounds(0, size - 16, size, 14);
			}
		}

		void LayoutChat()
		{
			if (chatRoot == null)
				return;

			// The engine puts the chat panel 56 px above the window bottom. Keep the input above the notices.
			var screen = bar.RenderBounds;
			chatRoot.Bounds.Y = bar.Top - bar.NoticeHeight - screen.Bottom + ChatAboveWindowBottom - ChatGap;
			if (!world.WorldActor.Info.HasTraitInfo<PwBriefingInfo>() || chatRoot.GetOrNull("CHAT_OVERLAY") is not { } overlay)
				return;

			// The opening two-line transmission starts halfway down the 800x600 scene, in a 600 px column.
			var display = overlay.Get<TextNotificationsDisplayWidget>("CHAT_DISPLAY");
			var origin = overlay.Parent.ChildOrigin;
			var width = Math.Min(screen.Width, 600);
			overlay.Bounds.X = screen.Left + (screen.Width - width) / 2 - origin.X;
			overlay.Bounds.Y = screen.Top + screen.Height / 2 + 2 * 16 + display.BottomSpacing - display.Bounds.Height - origin.Y;
			overlay.Bounds.Width = display.Bounds.Width = width;
		}

		void LayoutNotices()
		{
			if (noticePanel == null)
			{
				noticePanel = worldRoot.GetOrNull("TRANSIENTS_PANEL");
				if (noticePanel == null)
					return;

				originalNoticeBounds = noticePanel.Bounds;
				notices = noticePanel.Get("TRANSIENTS_DISPLAY");
			}

			var origin = noticePanel.Parent.ChildOrigin;
			var left = bar.RenderBounds.Left + (bar.RenderBounds.Width - originalNoticeBounds.Width) / 2;
			var top = bar.NoticeBottom - originalNoticeBounds.Height;
			noticePanel.Bounds = new WidgetBounds(left - origin.X, top - origin.Y, originalNoticeBounds.Width, originalNoticeBounds.Height);
			foreach (var line in notices.Children)
				line.Get<LabelWidget>("TEXT").Align = TextAlign.Center;

			bar.NoticeHeight = notices.Children.Count == 0 ? 0 : notices.Bounds.Height - notices.Children[0].Bounds.Y + 2;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && noticePanel != null)
				noticePanel.Bounds = originalNoticeBounds;

			base.Dispose(disposing);
		}

		// The engine's radar works out where it draws (and takes clicks) when it starts, from where it was then; after
		// it moves or resizes with the bar it must do so again. Its refresh is private: called through reflection
		// (checked on bleed 4cc9a9f), then its area is moved to the screen as its opening animation does.
		static readonly MethodInfo RadarBoundsChanged = typeof(RadarWidget).GetMethod("MapBoundsChanged", BindingFlags.NonPublic | BindingFlags.Instance);
		static readonly FieldInfo RadarMapRect = typeof(RadarWidget).GetField("mapRect", BindingFlags.NonPublic | BindingFlags.Instance);

		void LayoutNoHQPanel()
		{
			var local = world.LocalPlayer;
			var rows = exposure == null || !exposure.Enabled ? [] : exposure.PlayersWithoutHQ
				.Where(p => !p.Spectating)
				.Select(p => (Player: p, Left: exposure.TicksLeft(p)))
				.Where(e => e.Left >= 0)
				.OrderBy(e => e.Left)
				.Select(e => (FluentProvider.GetMessage(e.Left == 0 ? "label-no-hq-entry-exposed" : "label-no-hq-entry",
					"player", e.Player.ResolvedPlayerName, "race", FluentProvider.GetMessage(e.Player.Faction.Name),
					"time", PwExposure.FormatTime(e.Left, world.Timestep)), RowColor(local, e.Player)))
				.ToList();

			while (noHQRows.Count < rows.Count)
			{
				var row = noHQRowTemplate.Clone();
				noHQPanel.AddChild(row);
				noHQRows.Add(row);
			}

			var font = Game.Renderer.Fonts[noHQRowTemplate.Font];
			var width = Game.Renderer.Fonts[noHQTitle.Font].Measure(noHQTitle.GetText()).X;
			var lineHeight = font.Measure("Ag").Y + 2;
			for (var i = 0; i < noHQRows.Count; i++)
			{
				var shown = i < rows.Count;
				var (text, color) = shown ? rows[i] : ("", Color.White);
				noHQRows[i].IsVisible = () => shown;
				noHQRows[i].GetText = () => text;
				noHQRows[i].GetColor = () => color;
				if (shown)
					width = Math.Max(width, font.Measure(text).X);
			}

			if (rows.Count == 0)
				return;

			width += 16;
			noHQTitle.Bounds = new WidgetBounds(8, 4, width - 16, 18);
			for (var i = 0; i < rows.Count; i++)
				noHQRows[i].Bounds = new WidgetBounds(8, 24 + i * lineHeight, width - 16, lineHeight);

			noHQPanel.Bounds = new WidgetBounds(8, 8, width, 24 + rows.Count * lineHeight + 6);
			noHQBack.Bounds = new WidgetBounds(1, 1, width - 2, noHQPanel.Bounds.Height - 2);
		}

		// A row's colour: red for the viewer's own, orange for an ally's, green for an enemy's (white, spectating).
		static Color RowColor(Player viewer, Player p)
		{
			if (viewer == null)
				return Color.White;

			if (p == viewer)
				return Color.FromArgb(255, 64, 64);

			return viewer.RelationshipWith(p) == PlayerRelationship.Ally ? Color.FromArgb(255, 160, 40) : Color.FromArgb(80, 220, 80);
		}

		void RefreshRadar()
		{
			if (RadarBoundsChanged == null || RadarMapRect == null)
				throw new InvalidOperationException("RadarWidget changed: InterfaceBarLogic.RefreshRadar needs updating for this engine.");

			RadarBoundsChanged.Invoke(radar, null);
			var r = (Rectangle)RadarMapRect.GetValue(radar);
			var origin = radar.RenderOrigin;
			RadarMapRect.SetValue(radar, new Rectangle(r.X + origin.X, r.Y + origin.Y, r.Width, r.Height));
		}

		// As MenuButtonsChromeLogic does for its buttons: the game info at a panel, pausing a single player game.
		void OpenMenuPanel(IngameInfoPanel initialPanel)
		{
			if (openPanel != null)
				return;

			world.CancelInputMode();
			worldRoot.IsVisible = () => false;
			var cachedPause = world.PredictedPaused;
			if (world.LobbyInfo.NonBotClients.Count() == 1)
				world.SetPauseState(true);

			openPanel = Game.LoadWidget(world, "INGAME_MENU", menuRoot, new WidgetArgs
			{
				{ "initialPanel", initialPanel },
				{
					"onExit", () =>
					{
						worldRoot.IsVisible = () => true;
						if (world.LobbyInfo.NonBotClients.Count() == 1)
							world.SetPauseState(cachedPause);

						menuRoot.RemoveChild(openPanel);
						openPanel = null;
					}
				},
			});

			Game.RunAfterTick(Ui.ResetTooltips);
		}
	}
}
