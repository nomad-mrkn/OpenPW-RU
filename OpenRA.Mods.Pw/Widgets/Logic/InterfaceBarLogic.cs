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
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// Positions the selection and production cards, command grid, utility buttons and radar in the bottom HUD.
	public class InterfaceBarLogic : ChromeLogic
	{
		const int SlotSize = 40;

		// The camera zooms out this much past the default view (the engine stops there otherwise, as it does for
		// players; spectators get 0.5).
		const float ZoomOutScale = 0.75f;
		const int TrainingWidth = 56;
		const int PanelGap = 6;
		const int ChatAboveWindowBottom = 56;
		const int ChatGap = 4;
		static readonly string[] ButtonImages = ["menu", "allies", "msg"];

		readonly World world;
		readonly InterfaceBarWidget bar;
		readonly RadarWidget radar;
		readonly (Widget Icon, Widget Label)[] counters;
		readonly PwExposure exposure;
		readonly Widget noHQPanel, noHQBack;
		readonly LabelWidget noHQTitle, noHQRowTemplate;
		readonly List<LabelWidget> noHQRows = [];
		readonly Widget selection, training, commands;
		readonly PwTrainingIconWidget trainingIcon, nextIcon;
		readonly LabelWidget nextNumber;
		readonly ColorBlockWidget trainingProgressBack, trainingProgressFill;
		float trainingProgress;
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
			selection = widget.Get("SELECTION_PANEL");
			training = widget.Get("TRAINING_PANEL");
			trainingIcon = training.Get<PwTrainingIconWidget>("ICON");
			nextIcon = training.Get<PwTrainingIconWidget>("NEXT_ICON");
			nextNumber = training.Get<LabelWidget>("NEXT_NUMBER");
			trainingProgressBack = training.Get<ColorBlockWidget>("PROGRESS_BACK");
			trainingProgressFill = training.Get<ColorBlockWidget>("PROGRESS_FILL");
			training.Visible = true;
			trainingIcon.Visible = false;
			trainingProgressBack.Visible = false;
			trainingProgressFill.Visible = false;
			trainingIcon.GetScale = nextIcon.GetScale = () => bar.Scale;
			trainingIcon.GetSprite = () => null;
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
				art.GetImageName = () => button.Depressed || button.IsHighlighted() ? image + "-pressed" : image;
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
			population.GetText = () =>
			{
				var player = world.LocalPlayer;
				return player == null ? "" : FluentProvider.GetMessage("label-population",
					"used", PwPopulation.Used(player), "limit", PwPopulation.Capacity(player));
			};
			population.GetTooltipText = () => FluentProvider.GetMessage("tooltip-population");
			var populationIcon = widget.Get<StretchedImageWidget>("POPULATION_ICON");
			populationIcon.GetTooltipText = population.GetTooltipText;
			counters = new (Widget, Widget)[] { (cashIcon, cash), (populationIcon, population) };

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

		public override void Tick()
		{
			UpdateTraining();
			Layout();
		}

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

			// The counters at the top right: icon (the original 14 px, scaled with the bar) then the number.
			var iconSize = (int)(16 * bar.Scale);
			var right = bar.Bounds.Width - 8;
			for (var i = 0; i < counters.Length; i++)
			{
				var (icon, label) = counters[i];
				var y = 8 + i * (iconSize + 6);
				icon.Bounds = new WidgetBounds(right - 110 - iconSize - 6, y, iconSize, iconSize);
				label.Bounds = new WidgetBounds(right - 110, y + (iconSize - 20) / 2, 110, 20);
			}

			LayoutNoHQPanel();

			// The selection panel takes the left panel, less the training column at its far right.
			var left = bar.SelectionArea;
			var panelGap = trainingIcon.Visible ? (int)(PanelGap * bar.Scale) : 0;
			var itemWidth = trainingIcon.Visible ? Math.Min((int)(TrainingWidth * bar.Scale), left.Width) : 0;
			var trainingWidth = Math.Min(left.Width, itemWidth + (nextIcon.Visible ? (int)(SlotSize * bar.Scale) : 0));
			var selectionWidth = Math.Max(0, left.Width - trainingWidth - panelGap);
			selection.Bounds = new WidgetBounds(left.X, left.Y, selectionWidth, left.Height);
			training.Bounds = new WidgetBounds(left.Right - trainingWidth, left.Y, trainingWidth, left.Height);
			var trainingIconSize = Math.Min((int)(38 * bar.Scale), Math.Max(0, trainingWidth - (int)(4 * bar.Scale)));
			trainingIcon.Bounds = new WidgetBounds((itemWidth - trainingIconSize) / 2,
				(left.Height - trainingIconSize) / 2 - (int)(3 * bar.Scale), trainingIconSize, trainingIconSize);
			nextIcon.Bounds = new WidgetBounds(itemWidth, trainingIcon.Bounds.Y + (int)(8 * bar.Scale), trainingIconSize, trainingIconSize);
			nextNumber.Bounds = new WidgetBounds(nextIcon.Bounds.Right - 12, nextIcon.Bounds.Bottom - 12, 12, 12);
			var progressWidth = Math.Min((int)(42 * bar.Scale), trainingWidth);
			var progressHeight = Math.Max(3, (int)(4 * bar.Scale));
			var progressX = (itemWidth - progressWidth) / 2;
			var progressY = trainingIcon.Bounds.Y + trainingIcon.Bounds.Height + (int)(2 * bar.Scale);
			trainingProgressBack.Bounds = new WidgetBounds(progressX, progressY, progressWidth, progressHeight);
			trainingProgressFill.Bounds = new WidgetBounds(progressX, progressY,
				(int)(progressWidth * trainingProgress), progressHeight);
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

		void UpdateTraining()
		{
			var player = world.LocalPlayer;
			if (player == null)
			{
				HideTraining();
				trainingProgress = 0f;
				return;
			}

			var selectedBuildings = world.Selection.Actors
				.Where(a => a.IsInWorld && !a.IsDead && a.Owner == player && a.Info.HasTraitInfo<BuildingInfo>());
			var queue = selectedBuildings
				.SelectMany(a => a.TraitsImplementing<ProductionQueue>())
				.Where(q => q.Enabled)
				.FirstOrDefault(q =>
				{
					var i = q.CurrentItem();
					if (i == null)
						return false;

					var info = world.Map.Rules.Actors[i.Item];
					return info.HasTraitInfo<PwUpgradeInfo>()
						|| (info.HasTraitInfo<IHealthInfo>()
							&& !info.HasTraitInfo<BuildingInfo>()
							&& !info.HasTraitInfo<PwItemInfo>());
				});
			var item = queue?.CurrentItem();
			if (item == null)
			{
				HideTraining();
				trainingProgress = 0f;
				return;
			}

			var sprite = TrainingSprite(item.Item);
			if (sprite == null)
			{
				HideTraining();
				trainingProgress = 0f;
				return;
			}

			trainingIcon.Visible = true;
			trainingProgressBack.Visible = true;
			trainingProgressFill.Visible = true;
			trainingIcon.GetSprite = () => sprite;
			trainingIcon.Item = item;
			var next = queue.AllQueued().Skip(1).FirstOrDefault();
			nextIcon.Item = next;
			var pending = next == null ? null : TrainingSprite(next.Item);
			nextIcon.GetSprite = () => pending;
			nextIcon.Visible = nextNumber.Visible = pending != null;
			trainingProgress = item.Done ? 1f : item.Started && item.TotalTime > 0
				? (float)(item.TotalTime - item.RemainingTime) / item.TotalTime
				: 0f;
			trainingProgress = trainingProgress.Clamp(0f, 1f);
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

		void HideTraining()
		{
			trainingIcon.Item = nextIcon.Item = null;
			nextIcon.Visible = nextNumber.Visible = false;
			trainingIcon.Visible = false;
			trainingProgressBack.Visible = false;
			trainingProgressFill.Visible = false;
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
