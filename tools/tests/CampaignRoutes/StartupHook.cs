// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Mods.Pw;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Traits;
using OpenRA.Widgets;

// Use a disposable support directory. Headless campaign scripts skip the progress write.
public static class StartupHook
{
	static bool advancing;
	static string source;

	public static void Initialize() => Game.AfterGameStart += Start;

	static string Required(string key) => Environment.GetEnvironmentVariable("OPENPW_ROUTE_" + key)
		?? throw new InvalidOperationException($"Missing OPENPW_ROUTE_{key}.");

	static void Start()
	{
		var world = ((WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null)).World;
		if (!advancing && world.Type != WorldType.Regular)
			return;

		if (!Game.IsHeadless || world.IsReplay)
			throw new InvalidOperationException("Expected a Null platform campaign.");

		var folder = Path.GetFileName(world.Map.Package.Name.TrimEnd('/', '\\'));
		var destination = Required("DESTINATION");
		if (advancing)
		{
			Game.RunAfterDelay(500, () =>
			{
				var ok = false;
				if (world.Type == WorldType.Shellmap)
				{
					void CompletePrompt(string id)
					{
						var prompt = Ui.CurrentWindow();
						if (prompt?.Id != id)
							throw new InvalidOperationException($"Expected {id}, found {prompt?.Id}.");

						Console.WriteLine($"Completing {id}.");
						Sync.RunUnsynced(world, prompt.Get<ButtonWidget>("CONTINUE_BUTTON").OnClick);
					}

					if (IntroductionPromptLogic.ShouldShowPrompt())
						CompletePrompt("MAINMENU_INTRODUCTION_PROMPT");
					if (SystemInfoPromptLogic.ShouldShowPrompt())
						CompletePrompt("MAINMENU_SYSTEM_INFO_PROMPT");

					var single = Ui.Root.Get("SINGLEPLAYER_MENU");
					var main = Ui.Root.Get("MAIN_MENU");
					ok = destination == "single" && single.IsVisible() && !main.IsVisible();
					if (source == "elf-09")
					{
						Sync.RunUnsynced(world, single.Get<ButtonWidget>("CAMPAIGN_BUTTON").OnClick);
						var tribe = Ui.Root.Get("TRIBE_SELECT");
						Sync.RunUnsynced(world, tribe.Get<ButtonWidget>("TRIBE_ELF").OnClick);
						var ten = tribe.Get<ButtonWidget>("MISSION_10");
						ok &= tribe.IsVisible() && tribe.Get("TRIBE_MISSIONS").IsVisible() && ten.IsVisible() && !ten.IsDisabled();
						Console.WriteLine($"Elf X available after IX: {ok}.");
						Sync.RunUnsynced(world, tribe.Get<ButtonWidget>("TRIBE_EXIT").OnClick);
					}

					Sync.RunUnsynced(world, single.Get<ButtonWidget>("BACK_BUTTON").OnClick);
					ok &= !single.IsVisible() && main.IsVisible();
				}
				else
				{
					ok = folder == destination && world.WorldTick > 0 && world.LocalPlayer.WinState == WinState.Undefined;
					var closed = false;
					var briefing = new PwBriefingWidget(world, world.WorldActor.Info.TraitInfo<PwBriefingInfo>(), () => closed = true);
					var page = typeof(PwBriefingWidget).GetField("page", BindingFlags.NonPublic | BindingFlags.Instance);
					foreach (var key in new[] { Keycode.RETURN, Keycode.SPACE, Keycode.ESCAPE })
					{
						if (!briefing.HandleKeyPress(new KeyInput { Key = key, Event = KeyInputEvent.Down, IsRepeat = true })
							|| closed || (int)page.GetValue(briefing) != 0)
							throw new InvalidOperationException($"Held {key} changed the next briefing.");
					}

					briefing.HandleKeyPress(new KeyInput { Key = Keycode.ESCAPE, Event = KeyInputEvent.Down });
					ok &= closed;
				}

				Game.EndTest(ok ? RunStatus.Success : RunStatus.TestFailed, $"Route to {destination} via {folder} passed={ok}.");
			});
			return;
		}

		source = folder;
		var won = Required("OUTCOME") switch
		{
			"won" => true,
			"lost" => false,
			_ => throw new InvalidOperationException("Expected won or lost.")
		};
		var player = world.LocalPlayer;
		void Finish()
		{
			if (world.WorldTick < 5)
			{
				Game.RunAfterDelay(10, Finish);
				return;
			}

			var objectives = player.PlayerActor.Trait<MissionObjectives>();
			if (won)
			{
				PwCampaignProgress.MarkWon(folder);
				objectives.MarkCompleted(player, 0);
			}
			else
				objectives.MarkFailed(player, 0);
		}

		var started = Game.RunTime;
		world.GameOver += () => Console.WriteLine($"GameOver at W{world.WorldTick} after {Game.RunTime - started} ms.");
		void CheckResult()
		{
			var result = Ui.Root.Children.OfType<PwEndScreenWidget>().SingleOrDefault();
			if (result == null)
			{
				Game.RunAfterDelay(10, CheckResult);
				return;
			}

			if (!world.IsGameOver)
				throw new InvalidOperationException("Campaign results accepted input before GameOver.");

			if (player.WinState != (won ? WinState.Won : WinState.Lost))
				throw new InvalidOperationException("Unexpected campaign outcome.");

			var route = typeof(PwCampaignProgress).Assembly.GetType("OpenRA.Mods.Pw.Widgets.Logic.PwCampaignContinuation")
				.GetMethod("Route", BindingFlags.NonPublic | BindingFlags.Static);
			var parts = folder.Split('-');
			var (_, movie) = ((string, string))route.Invoke(null, [world, parts[0], int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)]);
			if ((movie ?? "none") != Required("MOVIE"))
				throw new InvalidOperationException($"Unexpected movie for {folder}: {movie}.");

			var phase = typeof(PwEndScreenWidget).GetField("phase", BindingFlags.NonPublic | BindingFlags.Instance);
			void Advance()
			{
				var scores = phase.GetValue(result).ToString() == "Scores";
				advancing = scores;
				Sync.RunUnsynced(world, () =>
				{
					if (!Ui.HandleKeyPress(new KeyInput { Key = Keycode.RETURN, Event = KeyInputEvent.Down }))
						throw new InvalidOperationException("Result ignored Return.");
					Ui.HandleKeyPress(new KeyInput { Key = Keycode.RETURN, Event = KeyInputEvent.Up });
				});
				if (!scores)
					Game.RunAfterDelay(1000, Advance);
			}

			Advance();
		}

		Game.RunAfterDelay(10, CheckResult);
		Game.RunAfterDelay(30000, () => Game.EndTest(RunStatus.TestFailed, "Campaign route timed out."));
		Game.RunAfterDelay(10, Finish);
	}
}
