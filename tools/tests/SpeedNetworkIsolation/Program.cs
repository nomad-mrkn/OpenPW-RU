using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenRA;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Mods.Pw.Widgets;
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
const int fast = 15;
Set(server, nameof(Server.Type), ServerType.Local);
((INotifyServerStart)session).ServerStarted(server);

using var local = NewWorld(new EchoConnection());
local.LobbyInfo.Clients.Add(new Session.Client { Index = 2, Slot = "B", Bot = "bot" });
var previous = new PwLocalSpeedLogic(local.World, local);
int[] intervals = [71, 63, 56, 50, 45, 42, 38, 36, 33, 31, 29, 28, 26, 25, 24, 23];
// docs/game/rules.md, Pw.exe 0x563ac4 in slider order.
int[] stock = [142, 125, 111, 100, 90, 83, 76, 71, 66, 62, 58, 55, 52, 50, 47, 45];
Check(PwLocalSpeedLogic.StepCount == intervals.Length, "Incorrect speed step count");
for (var step = 0; step < intervals.Length; step++)
{
	previous.Select(step);
	Check(previous.SelectedStep == step && local.SuggestedTimestep == intervals[step], $"Incorrect interval at step {step}");
	var first = local.SuggestedTimestep;
	Set(local.World, "<WorldTick>k__BackingField", 2 * step + 1);
	previous.Tick();
	previous.Tick();
	Check(first + local.SuggestedTimestep == stock[step], $"Incorrect tick pair at step {step}");
	Set(local.World, "<WorldTick>k__BackingField", 2 * step + 2);
	previous.Tick();
	Check(local.SuggestedTimestep == first, $"Incorrect next pair at step {step}");
	CheckTiming(local);
}

Console.WriteLine("PASS all 16 private speed steps");
previous.Select(fast);
Check(previous.CanChange && previous.SelectedStep == fast && local.SuggestedTimestep == 23,
	"Private game with a bot did not accept the local speed");
local.ReceiveTickScale(1.25f);
previous.Tick();
Check(local.SuggestedTimestep == 23, "Private HUD lost its selection on a timing correction");
CheckTiming(local);
Console.WriteLine("PASS private game with bot and timing correction");

// Match LogicTick ordering with no UI or render calls. Paused World.Tick still drains frame-end tasks.
void LateCorrection(float scale)
{
	Game.PerformDelayedActions();
	local.ReceiveTickScale(scale);
	local.World.Tick();
}

for (var i = 0; i < 3; i++)
{
	LateCorrection(1f);
	Check(local.SuggestedTimestep == 23, "A late correction leaked into the next private tick without rendering");
}

new PwPlayerContainerWidget().PrepareRenderables();
Console.WriteLine("PASS repeated late corrections without rendering and uninitialized player widget");

// Change eligibility after scheduling the recheck, as a lobby packet can do in TickImmediate.
Game.PerformDelayedActions();
local.LobbyInfo.Clients.Add(new Session.Client { Index = 3, Slot = "C" });
LateCorrection(0.75f);
Check(local.SuggestedTimestep == 30, "Frame-end callback overrode the second human's clock");
previous.Tick();
Check(!previous.CanChange && local.SuggestedTimestep == 30, "Private HUD overrode a correction after a second human joined");
local.LobbyInfo.Clients.RemoveAt(2);
previous.Tick();
using (var next = NewWorld(new EchoConnection()))
{
	LateCorrection(0.75f);
	previous.Tick();
	Check(!previous.CanChange && local.SuggestedTimestep == 30, "Inactive HUD changed the old clock");
}

typeof(Game).GetField("OrderManager", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, local);
Check(previous.CanChange, "Active private world is locked");
previous.Select(fast);
previous.Dispose();
LateCorrection(0.75f);
Check(local.SuggestedTimestep == 30, "Disposed HUD reasserted its private clock");
previous = new PwLocalSpeedLogic(local.World, local);
previous.Select(fast);
LateCorrection(1f);
Check(local.SuggestedTimestep == 23, "Replacement HUD did not restore the private clock");
Console.WriteLine("PASS disposed and replaced private HUD");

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

typeof(Game).GetField("OrderManager", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, local);
Check(previous.CanChange, "Expected live private session before shutdown");
((INotifyServerShutdown)session).ServerShutdown(server);
Check(!previous.CanChange, "Stale HUD accepted a selection after private server shutdown");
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

	Check(!controller.CanChange && controller.SelectedStep == null && orders.SuggestedTimestep == 50,
		$"{route}: local selection overrode the session clock");
	orders.ReceiveTickScale(0.75f);
	previous.Select(0);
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
	Set(orders.World, "frameEndActions", new Queue<Action<World>>());
	orders.World.SetLocalPauseState(true);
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
