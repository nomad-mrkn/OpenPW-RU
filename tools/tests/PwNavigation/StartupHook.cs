using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Network;
using OpenRA.Traits;
using OpenRA.Widgets;

// DOTNET_STARTUP_HOOKS requires this type in the global namespace.
#pragma warning disable CA1050
public static class StartupHook
{
	const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
	static readonly string Output = Environment.GetEnvironmentVariable("PW_NAVIGATION_OUTPUT");
	static readonly string Locale = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE");
	static OrderManager manager;
	static WorldRenderer renderer;
	static World world;
	static Actor chief;

	public static void Initialize() => Game.OnShellmapLoaded += Start;

	static void Start()
	{
		Game.OnShellmapLoaded -= Start;
		Game.RunAfterTick(() =>
		{
			foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", "TRIBE_PRI", "STARTGAME_BUTTON" })
				Ui.Root.Get<ButtonWidget>(id).OnClick();

			Wait(() => Ui.Root.Children.Any(c => c is PwBriefingWidget), () =>
			{
				Ui.HandleKeyPress(new KeyInput { Key = Keycode.ESCAPE, Event = KeyInputEvent.Down });
				Wait(() => !Ui.Root.Children.Any(c => c is PwBriefingWidget) && Ui.Root.GetOrNull("INTERFACE_BAR") != null,
					() => Game.RunAfterDelay(500, Groups));
			});
		});
	}

	static void Groups()
	{
		manager = (OrderManager)typeof(Game).GetField("OrderManager", Static).GetValue(null);
		renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", Static).GetValue(null);
		world = manager.World;
		var local = world.Actors.Where(a => a.Owner == world.LocalPlayer && a.IsInWorld).ToList();
		chief = local.First(a => a.Info.Name == "primitive-chief");
		var power = local.Where(a => a.Info.Name == "primitive-powerman").OrderBy(a => (a.CenterPosition - chief.CenterPosition).Length).First();
		world.Selection.Combine(world, [chief], false, false);
		Key(Keycode.NUMBER_1, Modifiers.Ctrl);
		Key(Keycode.NUMBER_1, taps: 2);
		world.Selection.Combine(world, [power], false, false);
		Key(Keycode.NUMBER_2, Modifiers.Ctrl);
		Check(world.ControlGroups.GetControlGroupForActor(chief) == 0 && world.ControlGroups.GetControlGroupForActor(power) == 1,
			$"Ctrl+1 chief {chief.Location}, Ctrl+2 PowerMan {power.Location}");
		var annotations = (IRenderAnnotations)world.ControlGroups;
		Check(annotations.RenderAnnotations(world.WorldActor, renderer).Count() == 2, "Two group badges with only PowerMan selected");
		Frame("team-two", () =>
		{
			var center = renderer.Viewport.CenterLocation;
			Key(Keycode.BACKQUOTE);
			Check(world.Selection.Actors.SequenceEqual([chief]) && center == renderer.Viewport.CenterLocation,
				"Grave skips empty groups and wraps to chief with unchanged viewport");
			Key(Locale == "ru" ? (Keycode)'\u0451' : Keycode.BACKQUOTE);
			Check(world.Selection.Actors.SequenceEqual([power]), "Grave returns to PowerMan");
			Key(Keycode.BACKQUOTE);
			Frame("grave", Attack);
		});
	}

	static void Attack()
	{
		var alerts = world.LocalPlayer.PlayerActor.Trait<PwAttackAnnouncement>();
		var markers = (IList)typeof(PwAttackAnnouncement).GetField("markers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(alerts);
		Wait(() => markers.Count > 0, () =>
		{
			var marker = markers[markers.Count - 1];
			var position = (WPos)marker.GetType().GetProperty("Position").GetValue(marker);
			var cell = world.Map.CellContaining(position);
			var before = renderer.Viewport.CenterLocation;
			Key(Keycode.SPACE);
			var after = renderer.Viewport.CenterLocation;
			Check(cell.X < chief.Location.X && cell.Y < chief.Location.Y && before != after &&
				after == renderer.ScreenPxPosition(position).ToVector2() && world.Selection.Actors.SequenceEqual([chief]),
				$"Space centered on live northern attack {cell}, viewport {before} to {after}, chief still selected");
			Frame("space", () =>
			{
				Key(Keycode.NUMBER_1, taps: 2);
				Frame("recall", Menu);
			});
		});
	}

	static void Menu()
	{
		Key(Keycode.F10);
		Check(world.PredictedPaused && Ui.Root.Get("INGAME_MENU").IsVisible() && !Ui.Root.Get("WORLD_ROOT").IsVisible(),
			"F10 shows the pause menu");
		Frame("menu", () =>
		{
			var button = Ui.Root.Get<ButtonWidget>("PW_SPEED_BUTTON");
			Check(button.IsVisible() && !button.IsDisabled(), "Pause menu exposes local speed");
			Click(button);
			var panel = Ui.Root.Get("PW_SPEED_PANEL");
			var slider = panel.Get<SliderWidget>("GAME_SPEED");
			Check(panel.HasKeyboardFocus && slider.Ticks == 16 && slider.Value == 7, "Menu opens the normal speed at stop 8/16");
			slider.UpdateValue(0);
			Click(panel.Get("SLOWER"));
			Check(slider.Value == 0, "Slower stops at the minimum");
			slider.UpdateValue(15);
			Click(panel.Get("FASTER"));
			Check(slider.Value == 15, "Faster stops at the maximum");
			slider.UpdateValue(7);
			Click(panel.Get("SLOWER"));
			Key(Keycode.RETURN);
			Check(world.PredictedPaused && manager.SuggestedTimestep == 38 && Ui.Root.GetOrNull("PW_SPEED_PANEL") == null,
				"OK applies one slower step without leaving the pause menu");
			Click(button);
			Check(Ui.Root.Get("PW_SPEED_PANEL").Get<SliderWidget>("GAME_SPEED").Value == 6, "Menu reopens on the selected step");
			Key(Keycode.ESCAPE);
			Check(world.PredictedPaused && manager.SuggestedTimestep == 38, "Cancel leaves the menu paused");
			Click(Ui.Root.Get("TAB_CONTAINER_3").Get<ButtonWidget>("BUTTON3"));
			var options = Ui.Root.Get("LOBBY_OPTIONS").Children.SelectMany(row => row.Children)
				.OfType<DropDownButtonWidget>().Single(b => b.IsVisible() && !b.IsDisabled());
			Check(options.GetText() == "7 / 16", "Options reflects the pause menu selection");
			Click(options);
			var list = Ui.Root.Get<ScrollPanelWidget>("LABEL_DROPDOWN_TEMPLATE");
			Check(list.Children.Count == 16, "Options lists all speed steps");
			Frame("speed-options", () =>
			{
				Click(list.Children[5]);
				Check(options.GetText() == "6 / 16" && manager.SuggestedTimestep == 42 && world.PredictedPaused,
					"Options applies the selected step while paused");
				Click(options);
				Click(Ui.Root.Get("LABEL_DROPDOWN_TEMPLATE").Children[6]);
				Check(manager.SuggestedTimestep == 38, "Options restores the previous menu selection");
				Resume();
			});
		});
	}

	static void Resume()
	{
		Key(Keycode.ESCAPE);
		Wait(() => Ui.Root.GetOrNull("INGAME_MENU") == null, () =>
		{
			Check(!world.PredictedPaused && Ui.Root.Get("WORLD_ROOT").IsVisible(), "Escape resumes the mission");
			Game.RunAfterDelay(300, Speed);
		});
	}

	static void Speed()
	{
		var speed = Ui.Root.Get("PLAYER_WIDGETS").LogicObjects.OfType<PwLocalSpeedLogic>().Single();
		var initial = manager.SuggestedTimestep;
		var hud = Ui.Root.Get("WORLD_ROOT");
		Check(hud.TakeMouseFocus(default), "Simulate a captured mouse gesture");
		try
		{
			Key(Keycode.F4);
			Check(hud.HasMouseFocus && !world.PredictedPaused && Ui.Root.GetOrNull("PW_SPEED_PANEL") == null,
				"F4 waits for a new press after mouse capture ends");
		}
		finally
		{
			hud.YieldMouseFocus(default);
		}

		Key(Keycode.F4);
		var panel = Ui.Root.Get("PW_SPEED_PANEL");
		Check(hud.IsVisible() && panel.HasKeyboardFocus, "F4 keeps the HUD visible behind the modal panel");
		foreach (var key in new[] { Keycode.TAB, Keycode.F4, Keycode.F10 })
		{
			SendKey(key);
			Check(panel.HasKeyboardFocus && hud.IsVisible() && world.Selection.Actors.SequenceEqual([chief]),
				$"{key} leaves the speed panel open and the chief selected");
		}
		var slider = panel.Get<SliderWidget>("GAME_SPEED");
		var current = slider.Value;
		Check(slider.Ticks == 16 && current == 6 && world.PredictedPaused, $"F4 shares all 16 menu stops, current index {current}");
		Frame("speed-before", () =>
		{
			Click(panel.Get("FASTER"));
			Check(slider.Value == current + 1 && speed.SelectedStep == 6, "Increase moves the knob one stop without applying");
			Frame("speed-increase", () =>
			{
				Key(Keycode.ESCAPE);
				Check(hud.IsVisible() && Ui.KeyboardFocusWidget == null, "Escape returns input to the visible HUD");
				Check(Ui.Root.GetOrNull("PW_SPEED_PANEL") == null && !world.PredictedPaused && speed.SelectedStep == 6 &&
					initial == manager.SuggestedTimestep, $"Cancel restores {initial} ms and resumes play");
				Key(Keycode.F4);
				Click(Ui.Root.Get("PW_SPEED_PANEL").Get("FASTER"));
				Key(Keycode.RETURN);
				Check(hud.IsVisible() && Ui.KeyboardFocusWidget == null && Ui.Root.GetOrNull("PW_SPEED_PANEL") == null,
					"OK returns input to the visible HUD");
				Game.RunAfterDelay(500, () =>
				{
					Check(!world.PredictedPaused && speed.SelectedStep == 7 && manager.SuggestedTimestep == 36 &&
						manager.SuggestedTimestep < initial, $"OK applies {manager.SuggestedTimestep} ms during the mission");
					Chat();
				});
			});
		});
	}

	static void Chat()
	{
		var prompt = Locale == "ru" ? "\u0421\u043e\u043e\u0431\u0449\u0435\u043d\u0438\u0435>" : "Message>";
		Key(Keycode.RETURN);
		var field = Ui.Root.Get<TextFieldWidget>("CHAT_TEXTFIELD");
		var label = Ui.Root.Get<LabelWidget>("PW_MESSAGE_PROMPT");
		Check(field.HasKeyboardFocus && label.GetText() == prompt && label.RenderBounds.Left == 20 &&
			!Ui.Root.Get("CHAT_SCROLLPANEL").IsVisible() && !Ui.Root.Get("CHAT_MODE").IsVisible() && Ui.Root.Get("CHAT_OVERLAY").IsVisible(),
			$"Enter opens {prompt} at left without history or channel button");
		Ui.HandleTextInput("lalpha");
		Check(field.Text == "lalpha", "Typed lalpha");
		Frame("entry", () =>
		{
			Key(Keycode.RETURN);
			var messages = Ui.Root.Get("PW_MESSAGE_DISPLAY");
			Wait(() => messages.Children.Count > 0, () =>
			{
				Check(messages.Children.Single().Get<LabelWidget>("TEXT").GetText() == prompt + " lalpha" &&
					!Ui.Root.Get("CHAT_DISPLAY").Children.Any(child => child.Get<LabelWidget>("TEXT").GetText().Contains("lalpha")) &&
					!field.HasKeyboardFocus && world.Selection.Actors.SequenceEqual([chief]), "One echo, no sender or duplicate, chief selected");
				Frame("echo", () =>
				{
					File.WriteAllText(Path.Combine(Output, "result.txt"), "PW_NAVIGATION PASS");
					Game.RunAfterDelay(400, Game.Exit);
				});
			});
		});
	}

	static void Key(Keycode key, Modifiers modifiers = Modifiers.None, int taps = 1) =>
		Check(SendKey(key, modifiers, taps), $"Handled {modifiers} {key}");

	static bool SendKey(Keycode key, Modifiers modifiers = Modifiers.None, int taps = 1)
	{
		var input = new KeyInput { Key = key, Modifiers = modifiers, MultiTapCount = taps, Event = KeyInputEvent.Down };
		var handled = Sync.RunUnsynced(world, () => Ui.HandleKeyPress(input));
		input.Event = KeyInputEvent.Up;
		Sync.RunUnsynced(world, () => Ui.HandleKeyPress(input));
		return handled;
	}

	static void Click(Widget widget)
	{
		var box = widget.RenderBounds;
		var point = new int2(box.X + box.Width / 2, box.Y + box.Height / 2);
		foreach (var e in new[] { MouseInputEvent.Down, MouseInputEvent.Up })
			Sync.RunUnsynced(world, () => Ui.HandleInput(new MouseInput(e, MouseButton.Left, point, int2.Zero, Modifiers.None, 1)));
	}

	static void Frame(string name, Action next) => Game.RunAfterDelay(350, () =>
	{
		Game.Renderer.SaveScreenshot(Path.Combine(Output, name + ".png"));
		Game.RunAfterDelay(140, next);
	});

	static void Wait(Func<bool> ready, Action next, int remaining = 600)
	{
		if (ready())
			next();
		else if (remaining == 0)
			throw new TimeoutException("Waiting for " + ready.Method.Name);
		else
			Game.RunAfterDelay(50, () => Wait(ready, next, remaining - 1));
	}

	static void Check(bool condition, string message)
	{
		Console.WriteLine((condition ? "PASS " : "FAIL ") + message);
		if (!condition)
			throw new InvalidOperationException(message);
	}
}
