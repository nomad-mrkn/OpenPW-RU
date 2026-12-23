using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

public static class StartupHook
{
	const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
	static readonly string Output = Environment.GetEnvironmentVariable("OPW43_OUTPUT");
	static readonly string Locale = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE");
	static readonly string[] Buttons = ["OPTIONS_BUTTON", "ALLIES_BUTTON", "MSG_BUTTON"];
	static readonly string[] Plaques = ["menu", "allies", "msg"];

	public static void Initialize() => Game.OnShellmapLoaded += Start;

	static void Start()
	{
		Game.OnShellmapLoaded -= Start;
		Game.RunAfterTick(() =>
		{
			Ui.Root.Get<ButtonWidget>("SINGLEPLAYER_BUTTON").OnClick();
			Ui.Root.Get<ButtonWidget>("CAMPAIGN_BUTTON").OnClick();
			if (Environment.GetEnvironmentVariable("OPW43_SELECTOR") == "1")
			{
				Game.RunAfterDelay(250, CaptureSelector);
				return;
			}

			foreach (var id in new[] { "TRIBE_PRI", "MISSION_01", "STARTGAME_BUTTON" })
				Ui.Root.Get<ButtonWidget>(id).OnClick();

			Wait(() => Ui.Root.Children.Any(c => c is PwBriefingWidget), () =>
			{
				Ui.HandleKeyPress(new KeyInput { Key = Keycode.ESCAPE, Event = KeyInputEvent.Down });
				Wait(() => !Ui.Root.Children.Any(c => c is PwBriefingWidget) && Ui.Root.GetOrNull("INTERFACE_BAR") != null,
					() => Game.RunAfterDelay(350, Capture));
			});
		});
	}

	static void CaptureSelector()
	{
		var elf = new int2(1415, 485);
		var outside = new int2(1190, 580);
		var exit = new int2(1400, 925);
		void Input(MouseInputEvent evt, int2 point, MouseButton button = MouseButton.None) =>
			Ui.HandleInput(new MouseInput(evt, button, point, int2.Zero, Modifiers.None, 1));
		void Click(int2 point)
		{
			Input(MouseInputEvent.Down, point, MouseButton.Left);
			Input(MouseInputEvent.Up, point, MouseButton.Left);
		}

		var steps = new (string Frame, Action Input)[]
		{
			("idle", () => Input(MouseInputEvent.Move, outside)),
			("elf-hover", () => Input(MouseInputEvent.Move, elf)),
			("elf-selected", () => { Click(elf); Input(MouseInputEvent.Move, outside); }),
			("exit-hover", () => Input(MouseInputEvent.Move, exit)),
			("exit-down", () => Input(MouseInputEvent.Down, exit, MouseButton.Left)),
			("exit-click", () => Input(MouseInputEvent.Up, exit, MouseButton.Left)),
		};
		void Step(int index)
		{
			var (frame, input) = steps[index];
			input();
			Game.RunAfterDelay(200, () =>
			{
				Game.Renderer.SaveScreenshot(Path.Combine(Output, frame + ".png"));
				if (index + 1 < steps.Length)
					Game.RunAfterDelay(150, () => Step(index + 1));
				else
				{
					File.WriteAllText(Path.Combine(Output, "result.txt"), "OPW43_SELECTOR_FRAMES PASS");
					Game.RunAfterDelay(350, Game.Exit);
				}
			});
		}

		Step(0);
	}

	static void Capture()
	{
		var manager = (OrderManager)typeof(Game).GetField("OrderManager", PrivateStatic).GetValue(null);
		var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", PrivateStatic).GetValue(null);
		var world = manager.World;
		var race = world.LocalPlayer.Faction.InternalName;
		var hud = Ui.Root.Get<InterfaceBarWidget>("INTERFACE_BAR");
		var view = hud.RenderBounds;
		var dimensions = Environment.GetEnvironmentVariable("OPW43_SIZE").Split(',').Select(int.Parse).ToArray();
		Check(view.Width == dimensions[0] && view.Height == dimensions[1], $"Requested viewport; got {view}");
		Check(race == "primitive" && hud.Collection == "bar-primitive", "Primitive campaign uses its own theme");
		var localeLabel = FluentProvider.GetMessage("label-pw-settings-language");
		Check(localeLabel == (Locale == "ru" ? "Язык интерфейса" : "Interface language"), $"Loaded {Locale}");

		foreach (var (theme, height, shelf) in new[] { ("primitive", 161, 105), ("tyrano", 179, 111), ("elf", 164, 108), ("demon", 148, 118) })
		foreach (var (width, screenHeight) in new[] { (1920, 1080), (1280, 720), (800, 600), (640, 480) })
		{
			var probe = new InterfaceBarWidget { Collection = $"bar-{theme}", Bounds = new WidgetBounds(0, 0, width, screenHeight) };
			probe.Layout();
			var scale = width == 1920 ? 226.8f / 161 : width == 640 ? 0.8f : 1f;
			var center = probe.RaisedBounds;
			Check(Math.Abs(probe.Scale - scale) < 0.0001f && Math.Abs(center.Width - 352 * scale) <= 1 &&
				Math.Abs(center.Height - height * scale) <= 1 &&
				center.Bottom == screenHeight && Math.Abs(center.Left + center.Right - width) <= 1, $"Uncut, uniform center {theme} {width}");
			Check(probe.ShelfBounds.Width == width && Math.Abs(probe.ShelfBounds.Height - shelf * scale) <= 1,
				$"Native shelf height {theme} {width}");
			Check(center.Contains(probe.RadarArea) && Math.Abs(probe.RadarArea.Width - 112 * scale) <= 1 &&
				Math.Abs(probe.RadarArea.Height - 112 * scale) <= 1, $"Native minimap opening {theme} {width}");
		}

		var radar = Ui.Root.Get("RADAR");
		var minimap = radar.Get<PwMinimapWidget>("PW_MINIMAP");
		Check(radar.RenderBounds == hud.RadarArea && radar.RenderBounds.Contains(minimap.EventBounds),
			"Radar and its input fit the center opening");
		Check(Buttons.Select((id, i) => Ui.Root.Get(id).RenderBounds == hud.Area(Plaques[i])).All(matches => matches),
			"Controls sit on their race art plaques");
		foreach (var x in new[] { view.Left, view.Right - 1 })
			Check(hud.EventBoundsContains(new int2(x, hud.ShelfBounds.Top)) &&
				!hud.EventBoundsContains(new int2(x, hud.ShelfBounds.Top - 1)), "Shelf hit boundary");

		var chief = world.Actors.First(a => a.Owner == world.LocalPlayer && a.Info.Name == "primitive-chief" && a.IsInWorld);
		world.Selection.Combine(world, [chief], false, false);
		renderer.Viewport.Center(chief.CenterPosition);
		Sync.RunUnsynced(world, Ui.Tick);
		var selection = Ui.Root.Get("SELECTION_PANEL");
		var portrait = selection.Get("PORTRAIT");
		var commands = Ui.Root.Get("COMMAND_PANEL");
		Check(portrait.IsVisible() && selection.Get("LEVEL_BADGE").IsVisible() &&
			selection.Get("HEALTH_VALUE").IsVisible() && selection.Get("MANA_VALUE").IsVisible(),
			"Selected caster retains portrait, level, HP and mana");
		var orders = new[] { (Slot: "SLOT_4", Icon: "command-guard", Cell: 3), (Slot: "SLOT_3", Icon: "command-hold", Cell: 4) };
		var bindings = orders.Select(order =>
		{
			var button = commands.Get<ButtonWidget>(order.Slot);
			var icon = button.Get<SpriteWidget>("ICON").GetSprite();
			var expected = world.Map.Sequences.GetSequence(order.Icon, "icon").GetSprite(0);
			var box = button.RenderBounds;
			var cell = (box.Left + box.Width / 2 - commands.RenderBounds.Left) / (commands.RenderBounds.Width / 8);
			var row = (box.Top + box.Height / 2 - commands.RenderBounds.Top) / (commands.RenderBounds.Height / 2);
			Check(button.IsVisible() && icon != null && icon == expected && row == 0 && cell == order.Cell,
				$"{order.Slot} shows {order.Icon} in row 0, cell {order.Cell}");
			return new { order.Slot, order.Icon, row, cell, box.X, box.Y, box.Width, box.Height };
		}).ToArray();
		File.WriteAllText(Path.Combine(Output, "orders.json"), JsonSerializer.Serialize(bindings));
		Check(commands.RenderBounds == hud.CommandArea &&
			commands.Get("SLOT_3").IsVisible() && commands.Get("SLOT_4").IsVisible() &&
			commands.Children.OfType<ButtonWidget>().All(b => commands.RenderBounds.Contains(b.RenderBounds)),
			"Command slots and position commands fit the panel");

		Game.RunAfterDelay(250, () =>
		{
			Game.Renderer.SaveScreenshot(Path.Combine(Output, "candidate.png"));
			RecordBounds(world, hud, radar, minimap, portrait, commands, race, localeLabel);
			CheckInputAndNotices(manager, world, renderer, chief, minimap, hud);
			File.WriteAllText(Path.Combine(Output, "result.txt"), "OPW43_HUD_GEOMETRY_FOCUSED PASS");
			Game.RunAfterDelay(350, Game.Exit);
		});
	}

	static void RecordBounds(World world, InterfaceBarWidget hud, Widget radar, PwMinimapWidget minimap, Widget portrait, Widget commands,
		string race, string localeLabel)
	{
		var view = hud.RenderBounds;
		var art = ChromeProvider.GetImage(hud.Collection, "center");
		var centerX = view.X + (view.Width - art.Size.X * hud.Scale) / 2;
		float Edge(string sprite) => ChromeProvider.GetImage(hud.Collection, sprite).Size.X * hud.Scale;
		int[] Rect(Rectangle b) => [b.X, b.Y, b.Width, b.Height];
		string Hash(Assembly assembly) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(assembly.Location)));
		File.WriteAllText(Path.Combine(Output, "bounds.json"), JsonSerializer.Serialize(new
		{
			race, locale = Locale, localeLabel, world.Map.Uid, world.Map.Title, hud.Scale, view = Rect(view),
			center = Rect(hud.RaisedBounds), shelf = Rect(hud.ShelfBounds), aperture = Rect(radar.RenderBounds),
			minimap = Rect(minimap.EventBounds), portrait = Rect(portrait.RenderBounds), command = Rect(commands.RenderBounds),
			buttons = Buttons.Select(id => Rect(Ui.Root.Get(id).RenderBounds)),
			leftTiles = new { from = view.Left + Edge("left-fixed"), to = centerX - Edge("left-join"), stride = Edge("left-tile") },
			rightTiles = new { from = centerX + art.Size.X * hud.Scale + Edge("right-join"), to = view.Right - Edge("right-fixed"), stride = Edge("right-tile") },
			loaded = new[] { typeof(Game).Assembly, typeof(ButtonWidget).Assembly, typeof(InterfaceBarWidget).Assembly }
				.ToDictionary(a => a.Location, Hash),
		}));
	}

	static void CheckInputAndNotices(OrderManager manager, World world, WorldRenderer renderer, Actor chief, PwMinimapWidget minimap, InterfaceBarWidget hud)
	{
		var bounds = minimap.EventBounds;
		var point = new int2(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
		void Input(MouseInputEvent evt, MouseButton button) =>
			Check(Sync.RunUnsynced(world, () => Ui.HandleInput(new MouseInput(evt, button, point, int2.Zero, Modifiers.None, 1))),
				$"Minimap handles {button} {evt}");

		var before = renderer.Viewport.CenterLocation;
		Input(MouseInputEvent.Down, MouseButton.Left);
		Check(minimap.HasMouseFocus && renderer.Viewport.CenterLocation != before, "Minimap left press recenters");
		Input(MouseInputEvent.Up, MouseButton.Left);
		var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(manager);
		var count = pending.Count;
		Input(MouseInputEvent.Down, MouseButton.Right);
		Check(minimap.HasMouseFocus && pending.Count == count, "Minimap right press captures without ordering");
		Input(MouseInputEvent.Up, MouseButton.Right);
		Check(pending.Skip(count).Count(o => o.OrderString == "Move" && o.Subject == chief) == 1 &&
			world.Selection.Actors.SequenceEqual([chief]), "Minimap right release orders a move and preserves selection");
		pending.RemoveRange(count, pending.Count - count);

		var chat = Ui.Root.Get("CHAT_PANEL");
		var notices = Ui.Root.Get<TextNotificationsDisplayWidget>("TRANSIENTS_DISPLAY");
		var display = chat.Get("CHAT_DISPLAY");
		Check(chat.RenderBounds.Bottom <= hud.Top && notices.RenderBounds.Bottom == hud.Top - 4 &&
			display.RenderBounds.Bottom <= notices.RenderBounds.Top &&
			hud.RenderBounds.Contains(notices.RenderBounds) && notices.LogLength == 5 && notices.DisplayDurationMs == 4000,
			"Notices and chat clear the bar and retain lifetime and stack");
		var attacker = world.Players.First(p => world.LocalPlayer.RelationshipWith(p) == PlayerRelationship.Enemy).PlayerActor;
		chief.InflictDamage(attacker, new Damage(1));
		var attack = FluentProvider.GetMessage("notification-under-attack");
		Check(HasLine(notices, attack) && !HasLine(display, attack), "Attack feedback routes to notices");

		var producer = world.Actors.First(a => a.Owner == world.LocalPlayer && a.Info.Name == "primitive-sanctuary");
		var queue = producer.TraitsImplementing<ProductionQueue>().First(q => q.Enabled);
		queue.ResolveOrder(producer, Order.StartProduction(queue.Actor, "primitive-buildman", 1));
		var builder = world.Map.Rules.Actors["primitive-buildman"];
		var completion = FluentProvider.GetMessage("notification-training-completed", "name", FluentProvider.GetMessage(builder.TraitInfo<TooltipInfo>().Name));
		for (var i = 0; i < 1000 && !HasLine(notices, completion); i++)
			world.Tick();
		Check(HasLine(notices, completion) && !HasLine(display, completion), "Training feedback routes to notices");
	}

	static bool HasLine(Widget display, string text) =>
		display.Children.Any(line => line.Get<LabelWidget>("TEXT").GetText() == text);

	static void Wait(Func<bool> ready, Action action)
	{
		if (ready())
			action();
		else
			Game.RunAfterDelay(50, () => Wait(ready, action));
	}

	static void Check(bool condition, string message)
	{
		if (!condition)
			throw new InvalidOperationException(message);
	}
}
