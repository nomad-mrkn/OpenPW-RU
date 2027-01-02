#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Eluant;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Scripting;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Tests
{
	// Lua helpers for the test maps (mods/pw/maps/*-test/test.lua). Orders are resolved directly on the actor's traits,
	// so a script can give the mod's own orders (gathering, construction) that the stock Lua API doesn't expose.
	[ScriptGlobal("PwTest")]
	public class PwTestGlobal : ScriptGlobal
	{
		PwTestSoundCapture soundCapture;

		public PwTestGlobal(ScriptContext context)
			: base(context) { }

		[Desc("Check Meteor sampling against the original tick and pixel grids without consuming world RNG.")]
		public bool MeteorGrid(int delay, int scatter)
		{
			var random = new MersenneTwister(Context.World.LobbyInfo.GlobalSettings.RandomSeed);
			var delays = new HashSet<int>();
			var offsets = new HashSet<int>();
			for (var i = 0; i < 4096; i++)
			{
				delays.Add(PwSpell.RollDelay(random, delay));
				offsets.Add(PwSpell.RollOffset(random, scatter));
			}

			return delays.SetEquals(Enumerable.Range(0, 48).Select(t => t * 2))
				&& offsets.SetEquals(Enumerable.Range(-80, 160).Select(x => x * 32));
		}

		[Desc("Compare Meteor attempts with the RU draw order at the center and opposite map corners.")]
		public bool MeteorStream(int delay, int scatter)
		{
			var seed = Context.World.LobbyInfo.GlobalSettings.RandomSeed;
			var expected = new MersenneTwister(seed);
			var actual = new MersenneTwister(seed);
			var bounds = Context.World.Map.Bounds;
			var cells = new[]
			{
				new CPos(bounds.Left, bounds.Top),
				new CPos(bounds.Right - 1, bounds.Bottom - 1),
				new CPos(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2)
			};

			foreach (var cell in cells)
			{
				var target = Context.World.Map.CenterOfCell(cell);
				for (var i = 0; i < 60; i++)
				{
					var ticks = expected.Next(48);
					var x = target.X / 32 + expected.Next(160) - 80;
					WPos? point = null;
					if (x >= bounds.Left * 32 && x < bounds.Right * 32)
					{
						var y = target.Y / 32 + expected.Next(160) - 80;
						if (y >= bounds.Top * 32 && y < bounds.Bottom * 32)
							point = new WPos(x * 32, y * 32, target.Z);
					}

					var impact = PwSpell.RollStep(actual, bounds, target, delay, scatter, out var jitter);
					if (impact != point || jitter != ticks * 2 || actual.TotalCount != expected.TotalCount)
						return false;
				}
			}

			return true;
		}

		[Desc("Record sound playback for a test map until EndSoundCapture is called.")]
		public void BeginSoundCapture() => soundCapture = new PwTestSoundCapture(Context.World.Map);

		[Desc("Count head-relative plays of any of the named WAV files since BeginSoundCapture.")]
		public int SoundCount(string[] files) => soundCapture.Count(files);

		[Desc("Stop recording sound playback and restore the usual sound engine.")]
		public void EndSoundCapture()
		{
			soundCapture?.Restore();
			soundCapture = null;
		}

		[Desc("Elapsed wall-clock milliseconds, for testing real-time effects such as attack warning cooldowns.")]
		public double WallTime => Game.RunTime;

		[Desc("Whether the test is playing a recorded match with the observer interface.")]
		public bool IsReplay => Context.World.IsReplay;

		[Desc("Whether the test is reconstructing a saved game from recorded orders.")]
		public bool IsLoadingGameSave => Context.World.IsLoadingGameSave;

		[Desc("Number of new offensive ground squads allocated by the active skirmish manager.")]
		public int GroundAttacks(Player player) => player.PlayerActor.TraitsImplementing<SquadManagerBotModule>()
			.Where(m => !m.IsTraitDisabled).Sum(m => m.GroundAttacks);

		[Desc("Last successful skirmish defense route search.")]
		public CPos DefensePoint(Player player) => player.PlayerActor.Trait<PwAssaultBotModule>().DefensePoint ?? default;

		[Desc("Whether the strength ratio qualifies for a follow-up assault.")]
		public bool WinsAssault(int attacks, int own, int enemy) => PwAssaultBotModule.Wins(attacks, own, enemy);

		[Desc("Requested army size for a unit type, before subtracting owned and queued units.")]
		public int ArmyRequest(Player player, string unit)
		{
			var center = PwBotUtils.BaseCenter(PwBotUtils.Owned(player.World, player));
			return player.PlayerActor.Trait<PwAssaultBotModule>().Requests(player, center, preview: true).GetValueOrDefault(unit);
		}

		[Desc("Guards assigned to the alarm at this cell.")]
		public int AlarmGuards(Player player, CPos cell) => player.PlayerActor.TraitsImplementing<PwDefenseBotModule>()
			.Where(m => !m.IsTraitDisabled).Sum(m => m.GuardCount(cell));

		[Desc("Whether the roster is below the hunt threshold before recruitment.")]
		public bool BelowHuntQuota(int hunting, int home, int percent) => PwHuntingBotModule.BelowQuota(hunting, home, percent);

		[Desc("Whether the ground squad waits after this assembly update.")]
		public bool AssemblyWaiting(int arrivals, int members, int updates) => PwAssaultBotModule.Waiting(arrivals, members, updates);

		[Desc("Campaign gathering cell for a main building, target and ground leader.")]
		public CPos CampaignAssembly(Actor main, Actor target, Actor leader) =>
			PwGatheringPoint.Assembly(main, target, leader, 8, 70);

		[Desc("Waypoint on a straight route with uniform clearance, or the target if no waypoint scores.")]
		public int AssemblyStep(int steps, bool clear)
		{
			var path = Enumerable.Range(0, steps + 1).Select(i => new CPos(steps - i, 0)).ToArray();
			return (PwGatheringPoint.Find(path, 70, _ => clear) ?? path[0]).X;
		}

		[Desc("The first ground assault's current gathering cell, or the origin if none is gathering.")]
		public CPos AssemblyPoint(Player player) => player.PlayerActor.TraitsImplementing<SquadManagerBotModule>()
			.Where(m => !m.IsTraitDisabled).SelectMany(m => m.Squads).Where(s => s.IsValid && s.AssemblyPoint.HasValue)
			.Select(s => s.AssemblyPoint.Value).FirstOrDefault();

		[Desc("Whether an active ground assault has left its initial gathering phase.")]
		public bool Departed(Player player) => player.PlayerActor.TraitsImplementing<SquadManagerBotModule>()
			.Where(m => !m.IsTraitDisabled).SelectMany(m => m.Squads).Any(s => s.IsValid && s.LeftAssembly);

		[Desc("Whether a cell is visible to a player.")]
		public bool IsVisible(Player player, CPos cell) => player.Shroud.IsVisible(cell);

		[Desc("Whether a cell is explored by a player.")]
		public bool IsExplored(Player player, CPos cell) => player.Shroud.IsExplored(cell);

		[Desc("A player's win state name (Undefined, Won or Lost).")]
		public string WinState(Player player) => player.WinState.ToString();

		[Desc("Apply damage from a specified attacker, or the world if no attacker is given.")]
		public void Damage(Actor victim, int amount, Actor attacker = null) =>
			victim.InflictDamage(attacker ?? victim.World.WorldActor, new Damage(amount));

		static void Resolve(Actor actor, Order order)
		{
			foreach (var t in actor.TraitsImplementing<IResolveOrder>().ToArray())
				t.ResolveOrder(actor, order);
		}

		[Desc("Issue an order targeting an actor (PwGather on a bush).")]
		public void OrderOn(Actor actor, string order, Actor target) =>
			Resolve(actor, new Order(order, actor, Target.FromActor(target), false));

		[Desc("Force attack an actor at the clicked world position.")]
		public void AttackAt(Actor actor, Actor target, WPos point) =>
			Resolve(actor, Orders.PwUnitOrderGenerator.WithAttackPoint(new Order("ForceAttack", actor, Target.FromActor(target), false),
				new int2(point.X / 32, point.Y / 32)));

		[Desc("Give the unit the Move order to a cell, as a right click does (Lua's Move skips the order).")]
		public void MoveOrder(Actor unit, CPos cell) => Resolve(unit, new Order("Move", unit, Target.FromCell(unit.World, cell), false));

		[Desc("Class name of the unit's current activity, or none.")]
		public string CurrentActivityType(Actor unit) => unit.CurrentActivity?.GetType().Name ?? "none";

		[Desc("Current animation frame of the unit's stride trait (IPwStride.Frame), or -1 when it has none.")]
		public int StrideFrame(Actor unit) => unit.TraitsImplementing<IPwStride>().FirstOrDefault()?.Frame ?? -1;

		[Desc("Give a Move order at a world position, retaining the click inside the cell.")]
		public void MoveToPosition(Actor unit, WPos position) => Resolve(unit, new Order("Move", unit, Target.FromPos(position), false));

		[Desc("Send a unit with the Attack command to a place, as the command panel's button and a click do (the real ",
			"AttackMove order; Lua's AttackMove queues the activity itself, without the order).")]
		public void AttackMove(Actor unit, CPos cell) => Resolve(unit, new Order("AttackMove", unit, Target.FromCell(unit.World, cell), false));

		[Desc("Send a unit to patrol between where it is and a place, as the Patrol button and a click do.")]
		public void Patrol(Actor unit, CPos cell) => Resolve(unit, PwPatrol.Patrol(unit, cell, false));

		[Desc("Send a transport to unload at a place, as the Unload button and a click on the ground do.")]
		public void UnloadAt(Actor transport, CPos cell) =>
			Resolve(transport, new Order(PwUnloadAt.OrderID, transport, Target.FromCell(transport.World, cell), false));

		[Desc("Order a worker onto a berry bush (the real gather order).")]
		public void Gather(Actor worker, Actor bush) => OrderOn(worker, BerryGatherer.OrderID, bush);

		[Desc("Whether a worker is running its gathering loop.")]
		public bool Gathering(Actor actor) => actor.CurrentActivity is GatherBerries;

		[Desc("Whether a berry-gathering worker is currently guiding a berry flight.")]
		public bool BerryFlying(Actor actor) => (actor.CurrentActivity as GatherBerries)?.IsBerryFlightActive ?? false;

		[Desc("Whether a worker is currently sending its casting beam to its work target.")]
		public bool LightningActive(Actor actor) =>
			actor.CurrentActivity is GatherBerries gathering ? gathering.IsLightningActive :
			actor.CurrentActivity is ConstructBuilding construction && construction.IsLightningActive;

		[Desc("Whether the specified worker is constructing the site and remains in the world.")]
		public bool ConstructionWorkerIsOutside(Actor site, Actor worker)
		{
			var construction = site.TraitOrDefault<UnderConstruction>();
			return construction?.Builder == worker && worker.IsInWorld;
		}

		[Desc("Workers holding a berry bush right now (gathering it), or -1 for anything else.")]
		public int Gatherers(Actor bush) => bush.TraitOrDefault<BerryBush>()?.Gatherers ?? -1;

		[Desc("Berries a worker is carrying, or -1 for anything else.")]
		public int Carried(Actor worker) => worker.TraitOrDefault<BerryGatherer>()?.Carried ?? -1;

		[Desc("The berries a worker takes per trip now (base 12 plus gathering upgrades), or -1 for anything else.")]
		public int TripAmount(Actor worker) => worker.TraitOrDefault<BerryGatherer>()?.TripAmount(worker) ?? -1;

		[Desc("A berry bush's idle art as sequence:frame; frame 0 is full and 3 almost empty.")]
		public string BerryArt(Actor bush)
		{
			var animation = bush.Trait<OpenRA.Mods.Common.Traits.Render.WithSpriteBody>().DefaultAnimation;
			animation.Tick(0);
			return $"{animation.CurrentSequence.Name}:{animation.CurrentFrame}";
		}

		[Desc("The Elf Wizard's flying-berry art as sequence:frame/length, or - when no berries are flying.")]
		public string BerryFlightArt(Actor worker)
		{
			if (worker.CurrentActivity is not GatherBerries gathering || !gathering.IsBerryFlightActive)
				return "-";

			return $"{gathering.BerryFlightSequence}:{gathering.BerryFlightFrame}/{gathering.BerryFlightFrameCount}";
		}

		[Desc("Berries left in a bush, or -1 for anything else.")]
		public int Berries(Actor bush) => bush.TraitOrDefault<BerryBush>()?.Remaining ?? -1;

		[Desc("The berry count shown by the world tooltip for a visible bush.")]
		public string BerryTooltip(Actor bush) => ((IProvideTooltipInfo)bush.Trait<BerryBush>()).TooltipText;

		[Desc("The resolved tooltip name of an actor type in the current language.")]
		public string Tooltip(Actor actor)
		{
			var tooltip = actor.Info.TraitInfoOrDefault<TooltipInfo>();
			return tooltip == null ? "" : FluentProvider.GetMessage(tooltip.Name);
		}

		[Desc("Set the berries left in a bush, up to its starting stock.")]
		public void SetBerries(Actor bush, int amount) => bush.Trait<BerryBush>().SetRemaining(amount);

		[Desc("A lobby option's value and label pairs, in dropdown order, comma separated.")]
		public string LobbyOptionChoices(string id)
		{
			var map = Game.ModData.MapCache[Context.World.Map.Uid];
			var option = map.PlayerActorInfo.TraitInfos<ILobbyOptions>()
				.Concat(map.WorldActorInfo.TraitInfos<ILobbyOptions>())
				.SelectMany(t => t.LobbyOptions(map)).Single(o => o.Id == id && o.IsVisible);
			return string.Join(",", option.Values.Select(v => $"{v.Key}={v.Value}"));
		}

		[Desc("The value selected in the lobby for an option.")]
		public string LobbyOptionValue(string id) => Context.World.LobbyInfo.GlobalSettings.OptionOrDefault(id, "");

		[Desc("Every unit a building's own training queue offers, prerequisites aside, comma separated.")]
		public string Trainable(Actor producer) =>
			string.Join(",", producer.TraitsImplementing<ProductionQueue>().SelectMany(q => q.AllItems()).Select(a => a.Name));

		[Desc("Every unit a building's queue offers, in the command panel's BuildPaletteOrder, comma separated.")]
		public string TrainableOrdered(Actor producer) =>
			string.Join(",", producer.TraitsImplementing<ProductionQueue>().SelectMany(q => q.AllItems())
				.OrderBy(a => a.TraitInfoOrDefault<BuildableInfo>()?.BuildPaletteOrder ?? 9999).Select(a => a.Name));

		[Desc("Select one actor, as a click would.")]
		public void Select(Actor actor) => actor.World.Selection.Combine(actor.World, new[] { actor }, false, true);

		[Desc("Whether a worker may place a building with its top left at a cell (the placement check).")]
		public bool CanPlace(Actor builder, string building, CPos cell)
		{
			var info = builder.World.Map.Rules.Actors[building];
			return Builder.CanPlace(builder.World, builder, info, info.TraitInfo<BuildingInfo>(), cell);
		}

		[Desc("Order a worker to construct a building at a cell (the real build order).")]
		public void Construct(Actor builder, string building, CPos cell) =>
			Resolve(builder, new Order(Builder.OrderID, builder, Target.FromCell(builder.World, cell), false) { TargetString = building });

		[Desc("Start training a unit at a building, as a click on its icon would (Lua's Build waits for every unit it ",
			"asked for, so it can't test refused units).")]
		public void Train(Actor producer, string unit) =>
			Resolve(producer, new Order("StartProduction", producer, false) { TargetString = unit, ExtraData = 1 });

		[Desc("Whether the player meets an actor type's prerequisites (its tech is available).")]
		public bool Available(Player player, string actorType)
		{
			var buildable = player.World.Map.Rules.Actors[actorType].TraitInfoOrDefault<BuildableInfo>();
			return buildable == null || player.PlayerActor.Trait<TechTree>().HasPrerequisites(buildable.Prerequisites);
		}

		[Desc("Population in use: units, including builders inside sites, plus reserved supply in the training queues.")]
		public int PopulationUsed(Player player) => PwPopulation.Used(player);

		[Desc("Population limit: what the player's finished buildings provide.")]
		public int PopulationLimit(Player player) => PwPopulation.Capacity(player);

		[Desc("Berries a player has earned (gathered, plus refunds) since the start; not its starting berries.")]
		public int Earned(Player player) => player.PlayerActor.Trait<PlayerResources>().Earned;

		[Desc("Berries a player has spent since the start.")]
		public int Spent(Player player) => player.PlayerActor.Trait<PlayerResources>().Spent;

		[Desc("The cost of a player's army units (armed units that aren't workers) alive now.")]
		public int ArmyValue(Player player) =>
			PwBotUtils.Owned(player.World, player).Where(a => a.IsInWorld && PwBotUtils.IsArmy(a.Info)).Sum(a => PwBotUtils.Cost(a.Info));

		[Desc("The cost of everything a player owns now: units, workers and buildings.")]
		public int AssetValue(Player player) => PwBotUtils.Owned(player.World, player).Sum(a => PwBotUtils.Cost(a.Info));

		[Desc("A unit's level, or -1 if it doesn't level.")]
		public int Level(Actor actor) => actor.TraitOrDefault<PwLevels>()?.Level ?? -1;

		[Desc("A unit's experience towards its next level, or -1 if it doesn't level.")]
		public int Experience(Actor actor) => actor.TraitOrDefault<PwLevels>()?.Experience ?? -1;

		[Desc("Give a unit experience, as kills would.")]
		public void GiveExperience(Actor actor, int amount) => actor.TraitOrDefault<PwLevels>()?.GiveExperience(amount);

		[Desc("The experience a unit needs for each level (its XpPerLevel, less the player's upgrades), or -1.")]
		public int ExperiencePerLevel(Actor actor) => actor.TraitOrDefault<PwLevels>()?.ExperiencePerLevel ?? -1;

		[Desc("A unit's spell power at its level (percent its spells' effect grows by), or 0.")]
		public int SpellPower(Actor actor) => actor.TraitOrDefault<PwLevels>()?.SpellPower ?? 0;

		[Desc("Raise a unit exactly this many levels (its experience towards the next one then starts from 0).")]
		public void GiveLevels(Actor actor, int levels)
		{
			var l = actor.TraitOrDefault<PwLevels>();
			if (l != null && levels > 0)
				l.GiveExperience(l.ExperiencePerLevel * levels - l.Experience);
		}

		[Desc("Whether the player has researched an upgrade level.")]
		public bool Researched(Player player, string upgrade) =>
			player.PlayerActor.TraitOrDefault<PwUpgrades>()?.IsResearched(upgrade) ?? false;

		[Desc("The minimap completion pulses shown now (PwCompletionIndicators), oldest first, comma separated: Construction, Research, Training.")]
		public string CompletionCues(Player player) =>
			string.Join(",", player.PlayerActor.TraitOrDefault<PwCompletionIndicators>()?.Cues.Select(c => c.Type.ToString()) ?? []);

		[Desc("The completion notices visible over the minimap now, as ExposureRadarWidget draws them from PwCompletionIndicators", "(construction and research; training shows no text), oldest first, separated by |.")]
		public string CompletionNotices()
		{
			var world = Context.World;
			return string.Join("|", world.LocalPlayer?.PlayerActor.TraitOrDefault<PwCompletionIndicators>()?.Cues
				.Where(c => c.Type != PwCompletionIndicators.Kind.Training && PwCompletionIndicators.NoticeVisibleAt(world.WorldTick - c.StartTick))
				.Select(c => c.NoticeText()) ?? []);
		}

		[Desc("How many attack markers (PwAttackAnnouncement) show on the player's minimap now.")]
		public int AttackMarkers(Player player)
		{
			var alert = player.PlayerActor.TraitOrDefault<PwAttackAnnouncement>();
			return alert?.Markers.Count(m => PwAttackAnnouncement.FrameAt(player.World.WorldTick - m.StartTick) >= 0) ?? 0;
		}

		[Desc("The text of every notification line so far (chat, notices), oldest first, separated by |.")]
		public string NotificationLines() => string.Join("|", TextNotificationsManager.Notifications.Select(n => n.Text));

		[Desc("Complete an upgrade level at once, as if researched.")]
		public void CompleteUpgrade(Player player, string upgrade) =>
			player.PlayerActor.Trait<PwUpgrades>().Complete(player.World.Map.Rules.Actors[upgrade]);

		[Desc("How many items a building's queues hold.")]
		public int QueueLength(Actor producer) => producer.TraitsImplementing<ProductionQueue>().Sum(q => q.AllQueued().Count());

		[Desc("Whether a producer currently trains the specified unit.")]
		public bool Training(Actor producer, string unit) =>
			producer.TraitsImplementing<ProductionQueue>().Any(q => q.CurrentItem()?.Item == unit);

		[Desc("Whether the specified unit has finished its queue time and is waiting to spawn.")]
		public bool TrainingReady(Actor producer, string unit) =>
			producer.TraitsImplementing<ProductionQueue>().Any(q => q.CurrentItem() is { Done: true } item && item.Item == unit);

		[Desc("Order a unit to pick up an item (the real pick-up order).")]
		public void PickUp(Actor unit, Actor item) => OrderOn(unit, PwItemUser.OrderID, item);

		[Desc("Whether a unit has a voice (Select, Action, Attack, Die, Work, Built).")]
		public bool HasVoice(Actor actor, string voice) => actor.TraitsImplementing<IVoiced>().Any(v => v.HasVoice(actor, voice));

		[Desc("Whether a right-click on the target would give this order (the order's targeter accepts it), as the ",
			"mouse does; orders given through Lua skip this check.")]
		public bool CanOrder(Actor actor, string order, Actor target)
		{
			var t = Target.FromActor(target);
			foreach (var o in actor.TraitsImplementing<IIssueOrder>().SelectMany(i => i.Orders))
			{
				var modifiers = TargetModifiers.None;
				string cursor = null;
				if (o.OrderID == order && o.CanTarget(actor, t, ref modifiers, ref cursor))
					return true;
			}

			return false;
		}

		[Desc("Meat a unit carries, or -1 if it can't carry any.")]
		public int CarriedMeat(Actor actor) => actor.TraitOrDefault<PwMeatEater>()?.Meat ?? -1;

		[Desc("Meat left in a piece of meat on the ground, or -1 for anything else.")]
		public int MeatAmount(Actor meat) => meat.TraitOrDefault<PwMeat>()?.Amount ?? -1;

		[Desc("Sets the meat left in a piece of meat on the ground (at least 1).")]
		public void SetMeatAmount(Actor meat, int amount) => meat.TraitOrDefault<PwMeat>()?.SetAmount(amount);

		[Desc("Create a kill drop at a cell, as PwDropsMeat does (Food sprite by amount, cell search).")]
		public void SpawnMeat(CPos cell, int amount) =>
			PwDropsMeat.Spawn(Context.World, cell, amount, PwDropsMeatInfo.DefaultActors);

		[Desc("A unit's mana, or -1 without any.")]
		public int Mana(Actor actor) => actor.TraitOrDefault<PwMana>()?.Mana ?? -1;

		[Desc("The most mana a unit can hold (-1 if it has none).")]
		public int MaxMana(Actor actor) => actor.TraitOrDefault<PwMana>()?.Max ?? -1;

		[Desc("What is left of a unit's shield (PwShield).")]
		public int Shield(Actor actor) => actor.TraitOrDefault<PwShield>()?.Pool ?? 0;

		[Desc("Whether the building has finished construction.")]
		public bool Finished(Actor actor) => actor.TraitOrDefault<UnderConstruction>()?.IsComplete ?? true;

		[Desc("Turns a unit's hunting on or off, as the Hunt button does.")]
		public void Hunt(Actor actor, bool on) => Resolve(actor, PwHunter.Toggle(actor, on));

		[Desc("Press and release a hotkey by its name (mod.chrome.yaml Hotkeys, e.g. ControlGroupCreate01), through the"
			+ " interface as the keyboard would. False if the hotkey is unknown or nothing handled it.")]
		public bool PressHotkey(string name)
		{
			if (!Game.ModData.Hotkeys.Definitions.Any(d => d.Name == name))
				return false;

			// The panels set their buttons' keys as they update: let them see the current selection first, as the frames
			// between a click and a key press do.
			OpenRA.Widgets.Ui.Tick();
			var key = Game.ModData.Hotkeys[name].GetValue();
			var handled = OpenRA.Widgets.Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = key.Key, Modifiers = key.Modifiers, MultiTapCount = 1 });
			OpenRA.Widgets.Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Up, Key = key.Key, Modifiers = key.Modifiers, MultiTapCount = 1 });
			return handled;
		}

		[Desc("Visible selection labels and their tooltips after an interface update, separated by |.")]
		public string SelectionStats()
		{
			OpenRA.Widgets.Ui.Tick();
			return string.Join("|", OpenRA.Widgets.Ui.Root.Get("SELECTION_PANEL").Children
				.OfType<OpenRA.Mods.Common.Widgets.LabelWithTooltipWidget>()
				.Where(w => w.IsVisible()).Select(w => $"{w.GetText()}\n{w.GetTooltipText?.Invoke()}"));
		}

		[Desc("The level badges the selection panel shows after an interface update: the large portrait's (empty when hidden),",
			"then | and each visible grid portrait's, comma separated (- for a portrait without one).")]
		public string LevelBadges()
		{
			OpenRA.Widgets.Ui.Tick();
			var panel = OpenRA.Widgets.Ui.Root.Get("SELECTION_PANEL");
			var portrait = panel.Get<OpenRA.Mods.Pw.Widgets.StretchedImageWidget>("LEVEL_BADGE");
			var grid = panel.Children.Where(w => w.Id.StartsWith("UNIT_", System.StringComparison.Ordinal) && w.IsVisible())
				.Select(w => w.Get<OpenRA.Mods.Pw.Widgets.StretchedImageWidget>("LEVEL_BADGE"))
				.Select(b => b.IsVisible() ? b.GetImageName() : "-");
			return (portrait.IsVisible() ? portrait.GetImageName() : "") + "|" + string.Join(",", grid);
		}

		[Desc("Whether the unit is holding its place (PwHold, the Hold command).")]
		public bool Holding(Actor actor) => PwHold.IsHolding(actor);

		[Desc("Issue Guard without selecting an escort target.")]
		public void Guard(Actor actor) => Resolve(actor, new Order(PwHold.GuardOrderID, actor, false));

		[Desc("The command panel's slots after an interface update: each visible slot's tooltip title, with ! when it is",
			"greyed out, or - for a hidden slot; | between the Orders group (the first six) and the unit's own actions.")]
		public string CommandSlots()
		{
			OpenRA.Widgets.Ui.Tick();
			var slots = OpenRA.Widgets.Ui.Root.Get("COMMAND_PANEL").Children.OfType<OpenRA.Mods.Common.Widgets.ButtonWidget>()
				.Where(b => b.Id.StartsWith("SLOT_", System.StringComparison.Ordinal)).ToArray();
			static string Name(OpenRA.Mods.Common.Widgets.ButtonWidget b) =>
				!b.IsVisible() ? "-" : (b.IsDisabled() ? "!" : "") + (b.GetTooltipText?.Invoke() ?? "");
			var orders = slots.Take(OpenRA.Mods.Pw.Widgets.Logic.CommandPanelLogic.OrderSlots).Select(Name);
			var actions = slots.Skip(OpenRA.Mods.Pw.Widgets.Logic.CommandPanelLogic.OrderSlots).Where(b => b.IsVisible()).Select(Name);
			return string.Join(",", orders) + "|" + string.Join(",", actions);
		}

		[Desc("The mana bars on the group's portraits after an interface update: each visible portrait's bar as a percentage of",
			"its full width, comma separated (- for a portrait without one).")]
		public string GroupManaBars()
		{
			OpenRA.Widgets.Ui.Tick();
			var panel = OpenRA.Widgets.Ui.Root.Get("SELECTION_PANEL");
			return string.Join(",", panel.Children.Where(w => w.Id.StartsWith("UNIT_", System.StringComparison.Ordinal) && w.IsVisible())
				.Select(w => (Bar: w.Get("MANA"), Back: w.Get("MANA_BACK")))
				.Select(p => p.Bar.IsVisible()
					? (p.Bar.Bounds.Width * 100 / System.Math.Max(1, p.Back.Bounds.Width)).ToString(System.Globalization.CultureInfo.InvariantCulture)
					: "-"));
		}

		[Desc("The sequence the unit's body shows now (WithInfantryBody): stand, walk, attack, ...")]
		public string BodySequence(Actor actor)
		{
			var field = typeof(OpenRA.Mods.Common.Traits.Render.WithInfantryBody).GetField("DefaultAnimation",
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
			var body = actor.TraitsImplementing<OpenRA.Mods.Common.Traits.Render.WithInfantryBody>().First(b => !b.IsTraitDisabled);
			return ((OpenRA.Graphics.Animation)field.GetValue(body)).CurrentSequence.Name;
		}

		[Desc("Sends the units to a cell as a right click with all of them selected does: a spot around it for each (PwGroupMove).")]
		public void GroupMove(Actor[] units, CPos cell)
		{
			var target = Target.FromCell(Context.World, cell);
			foreach (var order in Orders.PwGroupMove.Spread(Context.World, units.Select(u => new Order("Move", u, target, false))))
				Resolve(order.Subject, order);
		}

		[Desc("How far right of the Orders group's first slot the first of the unit's own actions is, after an interface update.")]
		public int ActionsOffset()
		{
			OpenRA.Widgets.Ui.Tick();
			var panel = OpenRA.Widgets.Ui.Root.Get("COMMAND_PANEL");
			return panel.Get($"SLOT_{OpenRA.Mods.Pw.Widgets.Logic.CommandPanelLogic.OrderSlots}").Bounds.X - panel.Get("SLOT_0").Bounds.X;
		}

		[Desc("Whether exactly these actors are selected.")]
		public bool SelectedExactly(Actor[] actors) =>
			Context.World.Selection.Actors.Count == actors.Length && actors.All(a => Context.World.Selection.Contains(a));

		[Desc("Selects these actors (replacing the selection), as a drag box does.")]
		public void SelectAll(Actor[] actors) => actors[0].World.Selection.Combine(actors[0].World, actors, false, false);

		[Desc("Sets the meat a unit carries.")]
		public void SetMeat(Actor actor, int amount) => actor.TraitOrDefault<PwMeatEater>()?.SetMeat(amount);

		[Desc("Drop the meat a unit carries, as its meat icon in the selection panel does (the real order).")]
		public void DropMeat(Actor actor) => Resolve(actor, new Order(PwMeatEater.DropOrderID, actor, false));

		[Desc("Submit a line of the in-game chat as Enter in the chat box does, for the original's cheats (PwReleaseCheats):",
			"true when it was taken as a cheat (its order then follows, as any order).")]
		public bool SubmitChat(string text) => PwReleaseCheats.TrySubmit(Context.World, text);

		[Desc("The campaign cheat's story folder and destination folder, separated by a slash, or empty if rejected.")]
		public string CampaignCheatRoute(string folder, string text)
		{
			var map = PwReleaseCheats.FindCampaignMap(folder);
			if (map == null || PwReleaseCheats.CampaignRequest(text) is not { } request
				|| PwReleaseCheats.CampaignStage(map, request) is not { } route)
				return "";

			return Path.GetFileName(route.Story?.Path) + "/" + Path.GetFileName(route.Next?.Path);
		}

		[Desc("Whether the player can see or has explored a cell: visible, explored, or shrouded.")]
		public string ShroudStatus(Player player, CPos cell) =>
			player.Shroud.IsVisible(cell) ? "visible" : player.Shroud.IsExplored(cell) ? "explored" : "shrouded";

		[Desc("The unit's flat attack bonus, combined from all traits.")]
		public int AttackBonus(Actor actor) => actor.TraitsImplementing<IPwStatBonus>().Sum(b => b.AttackBonus);

		[Desc("The unit's flat armour bonus, combined from all traits.")]
		public int ArmorBonus(Actor actor) => actor.TraitsImplementing<IPwStatBonus>().Sum(b => b.ArmorBonus);

		[Desc("Makes the units meet and share their meat, as the Share meat button does (the first takes the order).")]
		public void ShareMeat(Actor[] units) => Resolve(units[0], PwMeatEater.Share(units));

		[Desc("Whether the player can see the actor (fog and stealth: a hidden trap needs a detector near it).")]
		public bool CanSee(Player player, Actor actor) => actor.CanBeViewedByPlayer(player);

		[Desc("Whether the player is exposed: no main building for PwExposure's delay.")]
		public bool Exposed(Player player) => player.World.WorldActor.Trait<PwExposure>().IsExposed(player);

		[Desc("Ticks left before the player is exposed: -1 with a main building, 0 once exposed.")]
		public int ExposureTicksLeft(Player player) => player.World.WorldActor.Trait<PwExposure>().TicksLeft(player);

		[Desc("Whether the viewer sees the actor as an exposed enemy's red marker.")]
		public bool Marked(Player viewer, Actor actor) => actor.World.WorldActor.Trait<PwExposure>().IsMarked(actor, viewer);

		[Desc("Whether a unit's hunting is on.")]
		public bool Hunting(Actor actor) => actor.TraitOrDefault<PwHunter>()?.Hunting ?? false;

		[Desc("Demon: cast a spell (PwSpell Name) on a unit, as the spell button and a click would.")]
		public void CastOn(Actor caster, string spell, Actor target) =>
			Resolve(caster, PwSpell.Cast(caster, spell, Target.FromActor(target)));

		[Desc("Turn a spell's casting on its own (Cure) on or off, as a right click on its button.")]
		public void SetAutoCast(Actor caster, string spell, bool on) =>
			Resolve(caster, PwSpell.SetAutoCast(caster, spell, on));

		[Desc("Whether the caster casts a spell on its own (its button glows).")]
		public bool AutoCast(Actor caster, string spell) =>
			caster.TraitsImplementing<PwSpell>().Any(s => s.Info.Name == spell && s.AutoCast);

		[Desc("Whether a condition has paused the aircraft's movement.")]
		public bool FlightPaused(Actor actor) => actor.Trait<Aircraft>().IsTraitPaused;

		[Desc("Whether the actor has a Primitive Wars bullet in flight.")]
		public bool BulletInFlight(Actor actor) =>
			Context.World.Effects.OfType<Projectiles.PwBullet>().Any(b => b.Shooter == actor);

		[Desc("Current cast table index at the original attack position, or -1 when absent.")]
		public int CastFrameAt(string image, WPos origin) =>
			Context.World.Effects.OfType<Effects.PwSpriteEffect>().Select(e => e.CastFrameAt(image, origin)).DefaultIfEmpty(-1).Max();

		[Desc("Whether a sprite effect with this image and sequence exists in the world.")]
		public bool HasSpriteEffect(string image, string sequence)
		{
			const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
			var type = typeof(Common.Effects.SpriteEffect);
			var animation = type.GetField("anim", Flags);
			var name = type.GetField("sequence", Flags);
			return Context.World.Effects.OfType<Common.Effects.SpriteEffect>().Any(e =>
				((Graphics.Animation)animation.GetValue(e)).Name == image && (string)name.GetValue(e) == sequence);
		}

		[Desc("Turn a unit to stone for some ticks, as Stone curse does (its petrified condition).")]
		public void Petrify(Actor unit, int ticks)
		{
			var stone = unit.TraitsImplementing<ExternalCondition>()
				.FirstOrDefault(c => c.Info.Condition == "petrified" && c.CanGrantCondition(unit));
			stone?.GrantCondition(unit, unit, ticks);
		}

		[Desc("Set a unit's mana (PwMana).")]
		public void SetMana(Actor actor, int mana) => actor.TraitOrDefault<PwMana>()?.SetShare(0, mana);

		[Desc("Bodies lying within a cell of the cell's centre that Resurrect could raise (PwGraveyard), as the player sees.")]
		public int Bodies(Player player, CPos cell) =>
			player.World.WorldActor.Trait<PwGraveyard>().Open(player.World, player)
				.Count(g => (g.Position - player.World.Map.CenterOfCell(cell)).HorizontalLengthSquared <= WDist.FromCells(1).LengthSquared);

		[Desc("Demon: cast a spell on a place.")]
		public void CastAt(Actor caster, string spell, CPos cell) =>
			Resolve(caster, PwSpell.Cast(caster, spell, Target.FromCell(caster.World, cell)));

		[Desc("Cast a spell at a point dx, dy original pixels from a cell's centre (Resurrect's click hit test).")]
		public void CastAtPixel(Actor caster, string spell, CPos cell, int dx, int dy)
		{
			var pos = caster.World.Map.CenterOfCell(cell) + new WVec(dx * 32, dy * 32, 0);
			Resolve(caster, PwSpell.Cast(caster, spell, Target.FromPos(pos)));
		}

		[Desc("Demon: cast a spell on the caster itself.")]
		public void CastSelf(Actor caster, string spell)
		{
			// A place-targeted spell needs a terrain target; a freshly created actor is not in the world yet.
			var target = caster.TraitsImplementing<PwSpell>().Any(s => s.Info.Name == spell && s.Info.Target == PwSpellTarget.Ground)
				? Target.FromPos(caster.World.Map.CenterOfCell(caster.Location))
				: Target.FromActor(caster);
			Resolve(caster, PwSpell.Cast(caster, spell, target));
		}

		[Desc("Tyrano: the units meet and merge, as the merge button does (the first takes the order).")]
		public void Merge(Actor[] units) => Resolve(units[0], PwMerge.Merge(units));

		[Desc("Tyrano: a merged unit lets its parts go again (the Split button).")]
		public void Split(Actor merged) => Resolve(merged, PwMerged.Split(merged));

		[Desc("How many units a merged unit holds (-1 if it isn't one).")]
		public int MergedParts(Actor merged) => merged.TraitOrDefault<PwMerged>()?.Parts.Count ?? -1;

		[Desc("Tyrano: disguise a unit as its wild creature, or turn it back (the Disguise button).")]
		public void Disguise(Actor actor, bool on) => Resolve(actor, PwDisguise.Toggle(actor, on));

		[Desc("Whether a unit is disguised.")]
		public bool Disguised(Actor actor) => actor.TraitOrDefault<PwDisguise>()?.Disguised ?? false;

		[Desc("The internal name of the player the actor appears to belong to (a disguised unit: the Creeps).")]
		public string AppearsOwnedBy(Actor actor) =>
			actor.EffectiveOwner != null && actor.EffectiveOwner.Disguised ? actor.EffectiveOwner.Owner.InternalName : actor.Owner.InternalName;

		[Desc("A number from the rules as the game loaded them (inheritance and map rules applied), so tests follow a " +
			"balance change: Rule(\"tyrano-twinvelocis\", \"Health\", \"HP\"). The trait is named as in the YAML, with " +
			"its @suffix when it has one (\"Armament@PRIMARY\"). A distance gives its length in world units.")]
		public int Rule(string actorType, string trait, string field)
		{
			if (!Context.World.Map.Rules.Actors.TryGetValue(actorType, out var info))
				throw new LuaException($"Rule: no actor type {actorType}");

			var at = trait.IndexOf('@');
			var (name, instance) = at < 0 ? (trait, null) : (trait[..at], trait[(at + 1)..]);
			var traitInfo = info.TraitInfos<TraitInfo>().FirstOrDefault(t => t.GetType().Name == name + "Info"
				&& (instance == null || t.InstanceName == instance))
				?? throw new LuaException($"Rule: {actorType} has no {trait}");

			return Number(traitInfo, field) ?? throw new LuaException($"Rule: {actorType} {trait} has no number {field}");
		}

		[Desc("A string field from the rules as the game loaded them, for a trait named as in Rule.")]
		public string RuleString(string actorType, string trait, string field)
		{
			if (!Context.World.Map.Rules.Actors.TryGetValue(actorType, out var info))
				throw new LuaException($"RuleString: no actor type {actorType}");

			var at = trait.IndexOf('@');
			var (name, instance) = at < 0 ? (trait, null) : (trait[..at], trait[(at + 1)..]);
			var traitInfo = info.TraitInfos<TraitInfo>().FirstOrDefault(t => t.GetType().Name == name + "Info"
				&& (instance == null || t.InstanceName == instance))
				?? throw new LuaException($"RuleString: {actorType} has no {trait}");
			var value = traitInfo.GetType().GetField(field)?.GetValue(traitInfo)
				?? throw new LuaException($"RuleString: {actorType} {trait} has no field {field}");
			return value as string ?? value.ToString();
		}

		[Desc("As Rule, but the fallback when the actor has no such trait (armour on an actor without PwArmor: 0).")]
		public int RuleOr(string actorType, string trait, string field, int fallback)
		{
			if (!Context.World.Map.Rules.Actors.TryGetValue(actorType, out var info))
				throw new LuaException($"RuleOr: no actor type {actorType}");

			var at = trait.IndexOf('@');
			var (name, instance) = at < 0 ? (trait, null) : (trait[..at], trait[(at + 1)..]);
			var found = info.TraitInfos<TraitInfo>().Any(t => t.GetType().Name == name + "Info" && (instance == null || t.InstanceName == instance));
			return found ? Rule(actorType, trait, field) : fallback;
		}

		[Desc("A number from a weapon's rules: the weapon's own field (ReloadDelay, Range), else the first of its " +
			"warheads that has it (Damage): Weapon(\"TwinVelocisHit\", \"Damage\").")]
		public int Weapon(string weapon, string field)
		{
			if (!Context.World.Map.Rules.Weapons.TryGetValue(weapon.ToLowerInvariant(), out var info))
				throw new LuaException($"Weapon: no weapon {weapon}");

			return Number(info, field) ?? info.Warheads.Select(w => Number(w, field)).FirstOrDefault(n => n != null)
				?? throw new LuaException($"Weapon: {weapon} has no number {field}");
		}

		// A public field or property holding a number (or a distance), or null.
		static int? Number(object source, string field)
		{
			var type = source.GetType();
			var value = type.GetField(field)?.GetValue(source) ?? type.GetProperty(field)?.GetValue(source);
			return value switch
			{
				int i => i,
				long l => (int)l,
				short s => s,
				byte b => b,
				WDist d => d.Length,
				_ => null,
			};
		}

		[Desc("Zero-based Bubble sequence frame, or -1 when the overlay is hidden.")]
		public int BubbleFrame(Actor actor) => actor.Trait<WithPwBubble>().Frame;

		[Desc("Whether the actor shows the coloured tint of a condition (petrified, stunned): the condition is on.")]
		public bool Tinted(Actor actor, string condition) =>
			actor.TraitsImplementing<WithColoredOverlay>().Any(o => !o.IsTraitDisabled && o.Info.RequiresCondition != null
				&& o.Info.RequiresCondition.Variables.Contains(condition));

		static readonly FieldInfo ConditionCacheField = typeof(Actor).GetField("conditionCache",
			BindingFlags.Instance | BindingFlags.NonPublic);

		[Desc("Enabled target types of the actor, comma separated (Ground, Structure, Hover, Air, ...).")]
		public string TargetTypes(Actor actor) => string.Join(",", actor.GetEnabledTargetTypes());

		[Desc("Whether the actor currently has the named condition granted (any token alive).")]
		public bool HasCondition(Actor actor, string condition) =>
			ConditionCacheField?.GetValue(actor) is Dictionary<string, int> cache
			&& cache.TryGetValue(condition, out var count) && count > 0;

		[Desc("Whether an enabled weapon has started its reload, including the initial wind-up.")]
		public bool IsReloading(Actor actor) =>
			actor.TraitsImplementing<Armament>().Any(a => !a.IsTraitDisabled && a.IsReloading);

		[Desc("Grant an external condition on a unit for the given world ticks (the trait's duration convention).")]
		public void ApplyCondition(Actor unit, string condition, int ticks)
		{
			var trait = unit.TraitsImplementing<ExternalCondition>()
				.FirstOrDefault(c => c.Info.Condition == condition && c.CanGrantCondition(unit));
			trait?.GrantCondition(unit, unit, ticks);
		}

		[Desc("Frames in a sequence of the loaded map sequences, or -1 when the sequence does not exist.")]
		public int SequenceLength(string image, string sequence)
		{
			var sequences = Context.World.Map.Sequences;
			if (!sequences.Images.Contains(image) || !sequences.Sequences(image).Contains(sequence))
				return -1;

			return sequences.GetSequence(image, sequence).Length;
		}

		[Desc("Tick length in ms of a sequence of the loaded map sequences, or -1 when the sequence does not exist.")]
		public int SequenceTick(string image, string sequence)
		{
			var sequences = Context.World.Map.Sequences;
			if (!sequences.Images.Contains(image) || !sequences.Sequences(image).Contains(sequence))
				return -1;

			return sequences.GetSequence(image, sequence).Tick;
		}
	}
}
