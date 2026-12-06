using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using OpenRA;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.AssetInstaller;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
	Console.Error.WriteLine(e.ExceptionObject);
	Environment.Exit(1);
};

var source = args[0];
var output = args[1];
Directory.CreateDirectory(output);
var generated = Path.Combine(output, "mod");
Units.Export(new InstallContext(new GameFolder(source), output, generated, writeYaml: true));
var voices = Path.Combine(generated, "voices", "units.yaml");
Require(File.ReadAllText(voices) == File.ReadAllText(args[2]).Replace("\r\n", "\n"), "Generated voices match shipped rules");

var fixture = Path.Combine(output, "fixture");
Directory.CreateDirectory(fixture);
foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixture")))
	File.Copy(file, Path.Combine(fixture, Path.GetFileName(file)), overwrite: true);
File.Copy(voices, Path.Combine(fixture, "units.yaml"), overwrite: true);

Game.Settings = new Settings(Path.Combine(output, "settings.yaml"), new Arguments([]));
Platform.OverrideSupportDir(output);
Platform.OverrideLogDir(output);
foreach (var channel in new[] { "debug", "perf", "sound" })
	Log.AddChannel(channel, $"{channel}.log");
var sound = new RecordingSound();
Game.Sound = new Sound(sound, Game.Settings.Sound);
var mods = new InstalledMods([], [fixture]);
// Reuse the assemblies already referenced by this probe when loading the fixture's trait types.
var loaded = (Dictionary<string, Assembly>)typeof(ObjectCreator)
	.GetField("ResolvedAssemblies", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
foreach (var assembly in new[] { typeof(Production).Assembly, typeof(Units).Assembly })
{
	using var stream = File.OpenRead(assembly.Location);
	loaded.Add(CryptoUtil.SHA1Hash(stream), assembly);
}

var mod = Game.ModData = new ModData(mods["fixture"], mods);
FluentProvider.Initialize(mod.Manifest, mod.ModFiles);
mod.ModFiles.Mount(Path.Combine(output, "sounds"));
ChromeMetrics.Initialize(mod);
Game.Sound.Initialize(mod.SoundLoaders, mod.ModFiles);

var mapPath = Path.Combine(fixture, "maps", "training");
Directory.CreateDirectory(mapPath);
using var mapFolder = new Folder(mapPath);
using (var template = new Map(mod, mod.DefaultTerrainInfo["TEST"], new Size(16, 16)))
{
	template.SetBounds(new PPos(0, 0), new PPos(15, 15));
	template.Save(mapFolder);
}

mod.MapCache.LoadMaps(mod);
var map = new Map(mod, mapFolder);
using var orders = new OrderManager(new EchoConnection());
// The engine's world factory is internal. Create a world without entering the UI or a game loop.
var world = (World)Activator.CreateInstance(typeof(World), BindingFlags.Instance | BindingFlags.NonPublic,
	null, [map, mod, orders, WorldType.Regular], null);
var local = new Player(world, null, new PlayerReference { Name = "Local", Faction = "primitive" }, world.SharedRandom);
var remote = new Player(world, null, new PlayerReference { Name = "Remote", Faction = "primitive" }, world.SharedRandom);
world.SetPlayers([local, remote], local);

Actor Factory(Player owner, CPos spot) => world.CreateActor("factory", [new OwnerInit(owner), new LocationInit(spot)]);
var localFactory = Factory(local, new CPos(3, 3));
var remoteFactory = Factory(remote, new CPos(3, 7));
remoteFactory.GrantCondition("open");
local.PlayerActor.Trait<TechTree>().Update();
remote.PlayerActor.Trait<TechTree>().Update();

var localQueue = Start(localFactory, "buildman");
Tick(5);
Require(localQueue.CurrentItem()?.Done == true && Count(local, "buildman") == 0 && sound.Played.Count == 0,
	"Blocked training must finish progress without spawning or playing");

localFactory.GrantCondition("open");
var playCountsAtSpawn = new List<int>();
world.ActorAdded += actor =>
{
	if (actor.Info.Name == "buildman" && actor.Owner == local)
		playCountsAtSpawn.Add(sound.Played.Count);
};

// The direct spawn and the training retry complete in the same frame.
DirectProduce(localFactory);
Tick(1);
Require(localQueue.CurrentItem() == null && Count(local, "buildman") == 2, "Training retry and scripted spawn completed");
Require(playCountsAtSpawn.SequenceEqual([0, 0]), "Neither actor had played the cue before the queued actor was added");
Require(sound.Played.Count == 1 && sound.Played[0].Relative && sound.Played[0].Position == WPos.Zero,
	"Only queue completion must play, head-relative");
var expectedPcm = args[3];
Require(sound.Played[0].PcmSha256 == expectedPcm, "Playback must use the verified group 7 PCM");

DirectProduce(localFactory);
Tick(1);
Require(Count(local, "buildman") == 3 && sound.Played.Count == 1, "Direct production must stay quiet");

var otherQueue = localFactory.TraitsImplementing<ProductionQueue>().Single(q => q.Info.Type == "Other");
otherQueue.ResolveOrder(localFactory, Order.StartProduction(localFactory, "buildman", 1));
Tick(5);
Require(Count(local, "buildman") == 4 && sound.Played.Count == 1, "An unrelated queue on the same factory must stay quiet");

Start(remoteFactory, "buildman");
Start(localFactory, "silent");
Tick(5);
Require(Count(remote, "buildman") == 1 && Count(local, "silent") == 1 && sound.Played.Count == 1,
	"Remote completion and a local voice set without Trained must stay quiet");
world.Dispose();
mod.Dispose();
Log.Dispose();
Console.WriteLine("Training cue playback checks passed");

PwProductionQueue Start(Actor factory, string actor)
{
	var queue = factory.Trait<PwProductionQueue>();
	queue.ResolveOrder(factory, Order.StartProduction(factory, actor, 1));
	Require(queue.CurrentItem()?.Item == actor, $"Training began for {actor}");
	return queue;
}

void DirectProduce(Actor factory)
{
	var unit = map.Rules.Actors["buildman"];
	Require(factory.Trait<Production>().Produce(factory, unit, "Training", [new OwnerInit(factory.Owner)], 0),
		"Script-style production accepted");
}

void Tick(int ticks)
{
	for (var i = 0; i < ticks; i++)
		world.Tick();
}

int Count(Player owner, string type) => world.Actors.Count(a => a.Owner == owner && a.Info.Name == type);

static void Require(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}

sealed class RecordingSound : IPlatform, ISoundEngine
{
	public readonly List<(string PcmSha256, bool Relative, WPos Position)> Played = [];
	public bool Dummy => false;
	public float Volume { get; set; }
	public ISoundEngine CreateSound(string device) => this;
	public ISoundSource AddSoundSourceFromMemory(byte[] data, int channels, int sampleBits, int sampleRate) =>
		new Source(Convert.ToHexStringLower(SHA256.HashData(data)));

	public ISound Play2D(ISoundSource sound, bool loop, bool relative, WPos pos, float volume, bool attenuateVolume)
	{
		if (sound is Source source)
			Played.Add((source.PcmSha256, relative, pos));

		return null;
	}

	public SoundDevice[] AvailableDevices() => [];
	public void Dispose() { }
	public void StopAllSounds() { }
	public void SetSoundVolume(float volume, ISound music, ISound video) { }
	public void PauseSound(ISound sound, bool paused) => throw new NotSupportedException();
	public void StopSound(ISound sound) => throw new NotSupportedException();
	public void SetAllSoundsPaused(bool paused) => throw new NotSupportedException();
	public void SetListenerPosition(WPos position) => throw new NotSupportedException();
	public void SetSoundLooping(bool looping, ISound sound) => throw new NotSupportedException();
	public void SetSoundPosition(ISound sound, WPos position) => throw new NotSupportedException();
	public ISound Play2DStream(Stream stream, int channels, int sampleBits, int sampleRate, bool loop, bool relative, WPos pos, float volume) =>
		throw new NotSupportedException();
	public IPlatformWindow CreateWindow(Size size, WindowMode windowMode, float scaleModifier, int vertexBatchSize,
		int indexBatchSize, int videoDisplay, GLProfile profile) => throw new NotSupportedException();
	public IFont CreateFont(byte[] data) => throw new NotSupportedException();

	sealed record Source(string PcmSha256) : ISoundSource
	{
		public void Dispose() { }
	}
}
