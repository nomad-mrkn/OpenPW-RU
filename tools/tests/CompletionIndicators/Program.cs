using System;
using System.Buffers.Binary;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Network;
using OpenRA.Platforms.Null;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

const BindingFlags InstanceInternal = BindingFlags.Instance | BindingFlags.NonPublic;
const BindingFlags StaticInternal = BindingFlags.Static | BindingFlags.NonPublic;
AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
	Console.Error.WriteLine(e.ExceptionObject);
	Environment.Exit(1);
};

var output = args[0];
var fixture = Path.Combine(output, "fixture");
foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixture")))
	File.Copy(file, Path.Combine(fixture, Path.GetFileName(file)), overwrite: true);

Game.Settings = new Settings(Path.Combine(output, "settings.yaml"), new Arguments([]));
Platform.OverrideSupportDir(output);
Platform.OverrideLogDir(output);
foreach (var channel in new[] { "debug", "perf", "sound" })
	Log.AddChannel(channel, $"{channel}.log");

var sound = new RecordingSound();
Game.Sound = new Sound(sound, Game.Settings.Sound);
var mods = new InstalledMods([], [fixture]);
// Register the referenced assemblies so the fixture uses the same trait types as the probe.
var loaded = (Dictionary<string, Assembly>)typeof(ObjectCreator)
	.GetField("ResolvedAssemblies", StaticInternal).GetValue(null);
foreach (var assembly in new[] { typeof(Production).Assembly, typeof(PwCompletionIndicators).Assembly })
{
	using var stream = File.OpenRead(assembly.Location);
	loaded.Add(CryptoUtil.SHA1Hash(stream), assembly);
}

var mod = Game.ModData = new ModData(mods["fixture"], mods);
ChromeMetrics.Initialize(mod);
Game.Sound.Initialize(mod.SoundLoaders, mod.ModFiles);
FluentProvider.Initialize(mod.Manifest, mod.ModFiles);
Require(FluentProvider.GetMessage("actor-story-deca.name") == "Дэка", "Localized Deca label");
using var renderer = Game.Renderer = new Renderer(new NullPlatform(), Game.Settings.Graphics, 256);
renderer.InitializeFonts(mod);
Ui.Initialize(mod);

var mapPath = Path.Combine(fixture, "maps", "completion");
Directory.CreateDirectory(mapPath);
using var mapFolder = new Folder(mapPath);
using (var template = new Map(mod, mod.DefaultTerrainInfo["TEST"], new Size(16, 16)))
{
	template.SetBounds(new PPos(1, 1), new PPos(15, 15));
	template.Save(mapFolder);
}

mod.MapCache.LoadMaps(mod);
var map = new Map(mod, mapFolder);
using var orders = new OrderManager(new EchoConnection());
// Create the real world without a window or game loop.
var world = (World)Activator.CreateInstance(typeof(World), InstanceInternal,
	null, [map, mod, orders, WorldType.Regular], null);
var local = new Player(world, null, new PlayerReference { Name = "Local", Faction = "primitive" }, world.SharedRandom);
var remote = new Player(world, null, new PlayerReference { Name = "Remote", Faction = "primitive" }, world.SharedRandom);
world.SetPlayers([local, remote], local);
var transients = Game.LoadWidget(world, "TRANSIENTS_PANEL", Ui.Root, []).Get<TextNotificationsDisplayWidget>("TRANSIENTS_DISPLAY");
Require(transients.DisplayDurationMs == 4000 && transients.LogLength == 5 && !transients.HideOverflow,
	"Action notices retain their default lifetime, stack size and overflow behavior");

var prebuilt = Spawn("house", local, 2, 2);
var house = Spawn("house", local, 8, 8, unfinished: true);
var remoteHouse = Spawn("house", remote, 4, 8, unfinished: true);
var abandoned = Spawn("house", local, 6, 8, unfinished: true);
var destroyed = Spawn("house", local, 10, 8, unfinished: true);
var builder = Spawn("builder", local, 8, 5);
var remoteBuilder = Spawn("builder", remote, 4, 5);
var construction = house.Trait<UnderConstruction>();
Require(prebuilt.Trait<UnderConstruction>().IsComplete && Cues(local).Length == 0, "Prebuilt house is quiet");
Require(construction.TryAssignBuilder(builder, false), "Local builder assigned");
Require(remoteHouse.Trait<UnderConstruction>().TryAssignBuilder(remoteBuilder, false), "Remote builder assigned");
Require(abandoned.Trait<UnderConstruction>().TryAssignBuilder(builder, false), "Abandoned site assigned");
Require(destroyed.Trait<UnderConstruction>().TryAssignBuilder(builder, false), "Destroyed site assigned");

Tick(3);
Require(construction.Progress == .75f && !construction.IsComplete && Cues(local).Length == 0 && sound.Played.Count == 0,
	"Construction progress is available before completion and no cue has fired");
abandoned.Trait<UnderConstruction>().UnassignBuilder(builder);
destroyed.Kill(builder);
Tick(1);
Require(construction.IsComplete && construction.Progress == 1 && construction.Builder == null, "Construction finished and released the builder");
Require(remoteHouse.Trait<UnderConstruction>().IsComplete, "Remote construction finished too");
Require(Cues(local).Length == 1 && Cues(remote).Length == 0,
	$"Only completed local construction emitted a cue (local {Cues(local).Length}, remote {Cues(remote).Length})");
var built = Cues(local).Single();
CheckCue(built, house, "Construction", world.WorldTick, house.Info);
Require(house.CenterPosition != builder.CenterPosition, "Fixture distinguishes building and builder positions");
Require(Notice(built) == "Строительство завершено: House", "Russian construction notice uses the completed building tooltip");
Require(sound.Played.SequenceEqual([(1, true, WPos.Zero)]), "Construction retained the worker's head-relative Built voice");

var factory = Spawn("factory", local, 3, 10);
var otherFactory = Spawn("factory", local, 6, 10);
var remoteFactory = Spawn("factory", remote, 9, 10);
local.PlayerActor.Trait<TechTree>().Update();
remote.PlayerActor.Trait<TechTree>().Update();
var queue = Start(factory, "detection");
var otherQueue = Start(otherFactory, "detection");
var remoteQueue = Start(remoteFactory, "detection");
Require(queue.CurrentItem()?.Item == "detection" && otherQueue.CurrentItem() == null, "In-progress level admitted by only one local queue");
Tick(2);
var active = queue.CurrentItem();
Require(active is { Done: false } && Cues(local).Length == 1,
	$"Active research remains available to the selected progress panel (item {active?.Item}, done {active?.Done}, "
	+ $"remaining {active?.RemainingTime}, total {active?.TotalTime}, cues {Cues(local).Length})");
for (var i = 0; i < 10 && queue.CurrentItem() != null; i++)
	Tick(1);

Require(queue.CurrentItem() == null && remoteQueue.CurrentItem() == null, "Completed research cleared both production queues");
Require(local.PlayerActor.Trait<PwUpgrades>().IsResearched("detection") && remote.PlayerActor.Trait<PwUpgrades>().IsResearched("detection"),
	"Research was recorded on both players");
Require(Cues(local).Length == 2 && Cues(remote).Length == 0, "Only the local research completion emitted a cue");
var researched = Cues(local)[1];
CheckCue(researched, factory, "Research", world.WorldTick, map.Rules.Actors["detection"]);
var detection = FluentProvider.GetMessage("actor-primitive-upgrade-stonetower-detection.name");
Require(detection.Any(c => c >= '\u0400' && c <= '\u04ff') &&
	Notice(researched) == FluentProvider.GetMessage("notification-research-completed", "name", detection),
	"Russian notice uses the localized completed upgrade tooltip");
Require(Field<Color>(built, "PulseColor") != Field<Color>(researched, "PulseColor"), "Construction and research visuals are distinct");
Require(sound.Played.SequenceEqual([(1, true, WPos.Zero), (2, true, WPos.Zero)]), "Research retained the local head-relative completion sound");
Start(otherFactory, "detection");
Require(otherQueue.CurrentItem() == null, "A completed level cannot be researched again");

Start(factory, "detection-2");
queue.ResolveOrder(factory, Order.CancelProduction(factory, "detection-2", 1));
Tick(8);
Require(Cues(local).Length == 2 && queue.CurrentItem() == null, "Canceling research cleared progress without completion");
Start(factory, "scripted-upgrade");
local.PlayerActor.Trait<PwUpgrades>().Complete(map.Rules.Actors["scripted-upgrade"]);
Tick(8);
Require(Cues(local).Length == 2 && queue.CurrentItem() == null && sound.Played.Count == 2,
	"A scripted grant followed by queued completion stays quiet");
Start(factory, "detection-2");
Tick(8);
Require(Cues(local).Length == 3 && local.PlayerActor.Trait<PwUpgrades>().IsResearched("detection-2"),
	"A different level completes once after cancellation and requeue");
Require(sound.Played.SequenceEqual([(1, true, WPos.Zero), (2, true, WPos.Zero), (2, true, WPos.Zero)]),
	"Only successful local research levels played a cue");

Require(TextNotificationsManager.Notifications.Count == 0 && transients.Children.Count == 0,
	"Construction and research still use their existing completion display");
remoteHouse.InflictDamage(builder, new Damage(1));
house.InflictDamage(builder, new Damage(1));
house.InflictDamage(remoteBuilder, new Damage(0));
Require(TextNotificationsManager.Notifications.Count == 0 && sound.Played.Count == 3,
	"Remote victims, same-owner attacks, and zero damage produce no alert");
// DEEP-026, audio/episodes.csv, D01 text: EN 5376-5976 ms, RU 5109-5691 ms. Both include the 5683 ms radar interval.
var clock = (Stopwatch)typeof(Game).GetField("Stopwatch", StaticInternal).GetValue(null);
clock.Stop();
var attackTime = Game.RunTime;
house.InflictDamage(remoteBuilder, new Damage(1));
var deadlines = (List<long>)transients.GetType().GetField("expirations", InstanceInternal).GetValue(transients);
var attackEnd = deadlines.Single();
Require(attackEnd == attackTime + 5683,
	$"Attack caption should match the 5683 ms radar interval, got {attackEnd - attackTime} ms");
clock.Start();
var attack = local.PlayerActor.Trait<PwAttackAnnouncement>();
var attackMarker = ((IEnumerable)attack.GetType().GetProperty("Markers", InstanceInternal).GetValue(attack)).Cast<object>().Single();
Require(Field<WPos>(attackMarker, "Position") == house.CenterPosition && Cues(local).Length == 3, "Attack marker still admits independently");
Require(sound.Played.Last() == (3, true, WPos.Zero), "Attack still plays the shipped speech notification");
CheckNotice(1, "---- Нас атакуют ----");
house.InflictDamage(remoteBuilder, new Damage(1));
prebuilt.InflictDamage(remoteBuilder, new Damage(1));
Require(sound.Played.Count == 4 && Cues(local).Length == 3, "An immediate repeat hit still obeys the attack cooldown");
CheckNotice(1, "---- Нас атакуют ----");

Require(Static<bool>("CanShow", local, local) && !Static<bool>("CanShow", local, remote)
	&& !Static<bool>("CanShow", null, remote), "Local viewer only");
Require(!abandoned.Trait<UnderConstruction>().IsComplete && destroyed.IsDead, "Abandoned and destroyed builds never complete");
var pivot = Field<int>(built, "StartTick");
Tick(pivot + 143 - world.WorldTick);
Require(Static<bool>("NoticeVisibleAt", 143) && !Static<bool>("NoticeVisibleAt", 144), "Notice clears at measured boundary");
Require(Static<int>("RadiusAt", -1) == 0 && Static<int>("RadiusAt", 0) == 12 && Static<int>("RadiusAt", 14) == 5
	&& Static<int>("RadiusAt", 16) == 12, "Pulse contracts and repeats from its own start");
Tick(18);
Require(Cues(local).Contains(built) && Static<int>("RadiusAt", 161) > 0, "Construction pulse remains on its last visible tick");
Tick(1);
Require(!Cues(local).Contains(built) && Static<int>("RadiusAt", 162) == 0, "Construction pulse is removed at expiry");
Require(Cues(local).Contains(researched), "Nearby research retains its independent start and expiry");
Tick(Field<int>(Cues(local).Last(), "StartTick") + 162 - world.WorldTick);
Require(Cues(local).Length == 0, "All pulses are retired on tick even without a radar draw");

var trainer = Spawn("training-factory", local, 3, 4);
var remoteTrainer = Spawn("training-factory", remote, 3, 7);
remoteTrainer.GrantCondition("open");
local.PlayerActor.Trait<TechTree>().Update();
remote.PlayerActor.Trait<TechTree>().Update();
var training = Start(trainer, "buildman");
Tick(5);
Require(training.CurrentItem()?.Done == true && Cues(local).Length == 0, "Training remains blocked without an exit and emits no pulse");
CheckNotice(1, "---- Нас атакуют ----");
trainer.GrantCondition("open");
clock.Stop();
var trainingTime = Game.RunTime;
Tick(1);
Require(deadlines.Count == 2 && deadlines[0] == attackEnd && deadlines[1] == trainingTime + 4000,
	"Training should retain its 4000 ms deadline without changing the attack caption");
clock.Start();
Require(training.CurrentItem() == null && sound.Played.Last() == (4, true, WPos.Zero) && sound.Played.Count == 5,
	"Successful training retried and played the same head-relative Trained cue");
var buildman = world.Actors.Single(a => a.Owner == local && a.Info.Name == "buildman");
var trainingPulse = Cues(local).Single();
CheckCue(trainingPulse, buildman, "Training", world.WorldTick, buildman.Info);
Require(Field<int>(trainingPulse, "Lifetime") == 48, "Training pulse lasts 24 original ticks");
CheckNotice(2, "Подготовка завершена: Строитель");

Require(trainer.Trait<Production>().Produce(trainer, map.Rules.Actors["buildman"], "Training", [new OwnerInit(local)], 0),
	"Direct production accepted");
var remoteTraining = Start(remoteTrainer, "buildman");
Tick(5);
Require(remoteTraining.CurrentItem() == null && sound.Played.Count == 5 && Cues(local).SequenceEqual([trainingPulse]) && Cues(remote).Length == 0,
	"Remote training and direct production stayed quiet and added no pulse");
CheckNotice(2, "Подготовка завершена: Строитель");

Start(trainer, "silent-worker");
Tick(5);
Require(training.CurrentItem() == null && sound.Played.Count == 5, "Training without a voice still completes without playing speech");
var silentWorker = world.Actors.Single(a => a.Owner == local && a.Info.Name == "silent-worker");
var silentPulse = Cues(local).Single(cue => Field<ActorInfo>(cue, "Completed") == silentWorker.Info);
Require(Cues(local).SequenceEqual([trainingPulse, silentPulse]) && Field<object>(silentPulse, "Type").ToString() == "Training"
	&& Field<WPos>(silentPulse, "Position") == silentWorker.CenterPosition,
	"Training without a voice adds one training pulse at the spawned unit");
CheckNotice(3, "Подготовка завершена: Солдат");

// Repeating an expired line must not replace the surviving training row.
var previous = transients.Children[1];
deadlines[^1] = Game.RunTime;
transients.Tick();
Require(transients.Children.Count == 2, "Newest training row should expire independently");
Ui.Send(TextNotificationsManager.Notifications[^1]);
Require(transients.Children[1] == previous && deadlines[0] == attackEnd, "Unrelated rows should survive the repeat");
CheckNotice(3, "Подготовка завершена: Солдат");

local.WinState = WinState.Lost;
Require(local.Spectating && !Static<bool>("CanShow", local, local), "Spectating former owner does not see completions");
house.InflictDamage(remoteBuilder, new Damage(1));
Start(trainer, "silent-worker");
Tick(5);
Require(training.CurrentItem() == null && Cues(local).SequenceEqual([trainingPulse, silentPulse]),
	"Training completed for the spectating former owner without adding a pulse");
CheckNotice(3, "Подготовка завершена: Солдат");

clock.Stop();
var alert = TextNotificationsManager.Notifications[0];
Ui.Send(alert);
Ui.Send(alert);
Require(transients.Children.Count == 4 && deadlines[^1] == Game.RunTime + 5683 &&
	transients.Children[^1].Get<LabelWidget>("TEXT").GetText() == $"{alert.Text} (2)",
	"Repeated attack feedback keeps the attack deadline");
TextNotificationsManager.AddTransientLine(local, "notification-under-attack");
Require(transients.Children.Count == 5 && deadlines[^1] == Game.RunTime + 4000,
	"Transient text with the same translation keeps the default duration");
clock.Start();
Console.WriteLine("OPW47F_ATTACK_CAPTION_5683_MS PASS");

var english = new FluentBundle(mod.Manifest.FluentCulture, ImmutableArray.Create("fixture|chrome.ftl", "fixture|rules.ftl"), mod.ModFiles);
Require(english.GetMessage("notification-under-attack") == "We are under attack!" &&
	english.GetMessage("actor-story-deca.name") == "Deca" &&
	english.GetMessage("notification-training-completed", ["name", english.GetMessage("actor-primitive-buildman.name")]) == "BuildMan ready.",
	"English catalogs supply the same notices and localized unit name");
renderer.BeginUI();
Ui.Draw();
renderer.EndFrame(null);
Ui.ResetAll();
world.Dispose();
mod.Dispose();
Log.Dispose();
Console.WriteLine("Production completion path checks passed");
Console.WriteLine("Action notices reached the in-game display");

void CheckNotice(int count, string text)
{
	var notifications = TextNotificationsManager.Notifications;
	Require(notifications.Count == count && notifications[^1].Pool == TextNotificationPool.Feedback && notifications[^1].Text == text,
		$"Expected {count} notifications ending in {text}; got {string.Join(", ", notifications.Select(n => n.Text))}");
	Require(transients.Children.Count == count && transients.IsVisible() &&
		transients.Children[^1].Get<LabelWidget>("TEXT").GetText() == text,
		$"The in-game transient widget displays {text}");
}

Actor Spawn(string type, Player owner, int x, int y, bool unfinished = false)
{
	var init = new TypeDictionary { new OwnerInit(owner), new LocationInit(new CPos(x, y)) };
	if (unfinished)
		init.Add(new UnderConstructionInit());

	return world.CreateActor(type, init);
}

PwProductionQueue Start(Actor factory, string upgrade)
{
	var production = factory.Trait<PwProductionQueue>();
	production.ResolveOrder(factory, Order.StartProduction(factory, upgrade, 1));
	return production;
}

void Tick(int ticks)
{
	for (var i = 0; i < ticks; i++)
		world.Tick();
}

static object[] Cues(Player player)
{
	var trait = player.PlayerActor.Trait<PwCompletionIndicators>();
	return ((IEnumerable)trait.GetType().GetProperty("Cues", InstanceInternal).GetValue(trait)).Cast<object>().ToArray();
}

static T Field<T>(object cue, string key) =>
	(T)cue.GetType().GetProperty(key, BindingFlags.Public | InstanceInternal).GetValue(cue);

static T Static<T>(string name, params object[] args) =>
	(T)typeof(PwCompletionIndicators).GetMethod(name, StaticInternal).Invoke(null, args);

static string Notice(object cue) => (string)cue.GetType().GetMethod("NoticeText", InstanceInternal).Invoke(cue, null);

static void CheckCue(object cue, Actor source, string type, int tick, ActorInfo completed)
{
	Require(Field<WPos>(cue, "Position") == source.CenterPosition && Field<int>(cue, "StartTick") == tick,
		$"{type} starts at the completion tick and snapshots the completed event source position");
	Require(Field<object>(cue, "Type").ToString() == type && Field<ActorInfo>(cue, "Completed") == completed,
		$"{type} identifies the completed building or upgrade");
}

static void Require(bool condition, string message)
{
	if (!condition)
		throw new InvalidOperationException(message);
}

sealed class RecordingSound : IPlatform, ISoundEngine
{
	public readonly List<(int Sample, bool Relative, WPos Position)> Played = [];
	public bool Dummy => false;
	public float Volume { get; set; }
	public ISoundEngine CreateSound(string device) => this;
	public ISoundSource AddSoundSourceFromMemory(byte[] data, int channels, int sampleBits, int sampleRate) =>
		new Source(BinaryPrimitives.ReadInt16LittleEndian(data));

	public ISound Play2D(ISoundSource sound, bool loop, bool relative, WPos pos, float volume, bool attenuateVolume)
	{
		Played.Add((((Source)sound).Sample, relative, pos));
		return null;
	}

	public SoundDevice[] AvailableDevices() => [];
	public void Dispose() { }
	public void StopAllSounds() { }
	public void SetSoundVolume(float volume, ISound music, ISound video) { }
	public void PauseSound(ISound sound, bool paused) => throw new NotSupportedException();
	public void StopSound(ISound sound) => throw new NotSupportedException();
	public void SetAllSoundsPaused(bool paused) => throw new NotSupportedException();
	public void SetListenerPosition(WPos position) { }
	public void SetSoundLooping(bool looping, ISound sound) => throw new NotSupportedException();
	public void SetSoundPosition(ISound sound, WPos position) => throw new NotSupportedException();
	public ISound Play2DStream(Stream stream, int channels, int sampleBits, int sampleRate, bool loop, bool relative, WPos pos, float volume) =>
		throw new NotSupportedException();
	public IPlatformWindow CreateWindow(Size size, WindowMode windowMode, float scaleModifier, int vertexBatchSize,
		int indexBatchSize, int videoDisplay, GLProfile profile) => throw new NotSupportedException();
	public IFont CreateFont(byte[] data) => throw new NotSupportedException();

	sealed record Source(int Sample) : ISoundSource
	{
		public void Dispose() { }
	}
}
