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
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Orders
{
	// The engine's attack-move mode (the command panel's Attack) on PW's targeting buttons: a left click gives the order,
	// a right click cancels (TargetingButtons). The engine's takes the right button under the default Modern style.
	public class PwAttackMoveOrderGenerator : AttackMoveOrderGenerator
	{
		protected override MouseActionType ActionType => TargetingButtons.ActionType;
		internal bool FromWorldViewport { private get; set; }

		public PwAttackMoveOrderGenerator(World world, IEnumerable<Actor> subjects)
			: base(world, subjects) { }

		public override string GetCursor(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			var ground = base.GetCursor(world, cell, worldPixel, mi);
			if (ground == null || ground.EndsWith("-blocked", StringComparison.Ordinal))
				return ground;

			var target = TargetForInput(world, cell, worldPixel, mi);
			return AttackCursor(world, target, mi, world.Selection.Actors) ?? ground;
		}

		protected override IEnumerable<Order> OrderInner(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			foreach (var order in base.OrderInner(world, cell, worldPixel, mi))
			{
				// The radar uses the same grouped order. Only a viewport confirmation can point at an actor.
				if (FromWorldViewport && TargetingButtons.IsConfirm(mi) && !order.SuppressVisualFeedback && world.Map.Contains(cell)
					&& base.GetCursor(world, cell, worldPixel, mi) is { } ground && !ground.EndsWith("-blocked", StringComparison.Ordinal))
				{
					var target = TargetForInput(world, cell, worldPixel, mi);
					var unit = IsOwnedCombatant(world, target, mi) ||
						mi.Modifiers == Modifiers.None && target.Type == TargetType.Actor &&
						target.Actor.OccupiesSpace is Mobile or Aircraft && target.Actor.CanBeViewedByPlayer(world.LocalPlayer) &&
						world.LocalPlayer.RelationshipWith(target.Actor.Owner) == PlayerRelationship.Enemy;
					var direct = unit || IsOwnedBuilding(world, target) ? new List<Order>() : null;
					if (AttackCursor(world, target, mi, order.GroupedActors, direct) != null)
						PwTargetFeedback.ConfirmAttack(world, target.Actor);

					if (direct is { Count: > 0 })
					{
						foreach (var attack in direct)
							yield return unit ? PwUnitOrderGenerator.WithAttackPoint(attack, worldPixel) : attack;

						// Keep the original ground order for units unable to attack
						// this target (e.g. a ground-only weapon against a flyer).
						if (unit && direct.Count < order.GroupedActors.Length)
						{
							var others = order.GroupedActors.Except(direct.Select(o => o.Subject)).ToArray();
							if (others.Length != 0)
								yield return new Order(order.OrderString, null, order.Target, order.Queued, groupedActors: others);
						}

						continue;
					}
				}

				yield return order;
			}
		}

		static bool IsOwnedBuilding(World world, in Target target) => target.Type == TargetType.Actor
			&& target.Actor.Owner == world.LocalPlayer && target.Actor.Info.HasTraitInfo<BuildingInfo>();

		// OPW-46i records explicit Attack on a friendly Buildman, Giant and Insect.
		// Keep unarmed units and modified ground orders out of the force-attack path.
		static bool IsOwnedCombatant(World world, in Target target, MouseInput mi) =>
			mi.Modifiers == Modifiers.None && target.Type == TargetType.Actor && target.Actor.Owner == world.LocalPlayer &&
			target.Actor.OccupiesSpace is Mobile && target.Actor.Info.HasTraitInfo<AttackBaseInfo>() &&
			target.Actor.Info.HasTraitInfo<ArmamentInfo>() && target.Actor.CanBeViewedByPlayer(world.LocalPlayer);

		static string AttackCursor(World world, in Target target, MouseInput mi, IEnumerable<Actor> actors, List<Order> direct = null)
		{
			if (target.Type != TargetType.Actor || world.IsGameOver)
				return null;

			var modifiers = TargetModifiers.None;
			if (mi.Modifiers.HasModifier(Modifiers.Ctrl) || IsOwnedBuilding(world, target) || IsOwnedCombatant(world, target, mi))
				modifiers |= TargetModifiers.ForceAttack;
			if (mi.Modifiers.HasModifier(Modifiers.Alt))
				modifiers |= TargetModifiers.ForceMove;
			if (mi.Modifiers.HasModifier(Modifiers.Shift))
				modifiers |= TargetModifiers.ForceQueue;

			string attackCursor = null;
			foreach (var actor in actors)
			{
				if (actor == target.Actor || actor.Owner != world.LocalPlayer || actor.IsDead || !actor.IsInWorld
					|| !target.IsValidFor(actor) || !actor.Info.HasTraitInfo<AttackMoveInfo>())
					continue;

				foreach (var attack in actor.TraitsImplementing<AttackBase>())
				{
					var issuer = (IIssueOrder)attack;
					var targeter = issuer.Orders.FirstOrDefault();
					var targetModifiers = modifiers;
					string cursor = null;
					if (targeter == null || !targeter.CanTarget(actor, target, ref targetModifiers, ref cursor))
						continue;

					if (direct == null)
						return cursor;

					attackCursor ??= cursor;
					if (issuer.IssueOrder(actor, targeter, target, targeter.IsQueued) is { } attackOrder)
						direct.Add(attackOrder);

					break;
				}
			}

			return attackCursor;
		}
	}
}
