using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenRA;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Network;
using OpenRA.Server;
using Server = OpenRA.Server.Server;

// The listener supplies an endpoint to the real server trait. Never start it or connect.
using var listener = new TcpListener(IPAddress.Loopback, 0);
var server = Blank<Server>();
Set(server, "listeners", new List<TcpListener> { listener });
CurrentServerSettings.Target = server.GetEndpointForLocalConnection();
var session = new PwPrivateCheatSession();
var fast = Speed(20, 1);
Set(server, nameof(Server.Type), ServerType.Local);
((INotifyServerStart)session).ServerStarted(server);

using var local = NewWorld(new EchoConnection());
local.LobbyInfo.Clients.Add(new Session.Client { Index = 2, Slot = "B", Bot = "bot" });
var previous = new PwLocalSpeedLogic(local.World, local);
previous.Select(fast);
Check(previous.CanChange && previous.Selected == fast && local.SuggestedTimestep == 20,
	"Private game with a bot did not accept the local speed");
local.ReceiveTickScale(1.25f);
previous.Tick();
Check(local.SuggestedTimestep == 20, "Private HUD lost its selection on a timing correction");
CheckTiming(local);
Console.WriteLine("PASS private game with bot and timing correction");

// Isolate each guard: keep the registered target even for an extra human and a replay.
using (var pair = NewWorld(new EchoConnection()))
{
	pair.LobbyInfo.Clients.Add(new Session.Client { Index = 2, Slot = "B" });
	CheckLocked(pair, "second human");
}

var playback = Blank<ReplayConnection>();
Set(playback, nameof(ReplayConnection.TickCount), 8);
using (var replay = NewWorld(playback))
{
	replay.World.ReplayTimestep = 14;
	CheckLocked(replay, "replay with previous private endpoint");
}

((INotifyServerShutdown)session).ServerShutdown(server);
foreach (var type in new[] { ServerType.Multiplayer, ServerType.Dedicated })
{
	// Reuse the very same endpoint after shutdown, with only one human in the lobby.
	Set(server, nameof(Server.Type), type);
	var multiplayer = new PwPrivateCheatSession();
	((INotifyServerStart)multiplayer).ServerStarted(server);
	using var remote = NewWorld(new EchoConnection());
	CheckLocked(remote, type.ToString());
	((INotifyServerShutdown)multiplayer).ServerShutdown(server);
}

Console.WriteLine("SPEED_NETWORK_ISOLATION PASS");

void CheckLocked(OrderManager orders, string route)
{
	var controller = new PwLocalSpeedLogic(orders.World, orders);
	orders.ReceiveTickScale(1.25f);
	var scale = typeof(OrderManager).GetField("tickScale", BindingFlags.Instance | BindingFlags.NonPublic);
	void CheckScale(float expected, string step) =>
		Check((float)scale.GetValue(orders) == expected, $"{route}: unexpected scale after {step}");

	controller.Select(fast);
	CheckScale(1.25f, "selection");
	controller.Tick();
	CheckScale(1.25f, "tick");
	if (orders.World.IsReplay)
	{
		Check(orders.SuggestedTimestep == 14, "Local HUD changed playback speed");
		// End playback to expose a pending tick scale that ReplayTimestep might mask.
		Set(orders, "<NetFrameNumber>k__BackingField", 8);
	}

	Check(!controller.CanChange && controller.Selected == null && orders.SuggestedTimestep == 50,
		$"{route}: local selection overrode the session clock");
	orders.ReceiveTickScale(0.75f);
	previous.Select(Speed(60, 5));
	CheckScale(0.75f, "previous selection");
	previous.Tick();
	CheckScale(0.75f, "previous tick");
	controller.Tick();
	CheckScale(0.75f, "current tick");
	Check(orders.SuggestedTimestep == 30, $"{route}: stale HUD overrode a later correction");
	CheckTiming(orders);
	Console.WriteLine($"PASS {route}");
}

static void CheckTiming(OrderManager orders)
{
	Check(orders.World.Timestep == 40 && orders.World.GameSpeed.Timestep == 40 &&
		orders.World.GameSpeed.OrderLatency == 3 && orders.LobbyInfo.GlobalSettings.NetFrameInterval == 3,
		"Local speed changed simulation or lockstep timing");
}

static OrderManager NewWorld(IConnection connection)
{
	var orders = new OrderManager(connection) { World = Blank<World>() };
	orders.LobbyInfo.Clients.Add(new Session.Client { Index = 1, Slot = "A" });
	orders.LobbyInfo.GlobalSettings.NetFrameInterval = 3;
	Set(orders.World, "OrderManager", orders);
	Set(orders.World, nameof(World.GameSpeed), Speed(40, 3));
	Set(orders.World, nameof(World.Timestep), 40);
	// Force a player even in the replay fixture so the replay guard is tested independently.
	Set(orders.World, "<LocalPlayer>k__BackingField", Blank<Player>());
	typeof(Game).GetField("OrderManager", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, orders);
	return orders;
}

static GameSpeed Speed(int timestep, int latency)
{
	var speed = new GameSpeed();
	Set(speed, nameof(GameSpeed.Timestep), timestep);
	Set(speed, nameof(GameSpeed.OrderLatency), latency);
	return speed;
}

static T Blank<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

static void Set(object target, string name, object value) =>
	target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
		.SetValue(target, value);

static void Check(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}
