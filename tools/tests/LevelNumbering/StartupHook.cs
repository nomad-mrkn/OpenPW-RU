// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.Reflection;
using System.Text;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;
using OpenRA.Widgets;

#pragma warning disable CA1050 // .NET looks up StartupHook in the global namespace.
public static class StartupHook
{
	public static void Initialize()
	{
		Console.OutputEncoding = Encoding.UTF8;
		Game.AfterGameStart += () =>
		{
			var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			var world = renderer.World;
			if (world.Type == WorldType.Regular)
				Game.RunAfterTick(() => Probe(world));
		};
	}

	static void Probe(World world)
	{
		Check(Game.IsHeadless, "Null platform");
		var actors = world.WorldActor.Trait<SpawnMapActors>().Actors;
		var worker = actors["Worker"];
		var cheatWorker = actors["CheatWorker"];
		var target = actors["Target"];
		var levels = worker.Trait<PwLevels>();
		var cheatLevels = cheatWorker.Trait<PwLevels>();
		var widgets = Ui.Root.Get("PLAYER_WIDGETS");
		var label = widgets.Get("SELECTION_PANEL").Get<LabelWithTooltipWidget>("LEVEL");
		var experience = widgets.Get("SELECTION_PANEL").Get<LabelWithTooltipWidget>("EXPERIENCE");
		var chat = widgets.Get<TextFieldWidget>("CHAT_TEXTFIELD");
		var russian = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE") == "ru";

		void Select(Actor actor) => world.Selection.Combine(world, [actor], false, true);

		void Stat(PwLevels trait, int level, int xp, string checkpoint)
		{
			Check(trait.Level == level - 1 && trait.Experience == xp && trait.ExperiencePerLevel == 10,
				$"{checkpoint}: simulation level {level - 1}, XP {xp}/10");
			Sync.RunUnsynced(world, Ui.Tick);
			var actual = $"{label.GetText()} {experience.GetText()}".Replace("\u2068", "").Replace("\u2069", "");
			var expected = russian ? $"Уровень {level} Опыт {xp}/10" : $"Level {level} Exp. {xp}/10";
			Check(label.IsVisible() && experience.IsVisible() && actual == expected, $"{checkpoint}: expected '{expected}', got '{actual}'");
		}

		Select(worker);
		Stat(levels, 1, 0, "spawn");
		levels.GiveExperience(9);
		Stat(levels, 1, 9, "below threshold");
		Check(!worker.Owner.IsAlliedWith(target.Owner) && target.Trait<Health>().HP == 1, "hostile one-hit combat target");
		world.IssueOrder(new Order("Attack", worker, Target.FromActor(target), false));
		WaitFor(() => target.IsDead, () =>
		{
			Stat(levels, 2, 0, "combat kill crosses threshold");
			for (var displayed = 3; displayed <= 9; displayed++)
			{
				levels.GiveExperience(10);
				Stat(levels, displayed, 0, "ordinary progression");
			}

			levels.GiveExperience(13);
			Stat(levels, 10, 0, "ordinary maximum discards excess XP");
			levels.GiveExperience(10);
			Stat(levels, 10, 0, "XP stays zero at cap");

			Select(cheatWorker);
			Stat(cheatLevels, 1, 0, "second worker spawn");
			cheatLevels.GiveExperience(4);
			Stat(cheatLevels, 1, 4, "XP before power cheat");
			chat.Text = "i got a power.";
			Check(chat.OnEnterKey(default) && chat.Text.Length == 0, "release cheat entered through chat");
			WaitFor(() => cheatLevels.Level == 9, () =>
			{
				Stat(cheatLevels, 10, 0, "cheat maximum clears XP");
				Game.EndTest(RunStatus.Success, "OPW35_LEVEL_NUMBERING_WIDGET TEST PASS");
			});
		});
	}

	static void WaitFor(Func<bool> ready, Action next)
	{
		Game.RunAfterDelay(1, () =>
		{
			if (ready())
				next();
			else
				WaitFor(ready, next);
		});
	}

	static void Check(bool condition, string message)
	{
		if (!condition)
			Game.EndTest(RunStatus.TestFailed, $"CHECK FAIL {message}");
		else
			Console.WriteLine($"CHECK PASS {message}");
	}
}
