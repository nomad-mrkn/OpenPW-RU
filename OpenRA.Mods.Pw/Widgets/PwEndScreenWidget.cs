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
using System.Numerics;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	// The victory or defeat screen over the whole window (Mod change; PwEndScreenLogic adds it to the UI root): the
	// collection's picture fitted to the window, its blurred copy filling the margins, fading in. The picture carries
	// the message panel with its title (tools/end_screens.py); the widget writes the elapsed time and "Click to
	// continue" in the panel's lower part. Campaigns and private skirmishes show the results table.
	public class PwEndScreenWidget : Widget
	{
		// The picture's size and its panel in picture pixels: tools/end_screens.py PANEL (centre 1010, 416; 426 x 212).
		const int PictureWidth = 1248;
		const int PictureHeight = 832;
		const int FadeMilliseconds = 600;

		// Clicks this soon after it appears don't close it (a click meant for the battle).
		const int IgnoreInputMilliseconds = 800;

		static readonly Rectangle Panel = new(1010 - 213, 416 - 106, 426, 212);

		readonly World world;
		readonly Sprite picture;
		readonly Sprite back;
		readonly string defeatTitle;
		readonly string defeatMessage;
		readonly string elapsed;
		readonly string next;
		readonly long shownAt;
		readonly bool quitOnClose;
		readonly (string Name, Sprite Race, long[] Values)[] scores;
		readonly string[] headings;
		readonly string result;
		readonly Sheet resultSheet;
		readonly Sprite background;
		readonly Sprite title;
		readonly Sprite captions;
		readonly Sprite button;
		Rectangle continueButton;

		public PwEndScreenWidget(World world, string collection, int elapsedTicks)
		{
			this.world = world;
			picture = ChromeProvider.GetImage(collection, "picture");
			back = ChromeProvider.GetImage(collection, "back");
			if (collection == "end-defeat" && ((PwFileSystemLoader)Game.ModData.FileSystemLoader).UiLocale != "en")
			{
				defeatTitle = FluentProvider.GetMessage("options-winstate.defeat");
				defeatMessage = FluentProvider.GetMessage("label-end-defeat");
			}

			var seconds = elapsedTicks * world.Timestep / 1000;
			var time = seconds >= 3600 ? $"{seconds / 3600}:{seconds / 60 % 60:D2}:{seconds % 60:D2}" : $"{seconds / 60}:{seconds % 60:D2}";
			elapsed = FluentProvider.GetMessage("label-end-elapsed", "time", time);
			next = FluentProvider.GetMessage("label-end-continue");
			var campaign = PwCampaignProgress.IsCampaign(world.Map);
			quitOnClose = !world.IsReplay && world.Map.Visibility.HasFlag(MapVisibility.Lobby) && PwPrivateCheatSession.IsPrivateGame(world);
			if (quitOnClose || (campaign && !world.IsReplay))
			{
				result = FluentProvider.GetMessage(world.LocalPlayer.WinState == WinState.Won ? "options-winstate.victory" : "options-winstate.defeat");
				next = FluentProvider.GetMessage("pw-score-continue");
				headings = new[] { "product", "kill", "lost", "build", "ruin", "razing", "berry", "total" }
					.Select(key => FluentProvider.GetMessage("pw-score-" + key)).ToArray();
				var files = Game.ModData.DefaultFileSystem;
				var outcome = world.LocalPlayer.WinState == WinState.Won ? "win" : "def";
				if (files.TryOpen($"content|chrome/result-{world.LocalPlayer.Faction.InternalName}-{outcome}.png", out var stream))
				{
					using (stream)
						resultSheet = new Sheet(SheetType.BGRA, stream);
					background = Region(0, 0, 800, 600);
					if (((PwFileSystemLoader)Game.ModData.FileSystemLoader).UiLocale == "en")
					{
						title = Region(0, 600, 800, 64);
						captions = Region(0, 664, 800, 16);
						button = ChromeProvider.GetImage("briefing", "continue");
					}
				}

				var atlas = resultSheet == null ? new PwCampaignAtlas(files, "campaign-select") : null;
				// Campaign opponents occupy fixed, non-playable slots.
				scores = world.Players.Where(p => !p.NonCombatant && (campaign || p.PlayerReference.Playable))
					.OrderByDescending(p => p.WinState == WinState.Won)
					.ThenByDescending(p => p.PlayerActor.Trait<PwMatchStatistics>().Total)
					.Select(p =>
					{
						var stats = p.PlayerActor.Trait<PlayerStatistics>();
						var match = p.PlayerActor.Trait<PwMatchStatistics>();
						var race = p.Faction.InternalName switch { "primitive" => "pri", "tyrano" => "tyr", var r => r };
						var index = race switch { "pri" => 0, "elf" => 1, "tyr" => 2, "demon" => 3, _ => -1 };
						var icon = index < 0 ? null : atlas?.GetImage(race) ?? Region(128 * index, 700, 108, 24);
						return (p.ResolvedPlayerName, icon, new long[] { match.Produced, stats.UnitsKilled + match.WildlifeKilled,
							stats.UnitsDead, match.Built, stats.BuildingsDead, stats.BuildingsKilled + match.WildBuildingsDestroyed,
							match.Berries, match.Total });
					}).ToArray();
			}

			shownAt = Game.RunTime;
			FitWindow();
		}

		Sprite Region(int x, int y, int width, int height) =>
			new(resultSheet, new Rectangle(x, y, width, height), TextureChannel.RGBA);

		public override void Removed()
		{
			resultSheet?.Dispose();
			base.Removed();
		}

		void FitWindow()
		{
			var size = Game.Renderer.Resolution;
			Bounds = new WidgetBounds(0, 0, size.Width, size.Height);
		}

		public override void Tick()
		{
			if (!Game.IsCurrentWorld(world))
			{
				Parent?.RemoveChild(this);
				return;
			}

			FitWindow();
			if (!HasKeyboardFocus)
				TakeKeyboardFocus();
		}

		public override void Draw()
		{
			var size = Game.Renderer.Resolution;
			var alpha = Math.Min(1f, (Game.RunTime - shownAt) / (float)FadeMilliseconds);
			var renderer = Game.Renderer.RgbaSpriteRenderer;

			// The margins: the blurred copy covering the window.
			var backScale = Math.Max(size.Width / back.Size.X, size.Height / back.Size.Y);
			renderer.DrawSprite(back, new Vector3((size.Width - back.Size.X * backScale) / 2, (size.Height - back.Size.Y * backScale) / 2, 0),
				backScale, Vector3.One, alpha);

			if (scores != null)
			{
				if (background != null)
					DrawOutcome(size);
				else
					DrawScores(size);
				return;
			}

			// The picture, as large as fits, centred.
			var scale = Math.Min(size.Width / (float)PictureWidth, size.Height / (float)PictureHeight);
			var x = (size.Width - PictureWidth * scale) / 2;
			var y = (size.Height - PictureHeight * scale) / 2;
			renderer.DrawSprite(picture, new Vector3(x, y, 0), scale, Vector3.One, alpha);

			// The English heading and subtitle are part of the parchment texture.
			var centre = x + (Panel.X + Panel.Width / 2f) * scale;
			if (defeatTitle != null)
			{
				var top = y + Panel.Y * scale;
				WidgetUtils.FillRectWithColor(Rectangle.FromLTRB((int)(x + (Panel.Left + 8) * scale), (int)(top + 12 * scale),
					(int)(x + (Panel.Right - 8) * scale), (int)(top + 150 * scale)), Color.FromArgb(79, 68, 52));
				DrawCentred(Game.Renderer.Fonts["Title"], defeatTitle, centre, top + 68 * scale, Color.FromArgb(226, 214, 192));
				DrawCentred(Game.Renderer.Fonts["MediumBold"], defeatMessage, centre, top + 125 * scale, Color.FromArgb(214, 200, 176));
			}

			if (alpha < 1)
				return;

			// The two lines in the panel's lower part, as the mock-ups: 46 and 20 picture pixels above its bottom.
			var font = Game.Renderer.Fonts["MediumBold"];
			var bottom = y + Panel.Bottom * scale;
			DrawCentred(font, elapsed, centre, bottom - 46 * scale, Color.FromArgb(240, 230, 210));
			DrawCentred(font, next, centre, bottom - 20 * scale, Color.FromArgb(200, 190, 170));
		}

		void DrawOutcome(Size size)
		{
			var scale = Math.Min(size.Width / 800f, size.Height / 600f);
			var left = (size.Width - 800 * scale) / 2;
			var top = (size.Height - 600 * scale) / 2;
			var body = Game.Renderer.Fonts["Regular"];
			var bold = Game.Renderer.Fonts["MediumBold"];
			var gold = Color.FromArgb(255, 181, 80);
			var renderer = Game.Renderer.RgbaSpriteRenderer;
			void Image(Sprite sprite, int x, int y) => renderer.DrawSprite(sprite, new Vector3(left + x * scale, top + y * scale, 0), scale);
			Rectangle Box(int x, int y, int w, int h) => new((int)(left + x * scale), (int)(top + y * scale), (int)(w * scale), (int)(h * scale));
			Image(background, 0, 0);
			if (title != null)
				Image(title, 0, 0);
			else
			{
				DrawCentred(Game.Renderer.Fonts["Title"], result, left + 85 * scale, top + 20 * scale, gold);
				DrawCentred(bold, headings[7], left + 651 * scale, top + 50 * scale, gold);
			}

			// The 800 x 600 result repeats its column labels for each player.
			int[] columns = [148, 198, 248, 298, 348, 398, 513];
			var heading = captions == null ? PwScoreFonts.Heading(Game.Renderer.Fonts, headings.AsSpan(0, columns.Length), scale) : null;
			for (var row = 0; row < scores.Length; row++)
			{
				var (name, race, values) = scores[row];
				var y = 85 + 45 * row;
				if (captions != null)
					Image(captions, 0, y - 21);
				body.DrawTextWithContrast(WidgetUtils.TruncateText(name, (int)(140 * scale), body),
					new Vector2(left, top + (y - 17) * scale), Color.White, Color.Black, 1);
				if (race != null)
					Image(race, 10, y);

				for (var i = 0; i < columns.Length; i++)
				{
					var x = columns[i];
					var centre = left + (x + 20) * scale;
					if (heading != null)
						DrawCentred(heading, WidgetUtils.TruncateText(headings[i], PwScoreFonts.ColumnWidth(scale), heading),
							centre, top + (y - 11) * scale, gold);
					WidgetUtils.FillRectWithColor(Box(x, y, 40, 15), Color.FromArgb(61, 35, 117));
					WidgetUtils.FillRectWithColor(Box(x + 1, y + 1, 38, 13), Color.FromArgb(45, 28, 25));
					var maximum = scores.Max(r => r.Values[i]);
					if (maximum > 0 && values[i] > 0)
						WidgetUtils.FillRectWithColor(Box(x + 2, y + 2, (int)(36 * values[i] / maximum), 11), Color.FromArgb(193, 12, 6));
					DrawCentred(body, values[i].ToString(System.Globalization.CultureInfo.InvariantCulture), centre, top + (y + 7) * scale, Color.White);
				}

				DrawCentred(bold, values[7].ToString(System.Globalization.CultureInfo.InvariantCulture), left + 651 * scale, top + (y + 10) * scale, Color.White);
			}

			continueButton = Box(336, 540, 130, 36);
			if (button != null)
				Image(button, 336, 540);
			else
			{
				WidgetUtils.FillRectWithColor(continueButton, gold);
				WidgetUtils.FillRectWithColor(Box(338, 542, 126, 32), Color.FromArgb(51, 36, 22));
				DrawCentred(PwScoreFonts.Button(Game.Renderer.Fonts, next, scale), next, left + 401 * scale, top + 558 * scale, Color.White);
			}
		}

		void DrawScores(Size size)
		{
			var width = Math.Min(1120, size.Width - 32);
			var left = (size.Width - width) / 2;
			var top = Math.Max(8, size.Height / 14);
			var step = Math.Min(60, (size.Height - top - 158) / Math.Max(1, scores.Length));
			var playerWidth = width / 5;
			var column = (width - playerWidth) / headings.Length;
			var heading = Game.Renderer.Fonts["Bold"];
			var body = Game.Renderer.Fonts["MediumBold"];
			var gold = Color.FromArgb(255, 210, 129);
			var ink = Color.FromArgb(210, 35, 23, 14);
			DrawCentred(Game.Renderer.Fonts["Title"], result, size.Width / 2, top + 18, gold);
			var header = top + 60;
			WidgetUtils.FillRectWithColor(new Rectangle(left, header - 17, width, 34), ink);
			for (var i = 0; i < headings.Length; i++)
				DrawCentred(heading, headings[i], left + playerWidth + i * column + column / 2, header, gold);

			for (var row = 0; row < scores.Length; row++)
			{
				var (name, race, values) = scores[row];
				var y = header + 19 + row * step;
				WidgetUtils.FillRectWithColor(new Rectangle(left, y, width, step - 2), ink);
				DrawCentred(body, WidgetUtils.TruncateText(name, playerWidth - 10, body), left + playerWidth / 2, y + step / 4, Color.White);
				if (race != null)
				{
					var s = Math.Min((playerWidth - 14) / race.Size.X, (step / 2f - 4) / race.Size.Y);
					Game.Renderer.RgbaSpriteRenderer.DrawSprite(race, new Vector3(left + (playerWidth - race.Size.X * s) / 2, y + step / 2, 0), s);
				}

				for (var i = 0; i < values.Length; i++)
				{
					var x = left + playerWidth + i * column;
					var max = scores.Max(r => r.Values[i]);
					if (i < values.Length - 1 && max > 0 && values[i] > 0)
						WidgetUtils.FillRectWithColor(new Rectangle(x + 5, y + step / 2 - 9, (int)((column - 10) * values[i] / max), 18),
							Color.FromArgb(160, 41, 21));
					DrawCentred(body, values[i].ToString(System.Globalization.CultureInfo.InvariantCulture), x + column / 2, y + step / 2, i == values.Length - 1 ? gold : Color.White);
				}
			}

			continueButton = new Rectangle(size.Width / 2 - 98, size.Height - 65, 196, 39);
			WidgetUtils.FillRectWithColor(continueButton, gold);
			WidgetUtils.FillRectWithColor(new Rectangle(continueButton.X + 2, continueButton.Y + 2, 192, 35), Color.FromArgb(51, 36, 22));
			DrawCentred(heading, next, size.Width / 2, size.Height - 45, Color.White);
		}

		static void DrawCentred(SpriteFont font, string text, float centreX, float centreY, Color color)
		{
			var measure = font.Measure(text);
			font.DrawTextWithContrast(text, new Vector2(centreX - measure.X / 2f, centreY - measure.Y / 2f), color, Color.Black, 2);
		}

		bool Ready => Game.RunTime - shownAt >= IgnoreInputMilliseconds;

		public override bool HandleMouseInput(MouseInput mi)
		{
			// Everything under it is out of reach while it shows.
			if (scores == null)
			{
				if (mi.Event == MouseInputEvent.Up && Ready)
					Close();

				return true;
			}

			// Capture only fresh presses on Continue. A release from the battle or the fade must not dismiss the table.
			if (mi.Event == MouseInputEvent.Down && mi.Button == MouseButton.Left)
			{
				if (Ready && continueButton.Contains(mi.Location))
					TakeMouseFocus(mi);
				else
					YieldMouseFocus(mi);
			}
			else if (mi.Event == MouseInputEvent.Up && HasMouseFocus)
			{
				YieldMouseFocus(mi);
				if (mi.Button == MouseButton.Left && continueButton.Contains(mi.Location))
					Close();
			}

			return true;
		}

		public override bool HandleKeyPress(KeyInput e)
		{
			if (e.Key is not (Keycode.ESCAPE or Keycode.RETURN or Keycode.SPACE))
				return false;

			if (e.Event == KeyInputEvent.Down && !e.IsRepeat && Ready)
				Close();

			return true;
		}

		void Close()
		{
			YieldKeyboardFocus();
			Parent?.RemoveChild(this);

			if (quitOnClose)
			{
				IngameMenuLogic.OnQuit(world);
				return;
			}

			// The in-game menu (statistics, leave), unless one is open already.
			var menuRoot = Ui.Root.GetOrNull("MENU_ROOT");
			if (menuRoot != null && menuRoot.Children.Count == 0)
				Ui.Root.GetOrNull<MenuButtonWidget>("OPTIONS_BUTTON")?.OnClick?.Invoke();
		}
	}
}
