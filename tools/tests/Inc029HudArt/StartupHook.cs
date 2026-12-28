using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Server;
using OpenRA.Widgets;

#pragma warning disable CA1050 // .NET startup hooks require a type in the global namespace.
public static class StartupHook
#pragma warning restore CA1050
{
	static readonly string Output = Environment.GetEnvironmentVariable("INC029_OUTPUT");
	static readonly string Mode = Environment.GetEnvironmentVariable("INC029_MODE");
	static readonly string Race = Environment.GetEnvironmentVariable("INC029_RACE");
	const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
	static readonly FieldInfo ManagerField = typeof(Game).GetField("OrderManager", PrivateStatic);
	static readonly FieldInfo RendererField = typeof(Game).GetField("worldRenderer", PrivateStatic);
	static readonly FieldInfo ServerField = typeof(Game).GetField("server", PrivateStatic);
	static readonly string[] Controls = ["OPTIONS_BUTTON", "ALLIES_BUTTON", "MSG_BUTTON"];
	static OrderManager Manager => (OrderManager)ManagerField.GetValue(null);
	static WorldRenderer Renderer => (WorldRenderer)RendererField.GetValue(null);

	public static void Initialize() => Game.OnShellmapLoaded += Start;

	static void Start()
	{
		Game.OnShellmapLoaded -= Start;
		Require(!Game.Settings.Game.ViewportEdgeScroll, "Disable edge scrolling for HUD captures.");
		Game.RunAfterTick(() =>
		{
			if (Mode == "campaign")
			{
				var tribe = Race switch
				{
					"primitive" => "TRIBE_PRI",
					"elf" => "TRIBE_ELF",
					"tyrano" => "TRIBE_TYR",
					"demon" => "TRIBE_DEMON",
					_ => throw new ArgumentException(Race)
				};
				foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", tribe, "STARTGAME_BUTTON" })
					Ui.Root.Get<ButtonWidget>(id).OnClick();
				Wait(() => Ui.Root.Children.Any(c => c is PwBriefingWidget), () =>
				{
					Ui.HandleKeyPress(new KeyInput { Key = Keycode.ESCAPE, Event = KeyInputEvent.Down });
					Wait(() => !Ui.Root.Children.Any(c => c is PwBriefingWidget), Capture);
				});
				return;
			}

			var endpointFile = Path.Combine(Path.GetDirectoryName(Output), "endpoint.txt");
			if (Mode == "host")
			{
				var map = Game.ModData.MapCache.Single(m => m.Path != null && m.Title == "(2) One VS One");
					var settings = new ServerSettings
					{
						Name = "INC029 private PvP",
						Map = map.Uid,
						ListenPort = 0,
						AdvertiseOnline = false,
						AdvertiseOnLocalNetwork = false
					};
					var server = new Server([new IPEndPoint(IPAddress.Loopback, 0)], settings, Game.ModData, ServerType.Multiplayer);
					ServerField.SetValue(null, server);
					var port = server.GetEndpointForLocalConnection().GetConnectEndPoints().Single().Port;
					File.WriteAllText(endpointFile, port.ToString(CultureInfo.InvariantCulture));
			}

			Wait(() => File.Exists(endpointFile), () =>
			{
					var port = int.Parse(File.ReadAllText(endpointFile), CultureInfo.InvariantCulture);
				ConnectionLogic.Connect(new ConnectionTarget("127.0.0.1", port), "",
					() => Game.OpenWindow("SERVER_LOBBY", new WidgetArgs
					{
						{ "onExit", (Action)Game.Exit },
						{ "onStart", (Action)(() => { }) },
						{ "skirmishMode", false }
					}),
					() => throw new InvalidOperationException("Could not connect to the local PvP lobby."));
				Wait(() => Manager.LobbyInfo.NonBotPlayers.Count() == 2, () =>
				{
					Manager.IssueOrder(Order.Command($"faction {Game.LocalClientId} {Race}"));
					Wait(() => Manager.LobbyInfo.NonBotPlayers.Any(c => c.Faction == "demon")
						&& Manager.LobbyInfo.NonBotPlayers.Any(c => c.Faction == "elf"), () =>
					{
						if (Mode == "host")
							Game.Renderer.SaveScreenshot(Path.Combine(Output, "lobby.png"));
						Game.RunAfterDelay(250, () =>
						{
							Manager.IssueOrder(Order.Command($"state {Session.ClientState.Ready}"));
							Wait(() => Manager.World?.Type == WorldType.Regular, Capture);
						});
					});
				});
			});
		});
	}

	static void Wait(Func<bool> ready, Action next)
	{
		if (ready())
			next();
		else
			Game.RunAfterDelay(50, () => Wait(ready, next));
	}

	static void Capture()
	{
		var world = Manager.World;
		Require(world.LocalPlayer?.Faction.InternalName == Race, $"Expected local {Race} in {world.Map.Title}.");
		var clients = world.LobbyInfo.NonBotPlayers.OrderBy(c => c.Index).Select(c => new { c.Index, c.Faction, c.State }).ToArray();
		if (Mode != "campaign")
			Require(clients.Length == 2 && clients.Single(c => c.Index == world.LocalPlayer.ClientIndex).Faction == Race
				&& clients.Any(c => c.Index != world.LocalPlayer.ClientIndex && c.Faction != Race),
				"Two human clients with distinct selected factions enter a live world.");

		var gameAssembly = typeof(Game).Assembly;
		var modAssembly = typeof(InterfaceBarWidget).Assembly;
		var payload = new
		{
			race = world.LocalPlayer.Faction.InternalName,
			world.Map.Title,
			world.Map.Uid,
			localClient = world.LocalPlayer.ClientIndex,
			clients,
			loaded = new[] { gameAssembly, typeof(ButtonWidget).Assembly, modAssembly }.ToDictionary(a => a.Location, a => Hash(a.Location))
		};
		File.WriteAllText(Path.Combine(Output, "world.json"), JsonSerializer.Serialize(payload));
		if (Mode == "guest")
			Wait(() => File.Exists(Path.Combine(Path.GetDirectoryName(Output), "host", "done")), Game.Exit);
		else
			CaptureHud(world);
	}

	static void CaptureHud(World world)
	{
		var hud = Ui.Root.Get<InterfaceBarWidget>("INTERFACE_BAR");
		var controls = Controls.Select(Ui.Root.Get<ButtonWidget>).ToArray();
		int[] Rect(Rectangle r) => [r.X, r.Y, r.Width, r.Height];
		var middle = hud.Area("solid-middle");
		var menu = controls[0];
		var locale = ((OpenRA.Mods.Pw.PwFileSystemLoader)Game.ModData.FileSystemLoader).UiLocale;
		var caption = menu.GetText();
		var image = menu.Get<StretchedImageWidget>("ART").IsVisible();
		var tooltip = menu.GetTooltipText();
		var size = Game.Renderer.Fonts[menu.Font].Measure(caption);
		File.WriteAllText(Path.Combine(Output, "menu.json"), JsonSerializer.Serialize(new
		{
			locale, caption, tooltip, image, font = menu.Font, width = size.X, height = size.Y
		}));
		var bounds = new
		{
			view = Rect(hud.RenderBounds),
			shelf = Rect(hud.ShelfBounds),
			raised = Rect(hud.RaisedBounds),
			solidMiddle = Rect(middle),
			selection = Rect(hud.SelectionArea),
			command = Rect(hud.CommandArea),
			controls = Rect(hud.ControlsArea),
			radar = Rect(hud.RadarArea),
			aperture = Rect(Ui.Root.Get("RADAR").RenderBounds),
			buttons = controls.Select(b => Rect(b.RenderBounds)).ToArray()
		};
		Require(hud.EventBoundsContains(new int2(hud.ShelfBounds.Left, hud.ShelfBounds.Top))
			&& hud.EventBoundsContains(new int2(hud.ShelfBounds.Right - 1, hud.ShelfBounds.Bottom - 1))
			&& middle.Left == hud.RaisedBounds.Left && middle.Right == hud.RaisedBounds.Right
			&& middle.Top > hud.RaisedBounds.Top && middle.Top < hud.ShelfBounds.Top
			&& !hud.EventBoundsContains(new int2(hud.RaisedBounds.Left, hud.RaisedBounds.Top))
			&& hud.EventBoundsContains(new int2(middle.Left, middle.Top))
			&& hud.EventBoundsContains(new int2(middle.Right - 1, middle.Top))
			&& !hud.EventBoundsContains(new int2(middle.Left, middle.Top - 1))
			&& !hud.EventBoundsContains(new int2(middle.Left - 1, middle.Top))
			&& !hud.EventBoundsContains(new int2(middle.Right, middle.Top))
			&& !hud.EventBoundsContains(new int2(hud.RaisedBounds.Left - 1, hud.RaisedBounds.Top))
			&& !hud.EventBoundsContains(new int2(hud.RaisedBounds.Left, hud.RaisedBounds.Top - 1)), "HUD hit bounds.");
		foreach (var button in controls)
		{
			var top = new int2(button.RenderBounds.Left, button.RenderBounds.Top);
			Require(hud.EventBoundsContains(top) && button.EventBoundsContains(top), "Plaque top edge accepts input.");
		}
		File.WriteAllText(Path.Combine(Output, "bounds.json"), JsonSerializer.Serialize(bounds));

		void Shot(string name) => Game.Renderer.SaveScreenshot(Path.Combine(Output, name + ".png"));
		var localActors = world.Actors.Where(a => a.Owner == world.LocalPlayer && !a.IsDead).ToArray();
		var actor = localActors.FirstOrDefault(a => a.TraitOrDefault<PwMana>()?.Max > 0);
		world.Selection.Clear();
		// The campaign objective blinks Menu. Capture during the stable idle half of its cycle.
		Game.RunAfterDelay(400, () => Wait(() => !controls[0].IsHighlighted()
			&& (Mode != "campaign" || Game.LocalTick % 50 is >= 27 and <= 40), () =>
		{
			Shot("idle");
			foreach (var b in controls)
				b.Depressed = true;
			Game.RunAfterDelay(250, () =>
			{
				Shot("pressed");
				foreach (var b in controls)
					b.Depressed = false;
				if (actor == null || Mode != "campaign")
				{
					Finish();
					return;
				}

				Renderer.Viewport.Center(actor.CenterPosition);
				world.Selection.Combine(world, [actor], false, false);
				TextNotificationsManager.AddTransientLine(world.LocalPlayer, "notification-under-attack");
				Game.RunAfterDelay(350, () =>
				{
					var panel = Ui.Root.Get("SELECTION_PANEL");
					Require(panel.Get("HEALTH_VALUE").IsVisible() && panel.Get("MANA_VALUE").IsVisible(),
						"Selecting a caster exposes live HP and mana.");
					Require(Ui.Root.Get("COMMAND_PANEL").Get("SLOT_0").IsVisible(), "Selection exposes commands.");
					var slot = Ui.Root.Get("COMMAND_PANEL").Get<ButtonWidget>("SLOT_0");
					var top = new int2(slot.RenderBounds.Left, slot.RenderBounds.Top);
					Require(hud.EventBoundsContains(top) && slot.EventBoundsContains(top), "Command top edge accepts input.");
					Shot("selected");
					Finish();
				});
			});
		}));
	}

	static void Finish()
	{
		Wait(() => File.Exists(Path.Combine(Output, "pressed.png")), () =>
		{
			File.WriteAllText(Path.Combine(Output, "done"), "capture completed");
			Game.RunAfterDelay(350, Game.Exit);
		});
	}

	static void Require(bool condition, string message)
	{
		if (!condition)
			throw new InvalidOperationException(message);
	}

	static string Hash(string path)
	{
		using var file = File.OpenRead(path);
		return Convert.ToHexStringLower(SHA256.HashData(file));
	}
}
