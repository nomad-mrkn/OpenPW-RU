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

using System;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Mods.Pw.Warheads;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("The campaign's computer players, after the original AI running their scripts (JW2_16; docs/formats/text.md",
		"has the commands as Pw.exe runs them). Each player has wanted counts of unit types (SET_UNIT_MAKE, or a count",
		"for every unit of a tier) and trains up to them, builds the building that trains a wanted unit (and its",
		"prerequisites) when it has none, houses for its population and workers for its berries. It attacks when the",
		"attack interval has passed, when its army reaches the attack counter, or when its army's strength (HP, attack",
		"and armour) is a share of the enemy's whole army (winable) or of the enemy units at the enemy's base (attack",
		"back), or, with UNIT_BY_ENEMY, when it has the units that counter the enemy's (Counters). With UNIT_BY_ENEMY it",
		"also trains those counters, on top of its own wanted units. An attack takes some of the units at home, gathers",
		"part of the way to the enemy, then goes for it. A",
		"share of the units at home hunts. The placed army is home army like any (in the original P01 the first attack",
		"is the 3 placed Skeletons and 2 Zombies with 4 trained ones); units in the mission script's teams can be kept",
		"out of all this (ON_EXCEPT_TRIGGER_TEAM). Settings",
		"are by player and come from the missions' map rules (AssetInstaller/Campaign.cs); a later set replaces them",
		"once the player has made a number of attacks (the scripts' GO_IF_OVER_ATTCNT). Only the campaign maps load it",
		"(rules/campaign-ai.yaml).")]
	public class PwCampaignBotModuleInfo : ConditionalTraitInfo
	{
		[Desc("By player (internal name): the units it wants, and how many of each.")]
		public readonly Dictionary<string, Dictionary<string, int>> Train = [];

		[Desc("By player: its script's settings, by command without SET_ (ATTACK_COUNTER, ATTACK_INTERVAL, ATTACK_WINABLE,",
			"ATTACK_BACK, ATTACK_UNIT, ATTACK_UNIT_PS, ATTACK_MOVE, HUNT, NO_SUPPLY_BY_UNIT, NO_BUILDER_BERY, UPGRADE_BERY, UNIT_BY_ENEMY; PASSIVE 1",
			"for UNUSE_SCRIPT or UNUSED_SCRIPT, no AI at all; others are kept but not played). Settings left out take the",
			"original's defaults.")]
		public readonly Dictionary<string, Dictionary<string, int>> Settings = [];

		[Desc("By player: after this many attacks the Later settings and LaterTrain apply.")]
		public readonly Dictionary<string, int> LaterAfter = [];

		[Desc("By player: the settings that change after LaterAfter attacks. ADD_<setting> adds to a setting at each",
			"attack from then on, up to ADD_<setting>_MAX.")]
		public readonly Dictionary<string, Dictionary<string, int>> Later = [];

		[Desc("By player: the wanted units after LaterAfter attacks.")]
		public readonly Dictionary<string, Dictionary<string, int>> LaterTrain = [];

		[Desc("By the AI's race and enemy unit type: the third counter whose percent the attack decision (FUN_0041c470)",
			"takes from the second counter instead of the production table's third value (Pw.exe 0x547b28). Only entries",
			"where the two percents differ are listed.")]
		public readonly Dictionary<string, Dictionary<string, Dictionary<string, int>>> CounterAttackPercents = [];

		[Desc("Whatever its script, it wants its race's detector (Detectors) against the enemy's invisible units of these",
			"types: one for every 4 of them, and one more (Pw.exe FUN_0041e670, table 0x5477e4).")]
		public readonly HashSet<string> DetectorsAgainst = [];

		[Desc("By the AI's race: its detector.")]
		public readonly Dictionary<string, string> Detectors = [];

		[Desc("Whatever its script, it wants its race's siege unit (Siege) against the enemy's towers of these types.")]
		public readonly HashSet<string> SiegeAgainst = [];

		[Desc("By the AI's race: its siege unit and the percent of the enemy's towers it wants of it, to which",
			"UNIT_BY_ENEMY is added (Pw.exe table 0x549328).")]
		public readonly Dictionary<string, Dictionary<string, int>> Siege = [];

		[Desc("By player: placed units (map actor names) the mission script moves itself; they never join attacks",
			"or hunt (ON_EXCEPT_TRIGGER_TEAM).")]
		public readonly Dictionary<string, HashSet<string>> Kept = [];

		[Desc("Buildings go between these many cells from the base centre.")]
		public readonly int MinBaseRadius = 3;

		public readonly int MaxBaseRadius = 14;

		[Desc("Free cells kept around a new building.")]
		public readonly int Spacing = 1;

		[Desc("Most workers (the original's cap, before NO_BUILDER_BERY's share).")]
		public readonly int MaxWorkers = 15;

		[Desc("Half the side of each base's berry survey square in cells.")]
		public readonly int BushRadius = 15;

		[Desc("Ticks an attack waits at most at its gathering point for its stragglers (the original's 8 AI turns of 128",
			"original ticks).")]
		public readonly int GatherTicks = PwTime.Ticks(8 * 128);

		[Desc("Enemy units this many cells from the enemy's main building are its base's defenders (ATTACK_BACK; the",
			"original's 640 pixels).")]
		public readonly int DefendersRadius = 20;

		[Desc("How far around a target or gathering point it looks for a cell its units can reach.")]
		public readonly int ReachRadius = 8;

		[Desc("Population above which the counter or winable check attacks regardless of army size (the original's 144).")]
		public readonly int FullPopulation = 144;

		public override object Create(ActorInitializer init) { return new PwCampaignBotModule(init.Self, this); }
	}

	public partial class PwCampaignBotModule : ConditionalTrait<PwCampaignBotModuleInfo>, IBotTick, IPostWorldLoaded, IResolveOrder
	{
		// The original's defaults (Pw.exe FUN_00419410). ATTACK_UNIT -1: every unit at home.
		static readonly Dictionary<string, int> Defaults = new()
		{
			{ "ATTACK_COUNTER", 0 }, { "ATTACK_INTERVAL", 0 }, { "ATTACK_WINABLE", 120 }, { "ATTACK_BACK", 120 },
			{ "ATTACK_UNIT", -1 }, { "ATTACK_UNIT_PS", 100 }, { "ATTACK_MOVE", 70 }, { "HUNT", 20 },
			{ "NO_SUPPLY_BY_UNIT", 125 }, { "NO_BUILDER_BERY", 0 }, { "UNIT_BY_ENEMY", 0 }, { "PASSIVE", 0 },
			{ "UPGRADE_BERY", -1 },
		};

		// ATTACK_INTERVAL counts in steps of 22 original ticks; the original attacks when the quotient is above it.
		static readonly int IntervalStep = PwTime.Ticks(22);
		const int PlayerSlots = 8;
		static readonly int SlotTicks = PwTime.Ticks(16);

		readonly World world;
		readonly Player player;
		Player opponent;
		readonly HashSet<Actor> attacking = [];
		readonly HashSet<Actor> assigned = [];
		readonly List<Actor> pendingHunters = [];
		bool resumeHunters;
		readonly Dictionary<string, int> added = [];
		HashSet<Actor> kept;
		TechTree techTree;
		int attacks, lastInterval, turnOffset;
		bool wantsGathering, wantsMorphosis, hasHuntingGround;

		// The attack gathering on its way (the original forms one at a time).
		List<Actor> squad;
		CPos gatherAt, targetCell;
		int gatherUntil;

		public PwCampaignBotModule(Actor self, PwCampaignBotModuleInfo info)
			: base(info)
		{
			world = self.World;
			player = self.Owner;
		}

		string Name => player.InternalName;

		// Its decisions: in the chat with bot debugging on, and always in debug.log (headless campaign runs).
		static void Note(string format, params object[] args)
		{
			AIUtils.BotDebug(format, args);
			Log.Write("debug", string.Format(System.Globalization.CultureInfo.InvariantCulture, format, args));
		}

		bool InLaterPhase => Info.LaterAfter.TryGetValue(Name, out var after) && attacks >= after;

		int Setting(string name)
		{
			var value = InLaterPhase && Info.Later.TryGetValue(Name, out var later) && later.TryGetValue(name, out var l) ? l
				: Info.Settings.TryGetValue(Name, out var settings) && settings.TryGetValue(name, out var s) ? s
				: Defaults[name];

			if (added.TryGetValue(name, out var extra))
			{
				var max = Info.Later.TryGetValue(Name, out var lat) && lat.TryGetValue($"ADD_{name}_MAX", out var m) ? m : int.MaxValue;
				value = System.Math.Min(max, value + extra);
			}

			return value;
		}

		// The script's wanted units, and with UNIT_BY_ENEMY the counters of the enemy's units on top (FUN_0041e670).
		Dictionary<string, int> Wanted(Player enemy)
		{
			var train = InLaterPhase && Info.LaterTrain.TryGetValue(Name, out var later) ? later
				: Info.Train.TryGetValue(Name, out var t) ? t : [];
			var wanted = new Dictionary<string, int>(train);
			var extra = new Dictionary<string, int>();
			foreach (var (counter, count) in CounterWants(enemy))
				extra[counter] = extra.GetValueOrDefault(counter) + count;

			// Against invisible units and towers, as the original's production does for every computer player.
			var race = player.Faction.InternalName;
			var enemyUnits = enemy == null ? [] : PwBotUtils.Owned(world, enemy).Where(a => a.IsInWorld).ToList();
			var invisible = enemyUnits.Count(a => Info.DetectorsAgainst.Contains(a.Info.Name));
			if (invisible > 0 && Info.Detectors.TryGetValue(race, out var detector))
				extra[detector] = invisible / 4 + 1;

			var towers = enemyUnits.Count(a => Info.SiegeAgainst.Contains(a.Info.Name));
			if (towers > 0 && Info.Siege.TryGetValue(race, out var siege))
				foreach (var (unit, percent) in siege)
					extra[unit] = extra.GetValueOrDefault(unit) + towers * (percent + Setting("UNIT_BY_ENEMY")) / 100;

			foreach (var (type, count) in extra)
				wanted[type] = wanted.GetValueOrDefault(type) + count;

			return wanted;
		}

		// UNIT_BY_ENEMY (Pw.exe FUN_0041e670, FUN_0041c470): for each of the enemy's unit types with counters, each
		// counter and how many of it the enemy's count calls for, its count x (percent + UNIT_BY_ENEMY) / 100.
		List<(string Counter, int Count)> CounterWants(Player enemy)
		{
			var byEnemy = Setting("UNIT_BY_ENEMY");
			if (byEnemy <= 0 || enemy == null || !player.PlayerActor.Info.TraitInfo<PwAssaultBotModuleInfo>().Counters.TryGetValue(player.Faction.InternalName, out var table))
				return [];

			var wants = new List<(string, int)>();
			foreach (var type in PwBotUtils.Owned(world, enemy).Where(a => a.IsInWorld).GroupBy(a => a.Info.Name))
				if (table.TryGetValue(type.Key, out var counters))
					foreach (var (counter, percent) in counters)
						wants.Add((counter, type.Count() * (percent + byEnemy) / 100));

			return wants;
		}

		// The attack decision's counter totals (Pw.exe FUN_0041c470): the required enemy counters and the owned counters.
		// The original repeats the second entry's percent for the third entry where the production manager uses the
		// third's own (CounterAttackPercents lists those entries; docs/formats/text.md).
		(int Required, int Owned) CounterAttackTotals(Player enemy, List<Actor> owned)
		{
			var byEnemy = Setting("UNIT_BY_ENEMY");
			if (byEnemy <= 0 || enemy == null || !player.PlayerActor.Info.TraitInfo<PwAssaultBotModuleInfo>().Counters.TryGetValue(player.Faction.InternalName, out var table))
				return (0, 0);

			Info.CounterAttackPercents.TryGetValue(player.Faction.InternalName, out var attackPercents);
			var required = 0;
			var have = 0;
			foreach (var type in PwBotUtils.Owned(world, enemy).Where(a => a.IsInWorld).GroupBy(a => a.Info.Name))
			{
				if (!table.TryGetValue(type.Key, out var counters))
					continue;

				var count = type.Count();
				foreach (var (counter, percent) in counters)
				{
					var weight = attackPercents != null && attackPercents.TryGetValue(type.Key, out var overrides)
						&& overrides.TryGetValue(counter, out var attackPercent) ? attackPercent : percent;
					required += count * (weight + byEnemy) / 100;
					have += owned.Count(a => a.Info.Name == counter);
				}
			}

			return (required, have);
		}

		void EnsureRoster()
		{
			if (kept != null)
				return;

			techTree = player.PlayerActor.Trait<TechTree>();
			var slot = player.PlayerActor.Trait<PwMatchStatistics>().CampaignSlot;
			if (slot < 0)
				slot = AssetInstaller.Campaign.OwnerSlot(player.PlayerReference.Color.ToString());
			if (slot < 0)
				slot = world.Players.TakeWhile(p => p != player).Count(p => !p.NonCombatant) % PlayerSlots;

			turnOffset = slot * SlotTicks;
			var named = world.WorldActor.Trait<SpawnMapActors>().Actors;
			kept = Info.Kept.TryGetValue(Name, out var names)
				? names.Where(named.ContainsKey).Select(n => named[n]).ToHashSet() : [];
		}

		void IPostWorldLoaded.PostWorldLoaded(World w, WorldRenderer wr)
		{
			if (IsTraitDisabled || !player.PlayerActor.TraitsImplementing<ModularBot>().Any(b => b.IsEnabled))
				return;

			// 0x41e230 and 0x41d1c0 run on the opening turn. Recreate the flag from the starting
			// actors before save playback. Owner 8 includes units without meat, even outside sight.
			hasHuntingGround = PwBotUtils.Owned(world, player).Any(a => a.IsInWorld && PwBotUtils.IsDropOff(a.Info))
				&& world.Actors.Any(a => a.IsInWorld && !a.IsDead && a.Owner.InternalName == "Creeps"
					&& a.Info.HasTraitInfo<IPositionableInfo>() && !PwBotUtils.IsBuilding(a.Info));
			if (world.IsLoadingGameSave || Setting("PASSIVE") != 0)
				return;

			// Only the host selects the placed party. Shroud isn't ready yet, so choose
			// the visible herd when the recorded order resolves on all clients.
			EnsureRoster();
			var home = PwBotUtils.Owned(world, player).Where(a => a.IsInWorld && IsCampaignArmy(a.Info) && !kept.Contains(a));
			var party = SelectHunters(home);
			if (party.Count != 0)
			{
				pendingHunters.AddRange(party);
				world.IssueOrder(new Order("PwHuntStart", player.PlayerActor, false, party.ToArray()));
			}
		}

		// Aircraft keep FlyIdle at cruise altitude. Leave queued orders intact.
		static bool IsIdleForOrders(Actor unit) => unit.IsIdle || unit.CurrentActivity is FlyIdle { NextActivity: null };

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString != "PwHuntStart" || IsTraitDisabled || !player.IsBot || order.ExtraActors == null)
				return;

			var party = order.ExtraActors.Where(a => a != null && a.IsInWorld && !a.IsDead && a.Owner == player && IsIdleForOrders(a)
				&& a.TraitOrDefault<PwHunter>() is { IsTraitDisabled: false, Hunting: false }).Distinct().ToList();
			if (party.Count != 0)
				SendHunters(o => o.Subject.ResolveOrder(o), party, PwBotUtils.Owned(world, player).Where(a => a.IsInWorld).ToList());
		}

		void IBotTick.BotTick(IBot bot)
		{
			EnsureRoster();

			// An immediate save can overtake hunt orders still in the host's queue.
			// Wait for playback to apply recorded orders before retrying the remaining party.
			if (pendingHunters.Count != 0)
				pendingHunters.RemoveAll(a => LostMember(a) || !IsIdleForOrders(a)
					|| a.TraitOrDefault<PwHunter>() is not { IsTraitDisabled: false, Hunting: false });

			if (resumeHunters)
			{
				resumeHunters = false;
				if (pendingHunters.Count != 0)
					bot.QueueOrder(new Order("PwHuntStart", player.PlayerActor, false, pendingHunters.ToArray()));
			}

			// UNUSE_SCRIPT: the original runs no AI for the player; it keeps what the mission placed.
			// FUN_004192a0 runs all players at original tick 1, then slot (tick / 16) % 8 every 16 ticks.
			var first = world.WorldTick == PwTime.Ticks(1);
			if ((!first && world.WorldTick % (SlotTicks * PlayerSlots) != turnOffset) || Setting("PASSIVE") != 0)
				return;

			var owned = PwBotUtils.Owned(world, player).Where(a => a.IsInWorld).ToList();
			attacking.RemoveWhere(LostMember);
			squad?.RemoveAll(LostMember);
			if (squad is { Count: 0 })
				squad = null;

			var army = owned.Where(a => IsCampaignArmy(a.Info) && !kept.Contains(a)).ToList();
			var home = army.Where(a => !attacking.Contains(a) && (squad == null || !squad.Contains(a)) && !Defending(a)).ToList();

			var center = PwBotUtils.BaseCenter(owned) ?? home.FirstOrDefault()?.Location;
			var target = center.HasValue ? TargetActor(center.Value) : null;
			var enemy = target?.Owner;
			var wanted = Wanted(enemy);
			AddWorkers(owned, wanted);
			var cash = PwBotUtils.Cash(player);
			var reserved = new HashSet<Actor>();
			if (Research(bot, owned, wanted, reserved, ref cash))
			{
				if (player.Faction.InternalName == "tyrano" && wanted.TryGetValue("tyrano-mutant", out var mutants))
					wantsMorphosis |= mutants > owned.Count(a => a.Info.Name == "tyrano-mutant");
				Train(bot, owned, wanted, reserved, ref cash);
				Build(bot, owned, wanted, cash);
			}
			// PostWorldLoaded already dispatched the initial hunting party.
			var party = first ? null : SelectHunters(home);

			// Reloading compacts the set after casualties. Choose the same pathfinding leader either way.
			var idle = attacking.Where(IsIdleForOrders).OrderBy(a => a.ActorID).ToList();
			if (idle.Count > 0)
				AttackMove(bot, idle, Target(idle[0].Location));

			if (squad != null)
				Gather(bot);
			else if (home.Count > 0 && ShouldAttack(owned, army, enemy) && target != null)
				Launch(bot, center.Value, world.Map.CellContaining(target.CenterPosition), home);

			// A new recruit can join the attack on the same turn. Launch cannot see pending hunt orders.
			if (party is { Count: > 0 })
			{
				if (squad != null)
					party.RemoveAll(squad.Contains);
				if (party.Count != 0)
				{
					pendingHunters.AddRange(party);
					// Resolve recruitment and both route legs together, including during save playback.
					bot.QueueOrder(new Order("PwHuntStart", player.PlayerActor, false, party.ToArray()));
				}
			}

			RespondToAlarms(bot, home, party);
		}

		// Workers: NO_BUILDER_BERY percent of the bushes near the base (at most MaxWorkers), as wanted units.
		void AddWorkers(List<Actor> owned, Dictionary<string, int> wanted)
		{
			var share = Setting("NO_BUILDER_BERY");
			if (share <= 0)
				return;

			var worker = owned.FirstOrDefault(a => PwBotUtils.IsWorker(a.Info))?.Info.Name ?? Trainable(owned).FirstOrDefault(PwBotUtils.IsWorker)?.Name;
			if (worker == null)
				return;

			var bushes = PwBotUtils.CountWorkerBushes(world, owned, Info.BushRadius);
			wanted[worker] = System.Math.Max(wanted.GetValueOrDefault(worker), System.Math.Min(Info.MaxWorkers, bushes) * share / 100);
		}

		static IEnumerable<ActorInfo> Trainable(List<Actor> owned) =>
			owned.SelectMany(a => a.TraitsImplementing<ProductionQueue>()).Where(q => q.Enabled).SelectMany(q => q.BuildableItems());

		// FUN_00422540 scans persistent targets before production. A shortfall blocks this turn's production.
		bool Research(IBot bot, List<Actor> owned, Dictionary<string, int> wanted, HashSet<Actor> reserved, ref int cash)
		{
			var (worker, upgrade) = player.Faction.InternalName switch
			{
				"primitive" => ("primitive-buildman", "primitive-upgrade-gathering-amount-1"),
				"elf" => ("elf-wizard", "elf-upgrade-gathering-amount-1"),
				"tyrano" => ("tyrano-dinos", "tyrano-upgrade-gathering-amount-1"),
				"demon" => ("demon-insect", "demon-upgrade-gathering-amount-skill-1"),
				_ => (null, null)
			};

			if (worker == null)
				return true;

			var threshold = Setting("UPGRADE_BERY");
			if (threshold == -1)
				threshold = wanted.GetValueOrDefault(worker);

			wantsGathering |= (uint)threshold <= owned.Count(a => a.Info.Name == worker);
			var canProduce = !wantsGathering || TryResearch(bot, owned, wanted, upgrade, reserved, ref cash);
			// Type 43 sets target 24 during production (0x41eddc), visible on the next scan.
			if (wantsMorphosis)
				canProduce &= TryResearch(bot, owned, wanted, "tyrano-upgrade-mutant-morphosis-1", reserved, ref cash);

			return canProduce;
		}

		bool TryResearch(IBot bot, List<Actor> owned, Dictionary<string, int> wanted, string upgrade, HashSet<Actor> reserved, ref int cash)
		{
			if (player.PlayerActor.TraitOrDefault<PwUpgrades>() is not { } upgrades || upgrades.IsResearched(upgrade)
				|| !world.Map.Rules.Actors.TryGetValue(upgrade, out var info)
				|| info.TraitInfoOrDefault<BuildableInfo>()?.Prerequisites.Contains("~disabled") != false)
				return true;

			var queues = owned.Where(PwBotUtils.IsComplete).SelectMany(a => a.TraitsImplementing<ProductionQueue>())
				.Where(q => q.Enabled).ToList();
			if (queues.Any(q => q.AllQueued().Any(i => i.Item == upgrade)))
				return true;

			var producers = queues.Where(q => q.BuildableItems().Any(i => i.Name == upgrade)).ToList();
			if (producers.Count == 0)
			{
				// Needed follows the upgrade's producer and prerequisite chain.
				wanted[upgrade] = 1;
				return true;
			}

			var cost = PwBotUtils.Cost(info);
			if (cash < cost)
				return false;

			// Fresh actors enter the active list at its head (0x462009). Research takes the first idle match (0x4228be).
			var producer = producers.LastOrDefault(q => !q.AllQueued().Any());
			if (producer != null)
			{
				bot.QueueOrder(Order.StartProduction(producer.Actor, upgrade, 1));
				reserved.Add(producer.Actor);
				cash -= cost;
			}

			return true;
		}

		// One unit per check from an idle queue, the type furthest below its wanted count first (counting every unit
		// the player has of it, as the original).
		void Train(IBot bot, List<Actor> owned, Dictionary<string, int> wanted, HashSet<Actor> reserved, ref int cash)
		{
			var queues = owned.SelectMany(a => a.TraitsImplementing<ProductionQueue>().Where(q => q.Enabled && PwBotUtils.IsComplete(a)))
				.ToList();
			var queued = queues.SelectMany(q => q.AllQueued()).GroupBy(i => i.Item).ToDictionary(g => g.Key, g => g.Count());
			int Have(string type) => owned.Count(a => a.Info.Name == type) + queued.GetValueOrDefault(type);

			foreach (var (type, count) in wanted.Where(w => Have(w.Key) < w.Value).OrderBy(w => Have(w.Key) - w.Value))
			{
				foreach (var queue in queues)
				{
					var item = queue.BuildableItems().FirstOrDefault(i => i.Name == type);
					if (item == null || reserved.Contains(queue.Actor) || queue.AllQueued().Any() || !PwPopulation.HasRoomFor(player, item))
						continue;

					var cost = queue.GetProductionCost(item);
					if (cash < cost)
						return;

					bot.QueueOrder(Order.StartProduction(queue.Actor, type, 1));
					// Build runs before the order resolves. Reserve only what BeginProduction charges on entry.
					if (queue.Info.PayUpFront || (queue.Info is PwProductionQueueInfo pw &&
						(item.HasTraitInfo<BuilderInfo>() || item.HasTraitInfo<PwUpgradeInfo>() || pw.PrepaidUnits.Contains(type))))
						cash -= cost;

					return;
				}
			}
		}

		// One building at a time: a site left unfinished first, then a house when the population needs one, then the
		// building that trains a wanted unit it can't train (or that building's missing prerequisite).
		void Build(IBot bot, List<Actor> owned, Dictionary<string, int> wanted, int cash)
		{
			var workers = owned.Where(a => a.Info.HasTraitInfo<BuilderInfo>() && !IsConstructing(a)).ToList();
			if (workers.Count == 0)
				return;

			var sites = owned.Where(a => !PwBotUtils.IsComplete(a)).ToList();
			var abandoned = sites.FirstOrDefault(s => workers.Any(w => w.Trait<Builder>().CanResume(w, s)));
			if (abandoned != null)
			{
				var worker = workers.Where(w => w.Trait<Builder>().CanResume(w, abandoned)).MinBy(w => (w.Location - abandoned.Location).LengthSquared);
				bot.QueueOrder(new Order(Builder.ResumeOrderID, worker, OpenRA.Traits.Target.FromActor(abandoned), false));
				return;
			}

			if (sites.Count > 0)
				return;

			var buildable = workers.SelectMany(w => w.Trait<Builder>().Info.Types).Distinct().ToList();
			foreach (var type in Needed(owned, wanted, buildable))
			{
				var info = world.Map.Rules.Actors[type];
				if (cash < PwBotUtils.Cost(info))
					return;

				var center = PwBotUtils.BaseCenter(owned) ?? workers[0].Location;
				var worker = workers.Where(w => w.Trait<Builder>().CanBuild(type))
					.OrderBy(w => w.IsIdle ? 0 : 1).ThenBy(w => (w.Location - center).LengthSquared).First();
				var site = FindSite(worker, info, center);
				if (site == null)
					continue;

				Note("{0}: campaign builds {1} at {2}.", player, type, site.Value);
				bot.QueueOrder(new Order(Builder.OrderID, worker, OpenRA.Traits.Target.FromCell(world, site.Value), false) { TargetString = type });
				return;
			}
		}

		IEnumerable<string> Needed(List<Actor> owned, Dictionary<string, int> wanted, List<string> buildable)
		{
			var rules = world.Map.Rules.Actors;
			bool Has(string type) => owned.Any(a => a.Info.Name == type);
			bool Allowed(string type) => buildable.Contains(type) && rules.TryGetValue(type, out var i)
				&& i.TraitInfoOrDefault<BuildableInfo>()?.Prerequisites.Contains("~disabled") != true;

			// Houses: NO_SUPPLY_BY_UNIT percent of the population used, up to 160 (Pw.exe FUN_0041e670).
			var supply = System.Math.Min(160, PwPopulation.Used(player) * Setting("NO_SUPPLY_BY_UNIT") / 100);
			if (PwPopulation.Capacity(player) < supply)
			{
				var house = buildable.FirstOrDefault(t => Allowed(t) && PwBotUtils.IsHouse(rules[t]));
				if (house != null && Ready(house))
					yield return house;
			}

			var trainable = Trainable(owned).Select(i => i.Name).ToHashSet();
			foreach (var (unit, count) in wanted)
			{
				if (trainable.Contains(unit) || owned.Count(a => a.Info.Name == unit) >= count || !rules.TryGetValue(unit, out var info))
					continue;

				var buildableInfo = info.TraitInfoOrDefault<BuildableInfo>();
				if (buildableInfo == null || buildableInfo.Prerequisites.Contains("~disabled"))
					continue;

				// Its trainer, or the unit's own prerequisite buildings, then whatever those need first.
				var producers = buildable.Where(t => rules[t].TraitInfos<ProductionQueueInfo>().Any(q => buildableInfo.Queue.Contains(q.Type)));
				var producer = producers.FirstOrDefault(Has) ?? producers.FirstOrDefault(Allowed);
				var chain = new List<string>();
				if (producer != null && !Has(producer))
					chain.Add(producer);

				chain.AddRange(buildableInfo.Prerequisites.Where(p => rules.ContainsKey(p) && !Has(p) && Allowed(p)));
				foreach (var type in chain)
				{
					var first = FirstMissing(type, owned, buildable, 0);
					if (first != null)
						yield return first;
				}
			}
		}

		// The type itself when its prerequisites are met, else the first missing one it can build (depth-first).
		string FirstMissing(string type, List<Actor> owned, List<string> buildable, int depth)
		{
			if (Ready(type))
				return type;

			var rules = world.Map.Rules.Actors;
			if (depth > 8 || !rules.TryGetValue(type, out var info))
				return null;

			foreach (var p in info.TraitInfoOrDefault<BuildableInfo>()?.Prerequisites ?? [])
			{
				if (!rules.ContainsKey(p) || owned.Any(a => a.Info.Name == p && PwBotUtils.IsComplete(a)) || !buildable.Contains(p))
					continue;

				var first = FirstMissing(p, owned, buildable, depth + 1);
				if (first != null)
					return first;
			}

			return null;
		}

		bool Ready(string type)
		{
			var prerequisites = world.Map.Rules.Actors[type].TraitInfoOrDefault<BuildableInfo>()?.Prerequisites ?? [];
			return prerequisites.Length == 0 || techTree.HasPrerequisites(prerequisites);
		}

		static bool IsConstructing(Actor worker)
		{
			for (var activity = worker.CurrentActivity; activity != null; activity = activity.NextActivity)
				if (activity is ConstructBuilding)
					return true;

			return false;
		}

		CPos? FindSite(Actor worker, ActorInfo info, CPos center)
		{
			var buildingInfo = info.TraitInfo<BuildingInfo>();
			var valid = world.Map.FindTilesInAnnulus(center, Info.MinBaseRadius, Info.MaxBaseRadius)
				.Where(c => Builder.CanPlace(world, worker, info, buildingInfo, c) && Clear(buildingInfo, c)).Take(8).ToList();
			if (valid.Count == 0)
				return null;

			// Restore skips earlier bot decisions, so the local random stream may be at a different draw.
			var seed = world.LobbyInfo.GlobalSettings.RandomSeed ^ (int)worker.ActorID ^ world.WorldTick;
			return valid.Random(new MersenneTwister(seed));
		}

		// No other building or berry bush within Spacing cells of the footprint.
		bool Clear(BuildingInfo info, CPos topLeft)
		{
			var s = Info.Spacing;
			foreach (var c in info.Tiles(topLeft))
				for (var dx = -s; dx <= s; dx++)
					for (var dy = -s; dy <= s; dy++)
					{
						var n = c + new CVec(dx, dy);
						if (world.Map.Contains(n) && world.ActorMap.GetActorsAt(n).Any(a => a.TraitOrDefault<Building>() != null
							&& (a.Info.HasTraitInfo<HealthInfo>() || a.Info.HasTraitInfo<BerryBushInfo>())))
							return false;
					}

			return true;
		}

		bool LostMember(Actor a) => a.IsDead || !a.IsInWorld || a.Owner != player;

		// FUN_00421d60 and FUN_00421f30 compare the strength of team 5 to teams 3 and 4
		// when assigning each new member. Keep existing assignments across AI turns.
		List<Actor> SelectHunters(IEnumerable<Actor> home)
		{
			var threshold = hasHuntingGround ? Setting("HUNT") : 0;
			assigned.RemoveWhere(LostMember);
			var party = new List<Actor>();
			var recruits = new List<Actor>();
			var huntingStrength = 0;
			var homeStrength = 0;
			foreach (var unit in home)
			{
				if (unit.TraitOrDefault<PwHunter>() is { Hunting: true })
					huntingStrength += Strength(unit);
				// Reconsider new aircraft after their automatic takeoff.
				else if (unit.CurrentActivity is not (TakeOff or { NextActivity: TakeOff }) && assigned.Add(unit))
					recruits.Add(unit);
				else
					homeStrength += Strength(unit);
			}

			foreach (var unit in recruits)
			{
				var strength = Strength(unit);
				if (IsIdleForOrders(unit) && PwBotUtils.CanRecruitHunter(unit.Info)
					&& unit.TraitOrDefault<PwHunter>() is { IsTraitDisabled: false }
					&& huntingStrength * 100 / (homeStrength + 1) < threshold)
				{
					party.Add(unit);
					huntingStrength += strength;
				}
				else
					homeStrength += strength;
			}

			return party;
		}

		void SendHunters(Action<Order> issue, List<Actor> party, List<Actor> owned)
		{
			// Use the placement point, as for a worker's approach to the drop-off.
			var dropOff = owned.FirstOrDefault(a => PwBotUtils.IsDropOff(a.Info)) ?? owned.FirstOrDefault(a => PwBotUtils.IsBuilding(a.Info));
			var anchor = dropOff == null ? default : world.Map.CenterOfCell(dropOff.Location) - new WVec(512, 512, 0);
			var prey = dropOff == null ? null : world.Actors.Where(a => PwHunter.IsPrey(party[0], a) && a.CanBeViewedByPlayer(player))
				.MinByOrDefault(a => PwHunter.OriginalDistance(a.CenterPosition - anchor));

			foreach (var unit in party)
			{
				if (prey == null || unit.TraitOrDefault<Mobile>() is not Mobile mobile)
				{
					issue(PwHunter.Toggle(unit, true));
					if (prey != null)
						issue(new Order("AttackMove", unit, OpenRA.Traits.Target.FromCell(world, prey.Location), false));
					continue;
				}

				if (Reachable(unit, mobile, prey.Location) is not CPos goal)
				{
					issue(PwHunter.Toggle(unit, true));
					continue;
				}

				issue(PwHunter.Dispatch(unit));
				// Cross unexplored ground diagonally first. Keep AttackMove on both
				// legs so the hunting order doesn't interrupt a fight near home.
				var destination = goal == prey.Location ? prey.CenterPosition : world.Map.CenterOfCell(goal);
				var delta = destination - unit.CenterPosition;
				var length = Math.Min(Math.Abs(delta.X), Math.Abs(delta.Y));
				var via = world.Map.CellContaining(unit.CenterPosition + new WVec(Math.Sign(delta.X) * length, Math.Sign(delta.Y) * length, 0));
				var cross = via != unit.Location && via != goal && world.Map.Contains(via) && !player.Shroud.IsExplored(via)
					&& Reachable(unit, mobile, via) == via;
				if (cross)
					issue(new Order("AttackMove", unit, OpenRA.Traits.Target.FromCell(world, via), false));

				issue(new Order("AttackMove", unit, OpenRA.Traits.Target.FromCell(world, goal), cross));
			}
		}

		// FUN_0041c7e0 includes these unarmed casters in the campaign army.
		static bool IsCampaignArmy(ActorInfo info) =>
			PwBotUtils.IsArmy(info) || info.Name is "elf-manaspread" or "demon-warlock";

		// Pw.exe FUN_0041c470: the interval, the counter (or a full population), the strength share of the enemy's army,
		// the counters of its units, then the strength share of its base's defenders.
		bool ShouldAttack(List<Actor> owned, List<Actor> army, Player enemy)
		{
			var interval = Setting("ATTACK_INTERVAL");
			if (interval > 0 && (world.WorldTick - lastInterval) / IntervalStep > interval)
			{
				lastInterval = world.WorldTick;
				return true;
			}

			var population = PwPopulation.Used(player);
			var counter = Setting("ATTACK_COUNTER");
			if (counter > 0 && (army.Count >= counter || population > Info.FullPopulation))
				return true;

			var strength = army.Sum(Strength);
			if (enemy == null)
				return false;

			var enemyArmy = PwBotUtils.Owned(world, enemy).Where(a => a.IsInWorld && IsCampaignArmy(a.Info)).ToList();
			var winable = Setting("ATTACK_WINABLE");
			if (winable > 0 && (strength * 100 / (enemyArmy.Sum(Strength) + 1) >= winable || population > Info.FullPopulation))
				return true;

			// UNIT_BY_ENEMY: it has, of the counters, at least what the enemy's units call for, and more than 3 (a counter
			// counts once for each enemy type it answers, as in the original).
			var byEnemy = Setting("UNIT_BY_ENEMY");
			if (byEnemy > 0)
			{
				var (required, have) = CounterAttackTotals(enemy, owned);
				if (have > 3 && have >= required)
					return true;
			}

			var back = Setting("ATTACK_BACK");
			var enemyBase = PwBotUtils.BaseCenter(PwBotUtils.Owned(world, enemy));
			if (back <= 0 || enemyBase == null)
				return false;

			var radius = Info.DefendersRadius * Info.DefendersRadius;
			var defenders = enemyArmy.Where(a => (a.Location - enemyBase.Value).LengthSquared <= radius).Sum(Strength);
			return strength * 100 / (defenders + 1) >= back;
		}

		// HP, attack and armour, as the original sums them (FUN_0041c7e0: actor words +0x18, +0x1c and +0x20).
		internal static int Strength(Actor a)
		{
			var hp = a.TraitOrDefault<IHealth>()?.HP ?? 0;
			var attack = a.TraitsImplementing<Armament>()
				.Select(w => w.Weapon.Warheads.OfType<SubtractArmorDamageWarhead>().Sum(d => d.Damage))
				.DefaultIfEmpty(0).Max();
			var armour = a.TraitsImplementing<PwArmor>().Sum(x => x.Value);
			var bonuses = a.TraitsImplementing<IPwStatBonus>().Sum(b => b.AttackBonus + b.ArmorBonus);
			return hp + attack + armour + bonuses;
		}

		// An attack: the larger of ATTACK_UNIT units and ATTACK_UNIT_PS percent of those at home, sent to gather
		// ATTACK_MOVE percent of the way to the enemy.
		void Launch(IBot bot, CPos center, CPos target, List<Actor> home)
		{
			var units = Setting("ATTACK_UNIT");
			var share = home.Count * Setting("ATTACK_UNIT_PS") / 100;
			var size = units < 0 ? home.Count : System.Math.Max(units, share);
			if (size <= 0)
				return;

			// FUN_00421b00 scans the active list. Owned preserves World.Actors order.
			squad = home.Take(size).ToList();
			targetCell = target;
			gatherAt = GatheringPoint(center, targetCell, Math.Clamp(Setting("ATTACK_MOVE"), 0, 100));

			gatherUntil = world.WorldTick + Info.GatherTicks;
			attacks++;

			// ADD_ settings grow at each attack once the later settings apply.
			if (InLaterPhase && Info.Later.TryGetValue(Name, out var later))
				foreach (var (key, value) in later.Where(l => l.Key.StartsWith("ADD_", System.StringComparison.Ordinal)
					&& !l.Key.EndsWith("_MAX", System.StringComparison.Ordinal)))
					added[key[4..]] = added.GetValueOrDefault(key[4..]) + value;

			Note("{0}: campaign attack {1} at original tick {2} with {3} units ({4}), gathering at {5}.", player, attacks,
				world.WorldTick / PwTime.TicksPerOriginal, squad.Count,
				string.Join(", ", squad.GroupBy(a => a.Info.Name).Select(g => $"{g.Key} {g.Count()}")), gatherAt);
			foreach (var unit in squad)
			{
				if (unit.TraitOrDefault<PwHunter>()?.Hunting == true)
					bot.QueueOrder(PwHunter.Toggle(unit, false));

				bot.QueueOrder(new Order("AttackMove", unit, OpenRA.Traits.Target.FromCell(world, gatherAt), false));
			}
		}

		// FUN_0041cde0 measures ATTACK_MOVE along the route. OpenRA returns the target first.
		CPos GatheringPoint(CPos center, CPos target, int percent)
		{
			var walker = squad.FirstOrDefault(a => a.TraitOrDefault<Mobile>() != null);
			if (walker == null)
				return new CPos(center.X + (target.X - center.X) * percent / 100, center.Y + (target.Y - center.Y) * percent / 100);

			var mobile = walker.Trait<Mobile>();
			if (Reachable(walker, mobile, target) is not CPos goal)
				return walker.Location;

			var start = Reachable(walker, mobile, center) ?? walker.Location;
			return PwGatheringPoint.OnRoute(walker, mobile, start, goal, percent) ?? goal;
		}

		// 0x421561 counts ready members within the inclusive pixel radius. 0x420eab needs the full squad.
		void Gather(IBot bot)
		{
			var idle = squad.Where(IsIdleForOrders).ToList();
			if (world.WorldTick < gatherUntil)
			{
				var radius = 32 * (squad.Count / 2 + 8);
				var point = world.Map.CenterOfCell(gatherAt);
				var distant = idle.Where(a => PwHunter.OriginalDistance(a.CenterPosition - point) > radius).ToList();
				if (distant.Count > 0)
					AttackMove(bot, distant, gatherAt);

				if (idle.Count - distant.Count < squad.Count)
					return;
			}

			Note("{0}: campaign attack {1} leaves its gathering point at original tick {2} with {3} units.", player, attacks,
				world.WorldTick / PwTime.TicksPerOriginal, squad.Count);
			attacking.UnionWith(squad);
			AttackMove(bot, idle, Target(gatherAt) ?? targetCell);
			squad = null;
		}

		static int TargetBias(Actor actor) =>
			PwBotUtils.IsDropOff(actor.Info) ? 0 : PwBotUtils.IsBuilding(actor.Info) ? 100000 : 200000;

		// 0x41cdf8: keep the opponent and take its first main building, other building or unit.
		// 0x41ca80 uses distance to select a new owner only when the previous one has no target.
		Actor TargetActor(CPos from)
		{
			var enemies = world.Actors.Where(a => !a.IsDead && a.IsInWorld && !a.Owner.NonCombatant
				&& player.RelationshipWith(a.Owner) == PlayerRelationship.Enemy && a.Info.HasTraitInfo<HealthInfo>());
			if (opponent != null && enemies.Where(a => a.Owner == opponent).MinByOrDefault(TargetBias) is Actor retained)
				return retained;

			var origin = world.Map.CenterOfCell(from);
			opponent = enemies.MinByOrDefault(a => TargetBias(a) + PwHunter.OriginalDistance(a.CenterPosition - origin))?.Owner;
			return opponent == null ? null : enemies.Where(a => a.Owner == opponent).MinByOrDefault(TargetBias);
		}

		CPos? Target(CPos from) => TargetActor(from) is Actor target ? world.Map.CellContaining(target.CenterPosition) : null;

		CPos? Reachable(Actor unit, Mobile mobile, CPos near) =>
			PwGatheringPoint.Reachable(unit, mobile, near, Info.ReachRadius);

		// Each ground unit goes to the reachable cell nearest the target (worked out once per locomotor); a unit with
		// none in reach gets no order. Flyers go to the target itself.
		void AttackMove(IBot bot, List<Actor> group, CPos? cell)
		{
			if (cell == null)
				return;

			var byLocomotor = new Dictionary<Locomotor, CPos?>();
			foreach (var unit in group)
			{
				var to = cell;
				if (unit.TraitOrDefault<Mobile>() is Mobile mobile)
				{
					if (!byLocomotor.TryGetValue(mobile.Locomotor, out to))
						byLocomotor[mobile.Locomotor] = to = Reachable(unit, mobile, cell.Value);

					if (to == null)
						continue;
				}

				bot.QueueOrder(new Order("AttackMove", unit, OpenRA.Traits.Target.FromCell(world, to.Value), false));
			}
		}
	}
}
