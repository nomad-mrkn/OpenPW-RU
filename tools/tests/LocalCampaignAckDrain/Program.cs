using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using OpenRA;
using OpenRA.Network;
using OpenRA.Server;
using Server = OpenRA.Server.Server;

const int OrderFrame = 21;
const int OrderLatency = 3;
const double DeadlineMs = 50;

CheckRoute(ServerType.Multiplayer, MapVisibility.MissionSelector);
CheckRoute(ServerType.Local, MapVisibility.Lobby);
var campaignMs = CheckRoute(ServerType.Local, MapVisibility.MissionSelector);
if (campaignMs >= DeadlineMs)
{
	Console.Error.WriteLine($"A queued campaign ACK waited {campaignMs:F3} ms (limit {DeadlineMs} ms).");
	return 1;
}

Console.WriteLine("LOCAL_CAMPAIGN_ACK_QUEUE PASS");
return 0;

static double CheckRoute(ServerType type, MapVisibility visibility)
{
	// Build only the state needed by ReceiveOrders and the live connection thread.
	var server = (Server)RuntimeHelpers.GetUninitializedObject(typeof(Server));
	var map = (MapPreview)RuntimeHelpers.GetUninitializedObject(typeof(MapPreview));
	var mapDataField = Field(typeof(MapPreview), "innerData");
	var mapData = RuntimeHelpers.GetUninitializedObject(mapDataField.FieldType);
	Field(mapData.GetType(), "Visibility").SetValue(mapData, visibility);
	mapDataField.SetValue(map, mapData);
	Field(typeof(Server), nameof(Server.Type)).SetValue(server, type);
	Field(typeof(Server), nameof(Server.Conns)).SetValue(server, new List<Connection>());
	Field(typeof(Server), "nextPlayerIndex").SetValue(server, 1);
	var eventsField = Field(typeof(Server), "events");
	var events = Activator.CreateInstance(eventsField.FieldType);
	eventsField.SetValue(server, events);
	var eventCount = eventsField.FieldType.GetProperty("Count");
	server.Map = map;
	server.OrderLatency = OrderLatency;
	server.State = ServerState.GameStarted;

	using var listener = new TcpListener(IPAddress.Loopback, 0);
	listener.Start();
	using var client = new TcpClient { ReceiveTimeout = 500, NoDelay = true };
	client.Connect((IPEndPoint)listener.LocalEndpoint);
	using var connection = new Connection(server, listener.AcceptSocket(), null) { Validated = true };
	server.Conns.Add(connection);
	using var peer = new TcpClient { ReceiveTimeout = 500 };
	if (type == ServerType.Multiplayer)
		peer.Connect((IPEndPoint)listener.LocalEndpoint);
	using var peerConnection = peer.Connected ? new Connection(server, listener.AcceptSocket(), null) { Validated = true } : null;
	if (peerConnection != null)
		server.Conns.Add(peerConnection);

	// Let the connection receive an order, then keep the client silent while the
	// server handles it. The baseline has entered its 100 ms read poll by then.
	using var stream = client.GetStream();
	using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
	writer.Write(4);
	writer.Write(OrderFrame);
	writer.Flush();
	Require(SpinWait.SpinUntil(() => (int)eventCount.GetValue(events) == 1, 500), "Order never reached the server event queue.");
	Thread.Sleep(10);

	// Interleave real server orders and ACKs on the same queue. The sender and
	// peer must each see the same frame order and projection as before.
	byte[] before = [241, 7];
	byte[] after = [242, 8];
	var timer = Stopwatch.StartNew();
	server.DispatchServerOrdersToClients(before);
	server.ReceiveOrders(connection, OrderFrame, []);
	server.ReceiveOrders(connection, OrderFrame + 1, []);
	server.DispatchServerOrdersToClients(after);
	using var reader = new BinaryReader(stream);
	CheckFrame(reader, 0, 0, before);
	CheckFrame(reader, 0, OrderFrame + OrderLatency, [(byte)OrderType.Ack, 1]);
	var elapsed = timer.Elapsed.TotalMilliseconds;
	CheckFrame(reader, 0, OrderFrame + 1 + OrderLatency, [(byte)OrderType.Ack, 1]);
	CheckFrame(reader, 0, 0, after);
	Require(connection.LastOrdersFrame == OrderFrame + 1 + OrderLatency, "Wrong final projected frame.");
	if (peerConnection != null)
	{
		using var peerReader = new BinaryReader(peer.GetStream());
		CheckFrame(peerReader, 0, 0, before);
		CheckFrame(peerReader, connection.PlayerIndex, OrderFrame + OrderLatency, []);
		CheckFrame(peerReader, connection.PlayerIndex, OrderFrame + 1 + OrderLatency, []);
		CheckFrame(peerReader, 0, 0, after);
	}

	Console.WriteLine($"{type}/{visibility} FIFO OK. First ACK arrived after {elapsed:F3} ms.");
	return elapsed;
}

static FieldInfo Field(Type type, string name) => type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

static void CheckFrame(BinaryReader reader, int client, int frame, byte[] data)
{
	Require(reader.ReadInt32() == data.Length + 4, "Wrong packet length.");
	Require(reader.ReadInt32() == client, "Wrong packet sender.");
	Require(reader.ReadInt32() == frame, "Wrong packet frame or packet order.");
	Require(reader.ReadBytes(data.Length).AsSpan().SequenceEqual(data), "Wrong packet payload.");
}

static void Require(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}
