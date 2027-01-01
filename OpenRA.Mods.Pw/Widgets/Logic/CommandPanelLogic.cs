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
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// The command panel's slot buttons (SLOT_0, SLOT_1, …, each with an ICON sprite and a PROGRESS label), in two groups:
	// - Orders (SLOT_0-5), for selected units that move, each command always in the same place: Attack (attack-move, then
	//   a click on the map), Hunt (a toggle, PwHunter), Patrol (then a click: back and forth, PwPatrol); Hold (stop and
	//   fight only within range until the next order, PwHold), Guard (stop with pursuit enabled, PwGuard),
	//   and Share meat when two or more meat eaters have some. A command none of the selected
	//   units can use is greyed out; the group is hidden when nothing selected moves.
	// - The action grid (SLOT_6 on), shared with the Orders: a worker's build list (Builder; a click enters placement
	//   mode), what one producing building trains (click queues one, right click or Shift+click cancels one), the Chief's
	//   Fall out with his mana and a Demon's spells, Unload for transports (then a click on the ground, PwUnloadAt), and
	//   the Tyrano commands: a merge per recipe the selection makes up (PwMerge), Split (PwMerged) and Disguise
	//   (PwDisguise).
	// Icons are the original's (Action.trt, portraits); every slot has a tooltip (name and cost; time, what is missing,
	// how to use it). InterfaceBarLogic places both groups in the same grid; SelectionPanelLogic shows what is
	// selected.
	public class CommandPanelLogic : ChromeLogic
	{
		public const int OrderSlots = 6;
		internal const int SlotColumns = 8, SlotRows = 2;
		const int TotalSlots = OrderSlots + SlotColumns * SlotRows;
		const int FirstAbilitySlot = OrderSlots + 5;
		const int BaseBuildingsSlot = OrderSlots + 8, WarBuildingsSlot = OrderSlots + 9, TechBuildingsSlot = OrderSlots + 10;
		const int AttackSlot = 0, HuntSlot = 1, PatrolSlot = 2, HoldSlot = 3, GuardSlot = 4, ShareMeatSlot = 5;

		readonly World world;
		readonly ModData modData;
		readonly SlotButtonWidget[] slots;
		readonly Func<bool> firstAbilitySlotIsVisible;
		readonly HotkeyReference baseBuildingsKey, warBuildingsKey, techBuildingsKey;
		readonly HotkeyReference rallyKey, escapeKey;
		Actor paletteBuilder;
		int? openBuildingGroup;
		int? trainingSelection;
		object actionCancelTarget;
		(Actor Tower, int Selection) defenseAttack;
		(SlotButtonWidget Slot, ProductionItem Active, ProductionItem Target, int Position, int Selection) queueCancel;

		// Keep the logical hotkey order. The stock first row puts Guard before Hold.
		internal static int GridCell(int slot) => slot switch
		{
			HoldSlot => 4,
			GuardSlot => 3,
			< OrderSlots => slot,
			_ => slot - OrderSlots
		};

		// Guard uses the original G and retains the engine's D as a second binding.
		readonly HotkeyReference attackMoveKey;
		readonly HotkeyReference patrolKey;
		readonly HotkeyReference huntKey;
		readonly HotkeyReference holdKey;
		readonly HotkeyReference guardKey;
		readonly HotkeyReference guardAlternateKey;
		readonly Hotkey defaultGuardAlternate;
		static readonly HotkeyReference NoKey = new();

		[ObjectCreator.UseCtor]
		public CommandPanelLogic(Widget widget, World world, ModData modData)
		{
			this.world = world;
			this.modData = modData;
			baseBuildingsKey = modData.Hotkeys["PwBaseBuildings"];
			warBuildingsKey = modData.Hotkeys["PwWarBuildings"];
			techBuildingsKey = modData.Hotkeys["PwTechBuildings"];
			attackMoveKey = modData.Hotkeys["AttackMove"];
			patrolKey = modData.Hotkeys["Patrol"];
			huntKey = modData.Hotkeys["Hunt"];
			holdKey = modData.Hotkeys["Hold"];
			guardKey = modData.Hotkeys["Guard"];
			guardAlternateKey = modData.Hotkeys["GuardAlternate"];
			defaultGuardAlternate = modData.Hotkeys.Definitions.Single(d => d.Name == "GuardAlternate").Default;
			rallyKey = modData.Hotkeys["R"];
			escapeKey = modData.Hotkeys["escape"];
			var template = widget.Get<SlotButtonWidget>("SLOT_0");
			slots = new SlotButtonWidget[TotalSlots];
			slots[0] = template;
			for (var i = 1; i < slots.Length; i++)
			{
				var slot = template.Clone();
				slot.Id = $"SLOT_{i}";
				slot.IsVisible = () => slot.Visible;
				widget.AddChild(slot);
				slots[i] = slot;
			}

			firstAbilitySlotIsVisible = slots[FirstAbilitySlot].IsVisible;
			foreach (var slot in slots)
			{
				var s = slot;
				s.Visible = false;
				s.Get("DIM").IsVisible = () => s.IsDisabled();
				s.Get("OUTLINE").IsVisible = () => s.IsHighlighted();
			}
		}

		static Actor[] Selected(World world) =>
			world.Selection.Actors.Where(a => a.IsInWorld && !a.IsDead && a.Owner == world.LocalPlayer).ToArray();

		// Whether the Orders group shows: something selected moves. Without it the actions take its place (InterfaceBarLogic).
		public static bool HasOrders(World world) => Selected(world).Any(a => a.Info.HasTraitInfo<IMoveInfo>());

		public override void Tick()
		{
			var previousTarget = actionCancelTarget;
			var previousAttack = defenseAttack;
			defenseAttack = default;
			actionCancelTarget = null;
			var previous = queueCancel;
			queueCancel = default;
			BindSlots();

			// Do not transfer a held action to another command or target when the shared slot changes.
			var action = slots[OrderSlots];
			if ((previousTarget != actionCancelTarget || previousAttack != defenseAttack) && action.HasMouseFocus)
				action.CancelMousePress();

			// A held press and a cached tooltip belong to the same queue snapshot.
			if (previous != queueCancel)
			{
				if (previous.Slot?.HasMouseFocus == true)
					previous.Slot.CancelMousePress();
				if (queueCancel.Slot?.HasMouseFocus == true)
					queueCancel.Slot.CancelMousePress();

				if (Ui.MouseOverWidget is SlotButtonWidget hovered && (hovered == previous.Slot || hovered == queueCancel.Slot))
				{
					if (hovered.IsVisible())
						hovered.MouseEntered();
					else
						hovered.MouseExited();
				}
			}
		}

		bool HasInputModeCancel() => world.OrderGenerator is PwAttackMoveOrderGenerator or PatrolOrderGenerator or BuildAtCellOrderGenerator
				or AbilityOrderGenerator { IsRally: true };

		void BindSlots()
		{
			var selected = world.Selection.Actors.Where(CanCommand).ToArray();
			var builder = selected.FirstOrDefault(a => a.TraitOrDefault<Builder>() != null);
			var producer = selected.Length == 1 ? selected[0] : null;
			var construction = producer?.TraitOrDefault<UnderConstruction>();
			var finished = construction?.IsComplete ?? true;
			var queue = finished ? producer?.TraitsImplementing<ProductionQueue>().FirstOrDefault(q => q.Enabled) : null;

			if (builder != paletteBuilder)
			{
				paletteBuilder = builder;
				openBuildingGroup = null;
			}

			slots[FirstAbilitySlot].IsVisible = firstAbilitySlotIsVisible;
			// Do not transfer a held production action to a new selection, even after a round trip.
			var discardPress = trainingSelection is int previous && (previous != world.Selection.Hash || queue == null || HasInputModeCancel());
			trainingSelection = null;

			// Clear the previous selection's mouse actions and contextual keys.
			foreach (var slot in slots)
			{
				if (discardPress && slot.HasMouseFocus)
					slot.CancelMousePress();

				slot.Visible = false;
				slot.OnRightClick = null;
				slot.Key = NoKey;
				slot.AlternateKey = null;
			}

			if (HasInputModeCancel())
			{
				openBuildingGroup = null;
				var mode = world.OrderGenerator;
				actionCancelTarget = mode;
				ShowCancel(slots[OrderSlots], () => world.OrderGenerator == mode, world.CancelInputMode);
				slots[OrderSlots].Key = escapeKey;
				return;
			}

			if (producer?.CurrentActivity is ConstructBuilding { IsLightningActive: true } channel &&
				channel.Site is { IsInWorld: true, IsDead: false } site && site.Owner == world.LocalPlayer &&
				site.TraitOrDefault<UnderConstruction>() is { IsComplete: false } active && active.Builder == producer)
			{
				openBuildingGroup = null;
				actionCancelTarget = site;
				ShowCancel(slots[OrderSlots], () => active.CanCancel(site) && world.Selection.Contains(producer) && !HasInputModeCancel(),
					() => world.IssueOrder(new Order(UnderConstruction.CancelOrderID, site, false)));
				slots[OrderSlots].Key = escapeKey;
				return;
			}

			// The healer keeps its passive command beside the portrait. Reserve
			// grid space for learned spells only after their research completes.
			if (producer != null && producer.TraitsImplementing<PwSpell>().Any(s => s.Info.AutoHeal))
			{
				ShowPatrol(slots[0], selected);
				ShowGuard(slots[1], selected);
				ShowHold(slots[2], selected);
				var next = 3;
				foreach (var spell in producer.TraitsImplementing<PwSpell>())
					if (!spell.Info.AutoHeal && spell.IsUnlocked(producer) && next < OrderSlots)
						ShowSpell(slots[next++], producer, spell);

				return;
			}

			ShowOrders(selected);

			if (producer != null && selected.All(a => !a.Info.HasTraitInfo<IMoveInfo>())
				&& producer.TraitOrDefault<PwDefenseAttack>() is { } defense && defense.CanAim(producer))
			{
				ShowDefenseAttack(slots[OrderSlots], producer, defense);
				if (finished && producer.TraitOrDefault<PwHold>() != null)
					ShowGuard(slots[OrderSlots + 1], [producer]);
			}

			if (!finished)
			{
				actionCancelTarget = producer;
				ShowCancel(slots[OrderSlots], () => construction.CanCancel(producer) && world.Selection.Contains(producer) && !HasInputModeCancel(),
					() => world.IssueOrder(new Order(UnderConstruction.CancelOrderID, producer, false)));
				slots[OrderSlots].Key = escapeKey;
				return;
			}

			if (builder != null)
				ShowBuildList(builder);
			else if (queue != null)
				ShowTraining(producer, queue);
			else if (producer != null)
			{
				// Its ability (the Chief's Fall out): the button shows the mana, usable once researched and paid for.
				var fallOut = producer.TraitOrDefault<PwFallOut>();
				if (fallOut != null)
					ShowAbility(slots[FirstAbilitySlot], producer, fallOut);

				// A Demon's spells: each with its kill point cost, usable from its level on.
				foreach (var spell in producer.TraitsImplementing<PwSpell>())
					if (FreeAction() is { } spellSlot)
						ShowSpell(spellSlot, producer, spell);
			}

			// Unload at a place: the selected transports.
			var transports = selected.Where(a => a.TraitOrDefault<PwUnloadAt>() != null).ToArray();
			if (transports.Length > 0 && queue == null && FreeAction() is { } unloadSlot)
				ShowUnload(unloadSlot, transports);

			if (builder != null)
				return;

			// Tyrano: each merge the selected units make up and splitting merged ones.
			var undisguised = selected.Where(a => a.TraitOrDefault<PwDisguise>()?.Disguised != true).ToArray();
			foreach (var into in undisguised.Select(a => a.Info.TraitInfoOrDefault<PwMergeInfo>()?.Into).Where(i => i != null).Distinct())
			{
				var recipe = world.Map.Rules.Actors[into].TraitInfo<PwMergedInfo>();
				var parts = PwMerge.Pick(undisguised, into, recipe);
				if (parts != null && FreeAction() is { } mergeSlot)
					ShowMerge(mergeSlot, into, recipe, parts);
			}

			var merged = selected.Where(a => a.TraitOrDefault<PwMerged>()?.Parts.Count > 0).ToArray();
			if (merged.Length > 0 && FreeAction() is { } splitSlot)
				ShowSplit(splitSlot, merged);

			var disguisers = selected.Where(a => a.TraitOrDefault<PwDisguise>() != null).ToArray();
			if (disguisers.Length > 0 && FreeAction() is { } disguiseSlot)
				ShowDisguise(disguiseSlot, disguisers);
		}

		// Mobile units reserve the first five cells and share the sixth with Share meat.
		IEnumerable<SlotButtonWidget> FreeActions() =>
			slots.Skip(FirstAbilitySlot + (slots[ShareMeatSlot].Visible ? 1 : 0)).Where(s => !s.Visible);

		SlotButtonWidget FreeAction() => FreeActions().FirstOrDefault();

		// The Orders group, for the selected units that move: each command in its own place, greyed out when none of them
		// can use it; Share meat only when it can be done. Hidden when nothing selected moves.
		void ShowOrders(Actor[] selected)
		{
			if (openBuildingGroup != null)
				return;

			var movers = selected.Where(a => a.Info.HasTraitInfo<IMoveInfo>()).ToArray();
			if (movers.Length == 0)
				return;

			var attackers = movers.Where(a => a.Info.HasTraitInfo<AttackBaseInfo>()).ToArray();
			if (attackers.Length > 0)
				ShowAttack(slots[AttackSlot], attackers);
			else
				ShowUnavailable(slots[AttackSlot], "command-attack", "label-attack");

			var hunters = movers.Where(a => a.TraitOrDefault<PwHunter>() is PwHunter h && !h.IsTraitDisabled).ToArray();
			if (hunters.Length > 0)
				ShowHunt(slots[HuntSlot], hunters);
			else
				ShowUnavailable(slots[HuntSlot], "command-hunt", "label-hunt-off");

			var patrollers = attackers.Where(a => a.TraitOrDefault<PwPatrol>() != null).ToArray();
			if (patrollers.Length > 0)
				ShowPatrol(slots[PatrolSlot], patrollers);
			else
				ShowUnavailable(slots[PatrolSlot], "command-patrol", "label-patrol");

			var holders = movers.Where(a => a.TraitOrDefault<PwHold>() != null).ToArray();
			if (holders.Length > 0)
				ShowHold(slots[HoldSlot], holders);
			else
				ShowUnavailable(slots[HoldSlot], "command-hold", "label-hold");

			var guards = holders.Where(a => a.Info.HasTraitInfo<GuardInfo>()).ToArray();
			if (guards.Length > 0)
				ShowGuard(slots[GuardSlot], guards);
			else
				ShowUnavailable(slots[GuardSlot], "command-guard", "label-guard");

			// Share meat: two or more meat eaters, one of them carrying some.
			var eaters = movers.Where(a => a.TraitOrDefault<PwMeatEater>() != null).ToArray();
			if (eaters.Length > 1 && eaters.Any(e => e.Trait<PwMeatEater>().Meat > 0))
				ShowShareMeat(slots[ShareMeatSlot], eaters);
		}

		// A command none of the selected units can use: its icon, greyed out, with its name as the tooltip.
		void ShowUnavailable(ButtonWidget slot, string image, string label)
		{
			var icon = CommandIcon(image);
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsDisabled = () => true;
			slot.IsHighlighted = () => false;
			slot.GetTooltipText = () => FluentProvider.GetMessage(label);
			slot.GetTooltipDesc = () => FluentProvider.GetMessage("tooltip-command-unavailable");
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () => { };
		}

		// Stop and stay, fighting only within range, until another order (PwHold). Lit while every one of them holds.
		void ShowHold(ButtonWidget slot, Actor[] holders)
		{
			var icon = CommandIcon("command-hold");
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsDisabled = () => false;
			slot.IsHighlighted = () => holders.Any(CanCommand) && holders.All(h => !CanCommand(h) || PwHold.IsHolding(h));
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage("label-hold"), holdKey);
			slot.GetTooltipDesc = () => FluentProvider.GetMessage("tooltip-hold");
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () => IssuePositionOrder(holders, PwHold.OrderID);
			slot.Key = holdKey;
		}

		// Guard takes effect here, even when another command is waiting for a map click.
		void ShowGuard(SlotButtonWidget slot, Actor[] guards)
		{
			var icon = CommandIcon("command-guard");
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsDisabled = () => false;
			slot.IsHighlighted = () => guards.Any(CanCommand) && guards.All(g => !CanCommand(g) || g.Trait<PwHold>().Guarding);
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage("label-guard"), guardKey);
			slot.GetTooltipDesc = () => FluentProvider.GetMessage("tooltip-guard");
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () => IssuePositionOrder(guards, PwHold.GuardOrderID);
			slot.Key = guardKey;
			slot.AlternateKey = guardAlternateKey;
		}

		void IssuePositionOrder(Actor[] actors, string order)
		{
			var live = actors.Where(CanCommand).ToArray();
			if (live.Length == 0)
				return;

			if (world.OrderGenerator is not PwUnitOrderGenerator)
				world.CancelInputMode();

			foreach (var actor in live)
				world.IssueOrder(new Order(order, actor, false));
		}

		bool CanCommand(Actor actor) => actor.IsInWorld && !actor.IsDead && actor.Owner == world.LocalPlayer;

		// Combine (TwinVelocis, TwinRhamphos) or mutate (Mutant): the parts meet and become one; locked until the merged
		// type's requirements are met.
		void ShowMerge(ButtonWidget slot, string into, PwMergedInfo recipe, Actor[] parts)
		{
			var info = world.Map.Rules.Actors[into];
			var icon = CommandIcon(recipe.Image);
			var name = ActorName(info);
			var partNames = string.Join(", ", parts.Select(p => ActorName(p.Info)));
			var techTree = parts[0].Owner.PlayerActor.Trait<TechTree>();
			var missing = string.Join(", ", recipe.Prerequisites
				.Where(p => !techTree.HasPrerequisites(new[] { p }))
				.Select(p => world.Map.Rules.Actors.TryGetValue(p, out var a) ? ActorName(a) : p));

			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.IsDisabled = () => !PwMerge.CanMerge(parts[0].Owner, recipe);
			slot.GetTooltipText = () => FluentProvider.GetMessage("label-merge", "name", name);
			slot.GetTooltipDesc = () => PwMerge.CanMerge(parts[0].Owner, recipe)
				? FluentProvider.GetMessage("tooltip-merge", "parts", partNames, "name", name)
				: FluentProvider.GetMessage("tooltip-build-needs", "needs", missing);
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () => world.IssueOrder(PwMerge.Merge(parts));
		}

		// Merged units become the units they were made from again.
		void ShowSplit(ButtonWidget slot, Actor[] merged)
		{
			var icon = CommandIcon("command-split");
			var partNames = string.Join(", ", merged[0].Info.TraitInfo<PwMergedInfo>().From
				.Select(t => ActorName(world.Map.Rules.Actors[t])));

			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.IsDisabled = () => false;
			slot.GetTooltipText = () => FluentProvider.GetMessage("label-split");
			slot.GetTooltipDesc = () => FluentProvider.GetMessage("tooltip-split", "parts", partNames);
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () =>
			{
				foreach (var m in merged.Where(m => !m.IsDead))
					world.IssueOrder(PwMerged.Split(m));
			};
		}

		// A toggle: disguises the selected units that can (turns them back when all of them are disguised).
		void ShowDisguise(ButtonWidget slot, Actor[] units)
		{
			bool AllDisguised() => units.All(u => u.IsDead || u.Trait<PwDisguise>().Disguised);
			bool Available() => units.Any(u => !u.IsDead && u.Trait<PwDisguise>().IsAvailable(u));
			var disguise = CommandIcon("command-disguise");
			var turnBack = CommandIcon("command-undisguise");

			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.IsDisabled = () => !AllDisguised() && !Available();
			slot.GetTooltipText = () => FluentProvider.GetMessage(AllDisguised() ? "label-undisguise" : "label-disguise");
			slot.GetTooltipDesc = () => FluentProvider.GetMessage(AllDisguised() ? "tooltip-undisguise"
				: Available() ? "tooltip-disguise" : "tooltip-disguise-locked");
			slot.Get<SpriteWidget>("ICON").GetSprite = () => AllDisguised() ? turnBack : disguise;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () =>
			{
				var on = !AllDisguised();
				foreach (var u in units.Where(u => !u.IsDead))
					world.IssueOrder(PwDisguise.Toggle(u, on));
			};
		}

		// A command button's icon: the "icon" sequence of the image, in the local player's race frame style when there
		// is one (<image>-<race>: each race has its own button sheet, the art is the same).
		Sprite CommandIcon(string image)
		{
			// HasSequence throws for an image with no sequences at all.
			var sequences = world.Map.Sequences;
			bool Has(string name) => sequences.Images.Contains(name) && sequences.HasSequence(name, "icon");
			var raced = $"{image}-{world.LocalPlayer?.Faction.InternalName}";
			if (Has(raced))
				return sequences.GetSequence(raced, "icon").GetSprite(0);

			return Has(image) ? sequences.GetSequence(image, "icon").GetSprite(0) : null;
		}

		// The units meet and split the meat they carry evenly; the one with the most meat takes the order.
		void ShowShareMeat(ButtonWidget slot, Actor[] eaters)
		{
			var icon = CommandIcon("command-share-meat");

			var total = eaters.Sum(e => e.Trait<PwMeatEater>().Meat);
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsDisabled = () => false;
			slot.IsHighlighted = () => false;
			slot.GetTooltipText = () => FluentProvider.GetMessage("label-share-meat");
			slot.GetTooltipDesc = () => FluentProvider.GetMessage("tooltip-share-meat", "total", total, "units", eaters.Length, "each", total / eaters.Length);
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () =>
				world.IssueOrder(PwMeatEater.Share(eaters.Where(e => !e.IsDead).OrderByDescending(e => e.Trait<PwMeatEater>().Meat).ToArray()));
		}

		// Then a click on the ground: the transports go there and let their passengers out. Usable while one carries any.
		void ShowUnload(ButtonWidget slot, Actor[] transports)
		{
			var icon = CommandIcon("command-unload");
			bool Loaded() => transports.Any(t => !t.IsDead && !t.Trait<Cargo>().IsEmpty());

			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.IsDisabled = () => !Loaded();
			slot.GetTooltipText = () => FluentProvider.GetMessage("label-unload");
			slot.GetTooltipDesc = () => FluentProvider.GetMessage(Loaded() ? "tooltip-unload" : "tooltip-unload-empty");
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () => world.OrderGenerator = new UnloadAtOrderGenerator(transports);
		}

		// Then a click on the map: the units walk there and attack every enemy they meet on the way, buildings included
		// (OpenRA's attack-move, as OpenSYW's Attack button). Lit while it waits for the click.
		void ShowAttack(ButtonWidget slot, Actor[] attackers)
		{
			var icon = CommandIcon("command-attack");

			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsDisabled = () => false;
			slot.IsHighlighted = () => false;
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage("label-attack"), attackMoveKey);
			slot.GetTooltipDesc = () => FluentProvider.GetMessage("tooltip-attack");
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () => world.OrderGenerator =
				new PwAttackMoveOrderGenerator(world, attackers.Where(a => !a.IsDead));
			slot.Key = attackMoveKey;
		}

		void ShowDefenseAttack(SlotButtonWidget slot, Actor tower, PwDefenseAttack defense)
		{
			if (world.OrderGenerator is DefenseAttackOrderGenerator targeting && targeting.Tower == tower)
			{
				actionCancelTarget = targeting;
				ShowCancel(slot, () => world.OrderGenerator == targeting, world.CancelInputMode);
				return;
			}

			var selection = world.Selection.Hash;
			defenseAttack = (tower, selection);
			var icon = CommandIcon("command-attack");
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsDisabled = () => world.Selection.Hash != selection || !defense.CanAim(tower);
			slot.IsHighlighted = () => false;
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage("label-attack"), attackMoveKey);
			slot.GetTooltipDesc = () => "";
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () => world.OrderGenerator = new DefenseAttackOrderGenerator(tower, defense);
			slot.Key = attackMoveKey;
		}

		// Then a click on the map: the units go back and forth between where they are and there, attacking every enemy
		// they meet (PwPatrol). Lit while they are all patrolling, as Hunt is while they hunt (a one-off order such as
		// Attack or Unload isn't lit).
		void ShowPatrol(ButtonWidget slot, Actor[] patrollers)
		{
			var icon = CommandIcon("command-patrol");

			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsDisabled = () => false;
			slot.IsHighlighted = () => patrollers.All(p => p.IsDead || PwPatrol.IsPatrolling(p));
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage("label-patrol"), patrolKey);
			slot.GetTooltipDesc = () => FluentProvider.GetMessage("tooltip-patrol");
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () => world.OrderGenerator = new PatrolOrderGenerator(patrollers);
			slot.Key = patrolKey;
		}

		// Lit while every selected hunter hunts. Clicking Hunt arms them.
		void ShowHunt(ButtonWidget slot, Actor[] hunters)
		{
			var icon = CommandIcon("command-hunt");

			bool AllHunting() => hunters.All(h => h.IsDead || h.Trait<PwHunter>().Hunting);
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsDisabled = () => false;
			slot.IsHighlighted = AllHunting;
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage(AllHunting() ? "label-hunt-on" : "label-hunt-off"), huntKey);
			slot.GetTooltipDesc = () => FluentProvider.GetMessage("tooltip-hunt");
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () =>
			{
				foreach (var h in hunters.Where(h => !h.IsDead))
					world.IssueOrder(PwHunter.Toggle(h, true));
			};
			slot.Key = huntKey;
		}

		void ShowBuildList(Actor builderActor)
		{
			var builder = builderActor.Trait<Builder>();
			var resources = builderActor.Owner.PlayerActor.Trait<PlayerResources>();
			var techTree = builderActor.Owner.PlayerActor.Trait<TechTree>();
			var buildingsUnlocked = PwReleaseCheats.BuildingsUnlocked(builderActor.Owner);
			var types = builder.Info.Types
				.Select(t => world.Map.Rules.Actors[t])
				.OrderBy(a => a.TraitInfoOrDefault<BuildableInfo>()?.BuildPaletteOrder ?? 9999)
				.ToArray();

			var actions = FreeActions();
			var basic = builder.Info.BaseBuildings;
			var military = builder.Info.WarBuildings;
			if (basic.Length > 0)
			{
				if (openBuildingGroup == null)
				{
					ShowBuildingGroup(builderActor, BaseBuildingsSlot, "label-selection-base-buildings", "command-base", baseBuildingsKey);
					ShowBuildingGroup(builderActor, WarBuildingsSlot, "label-selection-war-buildings", "command-war", warBuildingsKey);
					ShowBuildingGroup(builderActor, TechBuildingsSlot, "label-selection-tech-buildings", "command-tech", techBuildingsKey);
					return;
				}

				types = openBuildingGroup switch
				{
					BaseBuildingsSlot => basic.Intersect(builder.Info.Types).Select(t => world.Map.Rules.Actors[t]).ToArray(),
					WarBuildingsSlot => types.Where(a => military.Contains(a.Name)).ToArray(),
					_ => types.Where(a => !basic.Contains(a.Name) && !military.Contains(a.Name)).ToArray()
				};
				actions = slots.Skip(OrderSlots);
				ShowCancel(slots[OrderSlots + types.Length], () => true, () =>
				{
					world.CancelInputMode();
					openBuildingGroup = null;
				});
				slots[OrderSlots + types.Length].Key = escapeKey;
			}

			foreach (var (slot, actorInfo) in actions.Zip(types))
			{
				var cost = actorInfo.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0;
				var buildable = actorInfo.TraitInfoOrDefault<BuildableInfo>();
				var available = buildingsUnlocked || buildable == null || buildable.Prerequisites.Length == 0
					|| techTree.HasPrerequisites(buildable.Prerequisites);

				Show(slot, actorInfo, cost, () => "");
				var missing = Missing(buildable, techTree);

				var purpose = Purpose(buildable);
				slot.GetTooltipDesc = () => purpose + (!available
					? FluentProvider.GetMessage("tooltip-build-needs", "needs", missing)
					: resources.Cash + resources.Resources < cost
					? FluentProvider.GetMessage("tooltip-not-enough-berries", "time", Seconds(actorInfo))
					: FluentProvider.GetMessage("tooltip-build", "time", Seconds(actorInfo)));
				slot.IsDisabled = () => !available || resources.Cash + resources.Resources < cost;
				slot.OnClick = () => world.OrderGenerator = new BuildAtCellOrderGenerator(world, builderActor, actorInfo.Name);
			}
		}

		void ShowBuildingGroup(Actor builder, int index, string label, string image, HotkeyReference key)
		{
			var slot = slots[index];
			var icon = CommandIcon(image);
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.IsDisabled = () => !CanCommand(builder);
			slot.Key = key;
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage(label), key);
			slot.GetTooltipDesc = () => "";
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () =>
			{
				if (!CanCommand(builder))
					return;

				world.CancelInputMode();
				openBuildingGroup = index;
			};
		}

		void ShowTraining(Actor producer, ProductionQueue queue)
		{
			var selection = world.Selection.Hash;
			trainingSelection = selection;
			bool CanUseQueue() => !HasInputModeCancel() && CanCommand(producer) && queue.Enabled &&
				world.Selection.Hash == selection && world.Selection.Contains(producer);

			// Everything it trains, also what isn't available yet (greyed out, its tooltip says what it needs). Items with
			// hidden prerequisites ("~": researched upgrades, ...) stay out of the list.
			var techTree = producer.Owner.PlayerActor.Trait<TechTree>();
			var items = queue.AllItems().OrderBy(a => a.TraitInfoOrDefault<BuildableInfo>()?.BuildPaletteOrder ?? 9999).ToArray();
			var actions = slots.Skip(OrderSlots).ToArray();
			var sanctuary = producer.Info.Name == "primitive-sanctuary";
			if (sanctuary && producer.TraitOrDefault<RallyPoint>() != null)
				ShowRally(actions[2], producer, CanUseQueue);

			var nextUnit = 0;
			var nextUpgrade = SlotColumns;
			foreach (var actorInfo in items)
			{
				var name = actorInfo.Name;
				var cost = actorInfo.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0;

				var research = actorInfo.HasTraitInfo<PwUpgradeInfo>();
				var index = sanctuary && research ? nextUpgrade++ : nextUnit++;
				var slot = index < actions.Length && !actions[index].Visible ? actions[index] : FreeAction();
				if (slot == null)
					break;

				slot.Key = ContextKey(actorInfo.TraitInfoOrDefault<PwProductionHotkeyInfo>()?.Key);

				Show(slot, actorInfo, cost, () =>
				{
					var ordered = queue.AllQueued().ToArray();
					var position = Array.FindIndex(ordered, q => q.Item == name);
					if (research && position > 0)
						return $"#{position + 1}";

					var queued = ordered.Where(q => q.Item == name).ToList();
					if (queued.Count == 0)
						return "";

					var first = queued[0];
					var percent = first.TotalTime > 0 ? 100 * (first.TotalTime - first.RemainingTime) / first.TotalTime : 0;
					return queued.Count > 1 ? $"{percent}% ×{queued.Count}" : $"{percent}%";
				});

				var buildable = actorInfo.TraitInfoOrDefault<BuildableInfo>();
				var missing = Missing(buildable, techTree);
				var purpose = Purpose(buildable);
				slot.IsDisabled = () => !queue.CanBuild(actorInfo);
				slot.GetTooltipDesc = () => purpose + (queue.CanBuild(actorInfo)
					? FluentProvider.GetMessage("tooltip-train", "time", Seconds(actorInfo))
					: FluentProvider.GetMessage("tooltip-build-needs", "needs", missing));

				// A pending upgrade may be removed and requeued under the same name before the order arrives.
				void CancelMatching()
				{
					if (!CanUseQueue())
						return;

					if (research && queue is PwProductionQueue pw)
					{
						var entry = queue.AllQueued().LastOrDefault(item => item.Item == name);
						if (entry != null)
							pw.CancelEntry(entry);
					}
					else
						world.IssueOrder(Order.CancelProduction(producer, name, 1));
				}

				// Shift-click cancels the last matching order. Right-clicking Train leaves the queue intact.
				slot.OnClick = () =>
				{
					if (Game.GetModifierKeys().HasModifier(Modifiers.Shift))
						CancelMatching();
					else if (CanUseQueue())
						world.IssueOrder(Order.StartProduction(producer, name, 1));
				};

				if (!actorInfo.HasTraitInfo<IMoveInfo>())
					slot.OnRightClick = CancelMatching;
			}

			// Keep existing training slots. Research-only buildings also inherit RallyPoint but have no exit.
			if (!sanctuary && producer.Info.HasTraitInfo<ExitInfo>() && producer.TraitOrDefault<RallyPoint>() != null &&
				actions.FirstOrDefault(s => !s.Visible) is { } rallySlot)
				ShowRally(rallySlot, producer, CanUseQueue);

			var active = queue.CurrentItem();
			if (active == null)
				return;

			var researchOnly = world.Map.Rules.Actors[active.Item].HasTraitInfo<PwUpgradeInfo>();
			var training = queue as PwProductionQueue;
			if (!researchOnly && (training == null || !PwTrainingStrip.Expanded(queue)))
				return;

			var cancel = actions.Skip(researchOnly ? 0 : SlotColumns).FirstOrDefault(s => !s.Visible);
			if (cancel == null)
				return;

			// Only research can be cancelled during an upgrade. Count all entries for the position.
			(ProductionItem Entry, int Position) FindTarget()
			{
				(ProductionItem, int) result = default;
				var index = 0;
				foreach (var item in queue.AllQueued())
				{
					index++;
					if (!researchOnly || world.Map.Rules.Actors[item.Item].HasTraitInfo<PwUpgradeInfo>())
						result = (item, index);
				}

				return result;
			}

			var target = FindTarget();
			if (target.Entry == null)
				return;

			queueCancel = (cancel, active, target.Entry, target.Position, selection);
			bool CanCancel() => CanUseQueue() && queue.CurrentItem() == active && FindTarget() == target;
			ShowCancel(cancel, CanCancel, () =>
			{
				if (training != null)
					training.CancelEntry(target.Entry);
				else
					world.IssueOrder(Order.CancelProduction(producer, target.Entry.Item, 1));
			});

			if (researchOnly)
				cancel.Key = escapeKey;

			if (target.Position > (researchOnly ? PwTrainingStrip.CompactSlots : PwTrainingStrip.ExpandedSlots))
			{
				var label = $"#{target.Position}";
				cancel.Get<LabelWidget>("PROGRESS").GetText = () => label;
				cancel.GetTooltipDesc = () => $"{label} {ActorName(world.Map.Rules.Actors[target.Entry.Item])}";
			}
		}

		void ShowRally(SlotButtonWidget slot, Actor producer, Func<bool> canUseQueue)
		{
			var icon = CommandIcon("command-unload");
			slot.Key = rallyKey;
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.IsDisabled = () => !canUseQueue();
			slot.GetTooltipText = () => FluentProvider.GetMessage("label-primitive-rally");
			slot.GetTooltipDesc = () => "";
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = () =>
			{
				if (canUseQueue())
					world.OrderGenerator = new AbilityOrderGenerator(producer, "SetRallyPoint", targetString: null);
			};
		}

		void ShowCancel(ButtonWidget slot, Func<bool> canCancel, Action cancel)
		{
			var icon = CommandIcon("command-cancel");
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.IsDisabled = () => !canCancel();
			slot.GetTooltipText = () => FluentProvider.GetMessage("button-cancel");
			slot.GetTooltipDesc = () => "";
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => "";
			slot.OnClick = cancel;
		}

		// What a building or unit is for (Buildable.Description, as OpenSYW's build palette), as the tooltip's first line;
		// empty for what has none (research).
		static string Purpose(BuildableInfo buildable) =>
			string.IsNullOrEmpty(buildable?.Description) ? "" : FluentProvider.GetMessage(buildable.Description) + "\n";

		// The buildings (or research) still missing for it, by name: the prerequisites the player doesn't meet yet.
		string Missing(BuildableInfo buildable, TechTree techTree)
		{
			if (buildable == null)
				return "";

			return string.Join(", ", buildable.Prerequisites
				.Where(p => !p.StartsWith('~') && !techTree.HasPrerequisites(new[] { p }))
				.Select(p => world.Map.Rules.Actors.TryGetValue(p.TrimStart('!'), out var a) ? ActorName(a) : p));
		}

		// Keep orders and their alternate bindings available when a recipe or spell shares a key.
		HotkeyReference ContextKey(string name)
		{
			if (string.IsNullOrEmpty(name))
				return NoKey;

			var key = modData.Hotkeys[name];
			var value = key.GetValue();
			foreach (var slot in slots)
				if (slot.Visible && (slot.Key.GetValue() == value || slot.AlternateKey?.GetValue() == value))
					return NoKey;

			return key;
		}

		// A label with its key, "Attack (A)", as the key is bound now.
		static string KeyLabel(string label, HotkeyReference key)
		{
			var hotkey = key.GetValue();
			return hotkey.IsValid() ? $"{label} ({hotkey.DisplayString()})" : label;
		}

		static string ActorName(ActorInfo info)
		{
			var tooltip = info.TraitInfos<TooltipInfo>().FirstOrDefault();
			return tooltip != null ? FluentProvider.GetMessage(tooltip.Name) : info.Name;
		}

		// Build or training time in seconds at the default speed (71 ms per tick): a worker's building takes its
		// UnderConstruction duration, a trained unit or research its BuildDuration.
		static int Seconds(ActorInfo info)
		{
			var ticks = info.TraitInfoOrDefault<UnderConstructionInfo>()?.Duration ?? info.TraitInfoOrDefault<BuildableInfo>()?.BuildDuration ?? 0;
			return ticks * 71 / 1000;
		}

		bool CanUseAbility(Actor caster, int selection) => !HasInputModeCancel() && CanCommand(caster) &&
			world.Selection.Hash == selection && world.Selection.Contains(caster);

		void ShowAbility(SlotButtonWidget slot, Actor caster, PwFallOut fallOut)
		{
			// A frame-end disposal can run between panel tick and render or input callbacks.
			bool CasterIsLive() => caster.IsInWorld && !caster.IsDead;

			var mana = caster.Trait<PwMana>();
			Sprite icon = null;
			if (world.Map.Sequences.HasSequence(fallOut.Info.Image, "icon"))
				icon = world.Map.Sequences.GetSequence(fallOut.Info.Image, "icon").GetSprite(0);

			slot.Visible = true;
			slot.IsVisible = () => firstAbilitySlotIsVisible() && CasterIsLive();
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.Key = ContextKey("F");
			slot.GetTooltipText = () => CasterIsLive()
				? KeyLabel(FluentProvider.GetMessage("label-ability-fall-out", "cost", fallOut.Info.Cost), slot.Key) : "";
			slot.GetTooltipDesc = () => CasterIsLive()
				? FluentProvider.GetMessage(fallOut.IsUnlocked(caster) ? "tooltip-ability-fall-out" : "label-ability-fall-out-locked")
				: "";
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => CasterIsLive() ? $"{mana.Mana}/{mana.Max}" : "";
			var selection = world.Selection.Hash;
			slot.IsDisabled = () => !CanUseAbility(caster, selection) || !fallOut.IsReady(caster);
			slot.OnClick = () =>
			{
				if (CanUseAbility(caster, selection))
					world.OrderGenerator = new AbilityOrderGenerator(caster, PwFallOut.OrderID, PwFallOut.CanTarget);
			};
		}

		// A spell: a click casts it (on a unit or place: then a click on the map). A spell the caster also casts on its
		// own (Cure) glows while that is on, and a right click turns it off and on.
		void ShowSpell(SlotButtonWidget slot, Actor caster, PwSpell spell)
		{
			var info = spell.Info;
			var icon = info.Icon != null ? CommandIcon(info.Icon) : null;
			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => info.AutoHeal && spell.AutoCast;
			if (info.AutoHeal)
				slot.OnRightClick = () => world.IssueOrder(PwSpell.SetAutoCast(caster, info.Name, !spell.AutoCast));

			// Drop stone owns D once learned. Keep explicit Guard rebindings and
			// never swap back to Guard just because the caster ran out of mana.
			var guard = slots[GuardSlot];
			if (guard.AlternateKey == guardAlternateKey && guardKey.GetValue().IsValid() &&
				guardAlternateKey.GetValue() == defaultGuardAlternate && !string.IsNullOrEmpty(info.Hotkey) &&
				modData.Hotkeys[info.Hotkey].GetValue() == defaultGuardAlternate && spell.IsUnlocked(caster))
				guard.AlternateKey = null;

			var hotkey = ContextKey(info.Hotkey);
			var cost = info.Cost > 0 ? info.Cost : Math.Max(info.ManaCost, info.ManaPerStep);
			slot.Key = hotkey;
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage($"spell-{info.Name}", "cost", cost), hotkey);
			slot.GetTooltipDesc = () => spell.IsUnlocked(caster)
				? FluentProvider.GetMessage($"spell-{info.Name}-desc")
				: (spell.Info.Prerequisites.Length > 0 && (caster.TraitOrDefault<PwLevels>()?.Level ?? 0) >= info.MinLevel)
				? FluentProvider.GetMessage($"spell-{info.Name}-locked")
				: FluentProvider.GetMessage("label-spell-locked", "level", PwLevels.Shown(info.MinLevel));
			slot.Get<SpriteWidget>("ICON").GetSprite = () => icon;
			slot.Get<LabelWidget>("PROGRESS").GetText = () => cost > 0 ? $"{cost}" : "";
			var selection = world.Selection.Hash;
			slot.IsDisabled = () => !CanUseAbility(caster, selection) || !spell.IsReady(caster);
			slot.OnClick = () =>
			{
				if (!CanUseAbility(caster, selection))
					return;

				if (info.Target == PwSpellTarget.Self)
					world.IssueOrder(PwSpell.Cast(caster, info.Name, Target.FromActor(caster)));
				else if (info.Target == PwSpellTarget.Ground)
					world.OrderGenerator = new AbilityOrderGenerator(caster, PwSpell.OrderID, info.Name);
				else
					world.OrderGenerator = new AbilityOrderGenerator(caster, PwSpell.OrderID, spell.CanTarget, info.Name);
			};
		}

		void Show(ButtonWidget slot, ActorInfo actorInfo, int cost, System.Func<string> progress)
		{
			var name = ActorName(actorInfo);
			var image = actorInfo.TraitInfoOrDefault<RenderSpritesInfo>()?.Image ?? actorInfo.Name;
			Sprite portrait = null;
			if (world.Map.Sequences.HasSequence(image, "icon"))
				portrait = world.Map.Sequences.GetSequence(image, "icon").GetSprite(0);

			slot.Visible = true;
			slot.GetText = () => "";
			slot.IsHighlighted = () => false;
			slot.GetTooltipText = () => KeyLabel(FluentProvider.GetMessage("tooltip-slot", "name", name, "cost", cost), slot.Key);
			slot.Get<SpriteWidget>("ICON").GetSprite = () => portrait;
			slot.Get<LabelWidget>("PROGRESS").GetText = progress;
		}
	}
}
