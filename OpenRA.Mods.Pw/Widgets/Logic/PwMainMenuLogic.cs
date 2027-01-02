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
using System.IO;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// Lays the main menu out on the original screen (Main.mnt, chrome/main-menu.yaml) every tick, so it follows any
	// window size: the 800x600 background scaled to fit the window and centred; the picture buttons, the version and
	// the panel in the middle (the submenus and the Settings and Extras buttons) on their original spots, scaled with
	// it. Each picture button draws its original art for its state. Runs beside MainMenuLogic, which does what they do;
	// the Credits picture opens the credits and the eye plays locally installed opening movies.
	public class PwMainMenuLogic : ChromeLogic
	{
		const string Collection = "main-menu";
		const string CampaignCollection = "campaign-select";
		const int ScreenWidth = 800;
		const int ScreenHeight = 600;
		const int MissionsPerRace = 12;
		const int SceneMilliseconds = 5500;

		static readonly string[] Races = { "primitive", "elf", "tyrano", "demon" };

		readonly Widget surround, background, mainMenu, menus, panelButtons, version, singleplayer;
		readonly StretchedImageWidget scene;
		readonly ColorBlockWidget shade;
		readonly (ButtonWidget Button, string Area)[] pictures;

		// The tribe selection (TRIBE_SELECT): its buttons with their image (and area) names in campaign-select, in the
		// order of the tribes' pictures (pic-0 to pic-4, Exit's the landscape), and the race each starts (none: Exit).
		readonly Widget tribe, tribeSurround, tribeBackground, tribeMissions, tribePanel;
		readonly LabelWidget tribeTitle;
		readonly StretchedImageWidget tribePicture;
		readonly PwCampaignAtlas tribeAtlas;
		readonly (ButtonWidget Button, string Image, string Race)[] tribeButtons;
		readonly ButtonWidget[] missionButtons;
		static bool started;
		bool tribeOpen;
		string race;

		[ObjectCreator.UseCtor]
		public PwMainMenuLogic(Widget widget)
		{
			surround = widget.Get("SURROUND");
			background = widget.Get("BACKGROUND");
			mainMenu = widget.Get("MAIN_MENU");
			menus = widget.Get("MENUS");
			panelButtons = widget.Get("PANEL_BUTTONS");
			version = widget.Get("VERSION_LABEL");
			tribe = widget.Get("TRIBE_SELECT");
			tribeSurround = tribe.Get("TRIBE_SURROUND");
			tribeBackground = tribe.Get("TRIBE_BACKGROUND");
			tribePicture = tribe.Get<StretchedImageWidget>("TRIBE_PICTURE");
			tribeMissions = tribe.Get("TRIBE_MISSIONS");
			tribePanel = tribeMissions.Get("TRIBE_MISSIONS_PANEL");
			tribeTitle = tribeMissions.Get<LabelWidget>("TRIBE_MISSIONS_TITLE");
			tribeButtons = new[]
			{
				(tribe.Get<ButtonWidget>("TRIBE_PRI"), "pri", "primitive"),
				(tribe.Get<ButtonWidget>("TRIBE_ELF"), "elf", "elf"),
				(tribe.Get<ButtonWidget>("TRIBE_TYR"), "tyr", "tyrano"),
				(tribe.Get<ButtonWidget>("TRIBE_DEMON"), "demon", "demon"),
				(tribe.Get<ButtonWidget>("TRIBE_EXIT"), "exit", null),
			};
			missionButtons = Enumerable.Range(1, MissionsPerRace).Select(n => tribeMissions.Get<ButtonWidget>($"MISSION_{n:00}")).ToArray();

			// Development builds have no version, only the SDK's placeholder.
			var modVersion = Game.ModData.Manifest.Metadata.Version;
			version.IsVisible = () => !modVersion.Contains("DEV_VERSION", StringComparison.Ordinal);

			pictures = new[]
			{
				(mainMenu.Get<ButtonWidget>("SINGLEPLAYER_BUTTON"), "single"),
				(mainMenu.Get<ButtonWidget>("MULTIPLAYER_BUTTON"), "multi"),
				(mainMenu.Get<ButtonWidget>("INTRO_BUTTON"), "replay"),
				(mainMenu.Get<ButtonWidget>("MAIN_CREDITS_BUTTON"), "credit"),
				(mainMenu.Get<ButtonWidget>("QUIT_BUTTON"), "quit"),
			};

			foreach (var (button, image) in pictures)
			{
				var b = button;
				b.Get<StretchedImageWidget>("ART").GetImageName = () =>
				{
					if (b.IsDisabled())
						return image + "-disabled";

					if (b.Depressed)
						return image + "-pressed";

					var hover = Ui.MouseOverWidget == b || b.Children.Contains(Ui.MouseOverWidget);
					return hover ? image + "-hover" : image;
				};
			}

			var intro = pictures[2].Button;
			var installed = PwIntroWidget.Installed();
			intro.IsDisabled = () => !installed;
			intro.OnClick = PwIntroWidget.Start;
			if (!started && !Game.IsHeadless)
			{
				started = true;
				if (installed)
					Game.RunAfterTick(PwIntroWidget.Start);
			}

			intro.GetTooltipText = () => FluentProvider.GetMessage(installed ? "button-main-menu-intro" : "tooltip-main-menu-intro-unavailable");

			// As the Extras menu's Credits button: the stock MainMenuLogic set that one up already.
			var credits = widget.Get("EXTRAS_MENU").Get<ButtonWidget>("CREDITS_BUTTON");
			pictures[3].Button.OnClick = () => PwIntroWidget.Credits(credits.OnClick);

			// Mod change: the Single Player menu's Missions (the engine's mission browser) gives way to Campaign, which
			// opens the tribe selection as the original's (Select.mnt): a tribe's picture while its button is hovered, and
			// a tribe with multiple playable missions shows its grid. A fresh tribe goes straight to mission options.
			singleplayer = menus.Get("SINGLEPLAYER_MENU");
			var singleplayerShown = singleplayer.IsVisible;
			singleplayer.IsVisible = () => singleplayerShown() && !tribeOpen;
			singleplayer.Get("MISSIONS_BUTTON").IsVisible = () => false;
			singleplayer.Get<ButtonWidget>("CAMPAIGN_BUTTON").OnClick = () =>
			{
				tribeOpen = true;
				race = null;
			};

			tribe.IsVisible = () => tribeOpen;
			tribeAtlas = new PwCampaignAtlas(Game.ModData.DefaultFileSystem, CampaignCollection);
			scene = widget.Get<StretchedImageWidget>("MENU_SCENE");
			shade = widget.Get<ColorBlockWidget>("MENU_SHADE");
			scene.IsVisible = shade.IsVisible = () => mainMenu.IsVisible() || singleplayer.IsVisible();

			// Crop the existing atlas once for the wide menu opening. Keep the top
			// of the Tyrano portrait and centre the dinosaur and landscape scenes.
			Sprite Scene(Sprite sprite, bool portrait = false)
			{
				var b = sprite.Bounds;
				var height = b.Width * 5 / 12;
				var top = portrait ? b.Y : b.Y + (b.Height - height) / 2;
				return new Sprite(sprite.Sheet, new Rectangle(b.X, top, b.Width, height), sprite.Channel);
			}

			var scenes = new[]
			{
				Scene(tribeAtlas.GetImage("pic-2"), true),
				Scene(ChromeProvider.GetImage(CampaignCollection, "area-pic")),
				Scene(tribeAtlas.GetImage("pic-4")),
			};

			var start = Game.RunTime;
			scene.GetImage = _ => scenes[(Game.RunTime - start) / SceneMilliseconds % scenes.Length];
			shade.GetColor = () =>
			{
				var phase = (Game.RunTime - start) % SceneMilliseconds;
				var edge = Math.Min(phase, SceneMilliseconds - phase);
				var fade = Game.RunTime - start < SceneMilliseconds / 2 ? 0 : Math.Max(0, 500 - edge);
				return Color.FromArgb(130 + (int)(125 * fade / 500), 0, 0, 0);
			};

			tribePicture.GetImage = tribeAtlas.GetImage;
			bool Hover(ButtonWidget b) => Ui.MouseOverWidget == b || b.Children.Contains(Ui.MouseOverWidget);
			tribePicture.GetImageName = () =>
			{
				var shown = Array.FindIndex(tribeButtons, t => Hover(t.Button) && !t.Button.IsDisabled());
				if (shown < 0 && race != null)
					shown = Array.FindIndex(tribeButtons, t => t.Race == race);

				return shown < 0 ? null : "pic-" + shown;
			};

			tribePicture.IsVisible = () => tribePicture.GetImageName() != null;
			foreach (var (button, image, r) in tribeButtons)
			{
				var b = button;
				var art = b.Get<StretchedImageWidget>("ART");
				art.GetImage = tribeAtlas.GetImage;
				art.GetImageName = () =>
				{
					if (b.IsDisabled())
						return image + "-disabled";

					return b.Depressed || Hover(b) || (r != null && r == race) ? image + "-hover" : image;
				};

				// A button shows a tooltip whenever it has a tooltip function (by default one for its TooltipText), even an
				// empty one: only an unconverted campaign's button keeps one.
				b.GetTooltipText = null;
				if (r == null)
				{
					b.OnClick = () => tribeOpen = false;
					continue;
				}

				b.IsDisabled = () => CampaignMap(PwCampaignProgress.Folder(r, 1)) == null;
				if (b.IsDisabled())
					b.GetTooltipText = () => FluentProvider.GetMessage("tooltip-campaign-unavailable");

				b.OnClick = () =>
				{
					if (CampaignMap(PwCampaignProgress.Folder(r, 1)) is not { } first)
						return;

					// Preserve the selected tribe when Back closes the options window.
					race = r;
					PwCampaignProgress.Refresh();
					for (var number = 2; number <= MissionsPerRace; number++)
						if (PwCampaignProgress.IsOpen(r, number) && CampaignMap(PwCampaignProgress.Folder(r, number)) != null)
							return;

					OpenMissionOptions(first);
				};
			}

			tribeMissions.IsVisible = () => race != null;
			var raceNames = Races.ToDictionary(r => r, r => FluentProvider.GetMessage("button-campaign-" + r));
			tribeTitle.GetText = () => race == null ? "" : FluentProvider.GetMessage("label-campaign-missions", "race", raceNames[race]);
			for (var n = 0; n < missionButtons.Length; n++)
			{
				var number = n + 1;
				var button = missionButtons[n];
				var text = FluentProvider.GetMessage("button-campaign-mission", "number", number);
				button.GetText = () => text;
				MapPreview Map() => race == null ? null : CampaignMap(PwCampaignProgress.Folder(race, number));
				button.IsVisible = () => Map() != null;
				button.IsDisabled = () => !PwCampaignProgress.IsOpen(race, number);
				button.GetTooltipText = () => button.IsDisabled()
					? FluentProvider.GetMessage("tooltip-campaign-mission-locked", "previous", number - 1)
					: Map()?.Title;
				button.OnClick = () =>
				{
					if (Map() is { } map && !button.IsDisabled())
						OpenMissionOptions(map);
				};
			}

			// Mod change: Exit stays on the submenus too (Single Player, Extras, Map Editor), not only on the main
			// screen. MainMenuLogic finds it under MAIN_MENU (hidden on the submenus), so it moves out afterwards.
			var quit = pictures[4].Button;
			var submenus = new[] { singleplayer, menus.Get("EXTRAS_MENU"), menus.Get("MAP_EDITOR_MENU") };
			mainMenu.RemoveChild(quit);
			widget.AddChild(quit);
			quit.IsVisible = () => !tribeOpen && (mainMenu.IsVisible() || Array.Exists(submenus, m => m.IsVisible()));

			Layout();
		}

		public override void Tick() => Layout();

		// A campaign mission converted by the installer (maps/<race>-<nn>/ of the content folder), by its folder name.
		static MapPreview CampaignMap(string folder) =>
			Game.ModData.MapCache.FirstOrDefault(m => m.Status == MapStatus.Available && m.Path != null
				&& string.Equals(Path.GetFileName(m.Path.TrimEnd('/', '\\')), folder, StringComparison.OrdinalIgnoreCase));

		static void OpenMissionOptions(MapPreview map)
		{
			Game.OpenWindow("MISSIONBROWSER_PANEL", new WidgetArgs
			{
				{ "initialMap", map.Uid },
				{ "restrictToInitialMap", true },
				{ "onExit", () => { } },
				{ "onStart", () => { } },
			});
		}

		void Layout()
		{
			var window = Game.Renderer.Resolution;
			var scale = Math.Min((float)window.Width / ScreenWidth, (float)window.Height / ScreenHeight);
			var left = (int)((window.Width - ScreenWidth * scale) / 2);
			var top = (int)((window.Height - ScreenHeight * scale) / 2);

			// A region of the original screen on the window.
			Rectangle Area(string name)
			{
				var r = ChromeProvider.TryGetImage(Collection, "area-" + name)?.Bounds ?? Rectangle.Empty;
				var x = left + (int)(r.X * scale);
				var y = top + (int)(r.Y * scale);
				return new Rectangle(x, y, left + (int)(r.Right * scale) - x, top + (int)(r.Bottom * scale) - y);
			}

			surround.Bounds = new WidgetBounds(0, 0, window.Width, window.Height);
			mainMenu.Bounds = new WidgetBounds(0, 0, window.Width, window.Height);
			background.Bounds = Bounds(Area("bg"));

			foreach (var (button, area) in pictures)
			{
				button.Bounds = Bounds(Area(area));
				button.Get("ART").Bounds = new WidgetBounds(0, 0, button.Bounds.Width, button.Bounds.Height);
			}

			// The panel: the submenus centred in it, the Settings and Extras buttons at its bottom right.
			var panel = Area("bink");
			scene.Bounds = shade.Bounds = new WidgetBounds(panel.X, panel.Y, panel.Width - (int)(4 * scale), panel.Height - (int)(7 * scale));
			menus.Bounds = new WidgetBounds(panel.X + (panel.Width - menus.Bounds.Width) / 2,
				panel.Y + (panel.Height - menus.Bounds.Height) / 2, menus.Bounds.Width, menus.Bounds.Height);
			var quit = pictures[4].Button.Bounds;
			var strip = singleplayer.Bounds;
			singleplayer.Bounds = new WidgetBounds(Math.Min((menus.Bounds.Width - strip.Width) / 2, quit.X - menus.Bounds.X - strip.Width),
				quit.Y - menus.Bounds.Y + (quit.Height - strip.Height) / 2, strip.Width, strip.Height);
			panelButtons.Bounds = new WidgetBounds(panel.Right - panelButtons.Bounds.Width, panel.Bottom - panelButtons.Bounds.Height,
				panelButtons.Bounds.Width, panelButtons.Bounds.Height);

			LayoutTribeSelect(window, scale, left, top);

			var versionArea = Area("version");
			version.Bounds = new WidgetBounds(versionArea.X - 200, versionArea.Y, versionArea.Width + 200, versionArea.Height);
		}

		// The tribe selection on the window as the main menu (the original's 800x600 screen scaled); the missions of the
		// chosen tribe on a panel over the bottom of its picture, three to a row.
		void LayoutTribeSelect(Size window, float scale, int left, int top)
		{
			Rectangle Area(string name, bool button = false)
			{
				var r = ChromeProvider.Collections[CampaignCollection].Regions["area-" + name];
				if (button)
				{
					var width = tribeAtlas.GetImage(name).Bounds.Width;
					// The wider Russian Elf and Exit art must cover the labels baked into its background.
					r = (name, width) switch
					{
						("elf", 113) => new Rectangle(614, 254, width, r.Height),
						("exit", 110) => new Rectangle(610, 495, width, r.Height),
						_ => new Rectangle(r.X + (r.Width - width) / 2, r.Y, width, r.Height),
					};
				}
				var x = left + (int)(r.X * scale);
				var y = top + (int)(r.Y * scale);
				return new Rectangle(x, y, left + (int)(r.Right * scale) - x, top + (int)(r.Bottom * scale) - y);
			}

			tribe.Bounds = new WidgetBounds(0, 0, window.Width, window.Height);
			tribeSurround.Bounds = tribe.Bounds;
			tribeBackground.Bounds = Bounds(Area("bg"));
			var picture = Area("pic");
			tribePicture.Bounds = Bounds(picture);
			foreach (var (button, image, _) in tribeButtons)
			{
				button.Bounds = Bounds(Area(image, button: true));
				button.Get("ART").Bounds = new WidgetBounds(0, 0, button.Bounds.Width, button.Bounds.Height);
			}

			const int Gap = 6, Rows = 4, Columns = 3, ButtonHeight = 24, TitleHeight = 28;
			const int Height = TitleHeight + Rows * (ButtonHeight + Gap) + Gap;
			var width = Math.Min(picture.Width - 2 * Gap, 420);
			tribeMissions.Bounds = new WidgetBounds(picture.X + (picture.Width - width) / 2, picture.Bottom - Height - Gap, width, Height);
			tribePanel.Bounds = new WidgetBounds(0, 0, width, Height);
			tribeTitle.Bounds = new WidgetBounds(0, 2, width, ButtonHeight);
			var buttonWidth = (width - (Columns + 1) * Gap) / Columns;
			for (var i = 0; i < missionButtons.Length; i++)
				missionButtons[i].Bounds = new WidgetBounds(Gap + i % Columns * (buttonWidth + Gap), TitleHeight + i / Columns * (ButtonHeight + Gap),
					buttonWidth, ButtonHeight);
		}

		static WidgetBounds Bounds(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);
	}
}
