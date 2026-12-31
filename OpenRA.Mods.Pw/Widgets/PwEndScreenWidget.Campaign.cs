// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.Numerics;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	public partial class PwEndScreenWidget
	{
		enum Phase { Scores, Outcome, Story }

		Phase phase;
		Sheet outcomeSheet;
		Sprite plaque, outcomeLabel, outcomeButton, outcomePressed, recapButton, recapPressed;
		PwBriefingWidget recap;
		Widget hud, menu;
		Func<bool> previousVisibility, previousMenuVisibility;
		internal Action RestorePlayerUi { private get; init; }

		internal void ShowCampaignOutcome()
		{
			if (!campaign || scores == null || world.IsReplay || phase != Phase.Scores || closed)
				return;

			phase = Phase.Outcome;
			Ui.MouseFocusWidget?.YieldMouseFocus(default);
			// Cover any menu already open at the end of the mission.
			menu = Ui.Root.GetOrNull("MENU_ROOT");
			if (menu != null)
			{
				previousMenuVisibility = menu.IsVisible;
				menu.IsVisible = () => false;
			}

			var won = world.LocalPlayer.WinState == WinState.Won;
			var files = Game.ModData.DefaultFileSystem;
			var plaqueTop = outcomeSheet == null ? 0 : 256;
			if (outcomeSheet == null && files.TryOpen("content|chrome/campaign-outcome.png", out var stream))
			{
				using (stream)
					outcomeSheet = new Sheet(SheetType.BGRA, stream);
			}

			if (outcomeSheet != null)
			{
				Sprite Cut(int x, int y, int width, int height) =>
					new(outcomeSheet, new Rectangle(x, plaqueTop + y, width, height), TextureChannel.RGBA);
				plaque = Cut(0, 0, 293, 175);
				if (nativeLabels)
				{
					outcomeLabel = won ? Cut(300, 0, 81, 33) : Cut(300, 36, 128, 33);
					outcomeButton = Cut(0, 176, 103, 35);
					outcomePressed = Cut(104, 176, 103, 35);
					recapButton = Cut(0, 212, 103, 35);
					recapPressed = Cut(104, 212, 103, 35);
				}
			}
			else if (nativeLabels)
			{
				// Existing conversions have the title in the result sheet and the button in the briefing.
				if (resultSheet != null)
					outcomeLabel = Region(0, 600, won ? 81 : 128, 33);
				var collection = $"briefing-{world.LocalPlayer.Faction.InternalName}";
				if (files.Exists($"content|chrome/{collection}.png"))
					outcomeButton = outcomePressed = recapButton = recapPressed = ChromeProvider.GetImage(collection, "continue");
			}

			shownAt = Game.RunTime;
		}

		void AdvanceCampaignPage()
		{
			shownAt = Game.RunTime;
			continueButton = default;
			var player = world.LocalPlayer;
			var outro = player.PlayerActor.TraitOrDefault<PwCampaignOutro>();
			if (phase == Phase.Outcome && player.WinState == WinState.Won &&
				world.WorldActor.Info.TraitInfoOrDefault<PwBriefingInfo>() is { } info &&
				Game.ModData.MapCache[world.Map.Uid].TryGetMessage("ending", out var story) && !string.IsNullOrWhiteSpace(story))
			{
				phase = Phase.Story;
				recap = new PwBriefingWidget(world, info, AdvanceCampaignPage, story);
				world.WorldActor.Trait<PwBriefing>().ShowingRecap = true;
				hud = Ui.Root.GetOrNull("INGAME_ROOT");
				if (hud != null)
				{
					previousVisibility = hud.IsVisible;
					hud.IsVisible = () => false;
				}

				if (outro?.Interactive == true)
				{
					var delay = (int)Math.Max(0, outro.NarrationReadyAt - Game.RunTime);
					Game.RunAfterDelay(delay, () =>
					{
						if (recap != null && Game.IsCurrentWorld(world) && !world.Disposing)
							outro.PlayVoice(world);
					});
				}
				return;
			}

			EndRecap();
			phase = Phase.Scores;
			if (outro?.Interactive == true)
			{
				// Two quick presses can reach the table before the victory cue ends.
				var delay = (int)Math.Max(0, outro.NarrationReadyAt - Game.RunTime);
				Game.RunAfterDelay(delay, () =>
				{
					if (!closed && Game.IsCurrentWorld(world) && !world.Disposing)
						world.WorldActor.TraitOrDefault<PwRaceMusic>()?.PlayScoreMusic();
				});
			}
		}

		void EndRecap()
		{
			if (recap == null)
				return;

			if (hud != null)
				hud.IsVisible = previousVisibility;
			if (Game.IsCurrentWorld(world) && !world.Disposing)
			{
				world.WorldActor.Trait<PwBriefing>().ShowingRecap = false;
				world.LocalPlayer.PlayerActor.TraitOrDefault<PwCampaignOutro>()?.StopVoice();
			}

			recap.Dispose();
			recap = null;
		}

		void DrawCampaignPage(Size size)
		{
			var scale = Math.Min(size.Width / 800f, size.Height / 600f);
			var left = (size.Width - 800 * scale) / 2;
			var top = (size.Height - 600 * scale) / 2;
			void Image(Sprite sprite, int x, int y) =>
				Game.Renderer.RgbaSpriteRenderer.DrawSprite(sprite, new Vector3(left + x * scale, top + y * scale, 0), scale);
			Rectangle Box(int x, int y, int w, int h) => new((int)(left + x * scale), (int)(top + y * scale), (int)(w * scale), (int)(h * scale));
			var gold = Color.FromArgb(255, 181, 80);
			var dark = Color.FromArgb(51, 36, 22);
			var story = phase == Phase.Story;
			if (story)
				recap.DrawPage(true);
			else
			{
				if (plaque != null)
					Image(plaque, 254, 213);
				else
				{
					WidgetUtils.FillRectWithColor(Box(254, 213, 293, 175), gold);
					WidgetUtils.FillRectWithColor(Box(256, 215, 289, 171), dark);
				}

				if (outcomeLabel != null)
					Image(outcomeLabel, 324, 253);
				else
					DrawCentred(Game.Renderer.Fonts["Title"], result, left + 400 * scale, top + 270 * scale, gold);
			}

			var x = story ? 354 : 348;
			var y = story ? 550 : 333;
			continueButton = Box(x, y, 103, 35);
			var pressed = HasMouseFocus || shortcutPressedAt != null;
			var image = story ? pressed ? recapPressed : recapButton : pressed ? outcomePressed : outcomeButton;
			if (image != null)
				Image(image, x, y);
			else
			{
				WidgetUtils.FillRectWithColor(continueButton, gold);
				WidgetUtils.FillRectWithColor(Box(x + 2, y + 2, 99, 31), dark);
				var font = PwScoreFonts.Button(Game.Renderer.Fonts, next, scale * 99 / 126);
				DrawCentred(font, next, left + (x + 51) * scale, top + (y + 17) * scale, Color.White);
			}
		}
	}
}
