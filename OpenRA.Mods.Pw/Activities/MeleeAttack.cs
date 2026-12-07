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
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Activities
{
	// An order to attack, for PwMeleeAttack. A melee weapon reaches only the cells around its target (^Melee: 1.5 cells, the 8
	// neighbours of a one-cell target) and a unit does
	// not walk into a cell another holds; the engine's Attack gives up when none is free, which leaves the unit standing
	// (and picking the same target again). This runs the engine's Attack as a child: while every cell in reach of the
	// target is taken it fights the nearest enemy it can reach, or else waits, and then returns to its target.
	// Once the target dies, it goes on to the nearest enemy of the target's group (combatants within searchRadius of
	// where the target was): a group sent at an enemy group would otherwise stop wherever its units were when the first
	// one died, and those beyond automatic targeting's reach would stand there while the rest fight. That, and spreading
	// over the target's group (MaxAttackersPerTarget), is for the Attack command and the units' own targeting
	// (groupWise); a player's direct order on a unit keeps every unit on that unit, and ends when it dies: the unit's
	// automatic targeting then looks for the next one on its first idle tick (its scan interval runs only between scans).
	// The enemy a melee attack is going for, found by other units through Activity.ActivitiesImplementing.
	public interface IMeleeEngagement : IActivityInterface
	{
		Actor Engaged { get; }
	}

	public class MeleeAttack : Activity, IMeleeEngagement
	{
		// Most units of a side that go for one enemy together: more only queue behind each other on the way and wait for
		// a cell beside it (a melee weapon reaches the cells around its target), so the next ones spread over its group.
		const int MaxAttackersPerTarget = 3;

		// Weapons that reach less than this are melee (the longest, the Kelpa's fire, reaches 2c0); ranged ones reach 4c0
		// and more.
		static readonly WDist MeleeReach = WDist.FromCells(3);

		readonly AttackFrontal attack;
		readonly Mobile mobile;
		readonly PwDevilArmament devilArmament;
		readonly bool onActor;
		Target ordered;
		WPos lastTargetPosition;
		readonly bool forceAttack;
		readonly Color? targetLineColor;
		readonly int searchRadius;
		readonly int checkInterval;
		readonly bool groupWise;
		readonly bool hunting;

		bool attackedOrdered;
		int ticksToCheck;

		// The enemy this unit is on its way to or fighting (with the engine's Attack running for it), for the spreading.
		Actor engaged;

		Actor IMeleeEngagement.Engaged => engaged;

		public MeleeAttack(Actor self, AttackFrontal attack, in Target target, bool forceAttack, Color? targetLineColor, int searchRadius, int checkInterval,
			bool groupWise, bool hunting = false)
		{
			this.attack = attack;
			ordered = target;
			lastTargetPosition = target.CenterPosition;

			// A dead actor's target turns Invalid: remember it was one.
			onActor = target.Type == TargetType.Actor;
			this.forceAttack = forceAttack;
			this.targetLineColor = targetLineColor;
			this.searchRadius = searchRadius;
			this.checkInterval = checkInterval;
			this.groupWise = groupWise;
			this.hunting = hunting;
			mobile = self.Trait<Mobile>();
			devilArmament = !groupWise && !forceAttack && !hunting ? self.TraitOrDefault<PwDevilArmament>() : null;
		}

		public override bool Tick(Actor self)
		{
			if (IsCanceling)
				return true;

			if (!ordered.IsValidFor(self))
			{
				// The target is gone: on to the next of its group, if this was an attack on an enemy.
				var next = forceAttack || !onActor || !groupWise ? Target.Invalid : NextOfGroup(self);
				if (next.Type != TargetType.Actor)
					return true;

				ordered = next;
				attackedOrdered = false;
				ticksToCheck = 0;
			}

			lastTargetPosition = ordered.CenterPosition;

			if (--ticksToCheck > 0)
				return false;

			if (ordered.Type != TargetType.Actor || CanFight(self, ordered))
			{
				// The engine's Attack ended with the target still there and a cell free for it (no way there, say): as in
				// the engine, the order is over.
				if (attackedOrdered)
					return true;

				// An enemy already taken by MaxAttackersPerTarget of its side: the nearest less taken one of its group instead,
				// unless the player forced the attack on it.
				if (groupWise && onActor && !forceAttack && Attackers(self, ordered.Actor) >= MaxAttackersPerTarget)
				{
					var spread = LeastTakenOfGroup(self);
					if (spread.Type == TargetType.Actor)
						ordered = spread;
				}

				attackedOrdered = true;
				engaged = ordered.Type == TargetType.Actor ? ordered.Actor : null;
				QueueAttack(self, ordered, forceAttack);
				return false;
			}

			if (hunting)
				return true;

			attackedOrdered = false;
			var other = NearestReachableEnemy(self);
			if (other.Type == TargetType.Actor)
				QueueAttack(self, other, false);
			else
				ticksToCheck = checkInterval;

			return false;
		}

		// The engine's Attack, after walking next to the target if it isn't in reach yet. The engine's Attack walks into
		// range itself (MoveWithinRange), but looks for cells only around the target's centre: for a 6x4 main building
		// those are five cells along one side, and the attackers that found them taken stood behind each other. Next to
		// any cell the target covers (MoveAdjacentTo, Util.AdjacentCells) is in a melee unit's reach on every side. Only for
		// melee reach (under MeleeReach): a ranged unit (Range 4c0 and up) shoots from where the engine's Attack stops it.
		void QueueAttack(Actor self, in Target target, bool force)
		{
			var range = attack.GetMaximumRangeVersusTarget(target);
			var useDevilRange = UsesDevilRange(target);
			if (target.Type == TargetType.Actor && range < MeleeReach && !IsInRange(self.CenterPosition, target, range, useDevilRange))
				QueueChild(mobile.MoveToTarget(self, target, targetLineColor: targetLineColor));

			QueueChild(useDevilRange
				? new PwDevilArmament.OrderedAttack(self, target, devilArmament, targetLineColor)
				: new Attack(self, target, true, force, targetLineColor));
		}

		bool UsesDevilRange(in Target target) => devilArmament != null && target == ordered && PwDevilArmament.IsGroundUnit(target);

		static bool IsInRange(WPos origin, in Target target, WDist range, bool useDevilRange) =>
			useDevilRange ? PwDevilArmament.IsInOrderedRange(origin, target, range) : target.IsInRange(origin, range);

		// How many other units of its owner are going for, or fighting, the given enemy in a melee attack.
		static int Attackers(Actor self, Actor enemy)
		{
			var count = 0;
			foreach (var other in self.World.ActorsHavingTrait<Traits.PwMeleeAttack>())
			{
				if (other == self || other.Owner != self.Owner || other.IsDead || !other.IsInWorld)
					continue;

				if (other.CurrentActivity?.ActivitiesImplementing<IMeleeEngagement>().Any(m => m.Engaged == enemy) == true)
					count++;
			}

			return count;
		}

		// Of the enemies of the target's group (within searchRadius of it) this unit can attack and reach, the nearest
		// that fewer than MaxAttackersPerTarget units of its side are going for.
		Target LeastTakenOfGroup(Actor self)
		{
			var position = self.CenterPosition;
			return self.World.FindActorsInCircle(ordered.CenterPosition, WDist.FromCells(searchRadius))
				.Where(IsEnemy(self))
				.OrderBy(a => (a.CenterPosition - position).LengthSquared).ThenBy(a => a.ActorID)
				.Select(Target.FromActor)
				.FirstOrDefault(t => attack.ChooseArmamentsForTarget(t, false).Any() && Attackers(self, t.Actor) < MaxAttackersPerTarget
					&& CanFight(self, t));
		}

		protected override void OnLastRun(Actor self)
		{
			engaged = null;
		}

		// The nearest enemy combatant (to this unit) within searchRadius of where the target was, that it can attack.
		Target NextOfGroup(Actor self)
		{
			var position = self.CenterPosition;
			return self.World.FindActorsInCircle(lastTargetPosition, WDist.FromCells(searchRadius))
				.Where(IsEnemy(self))
				.OrderBy(a => (a.CenterPosition - position).LengthSquared).ThenBy(a => a.ActorID)
				.Select(Target.FromActor)
				.FirstOrDefault(t => attack.ChooseArmamentsForTarget(t, false).Any());
		}

		static Func<Actor, bool> IsEnemy(Actor self) => a => !a.IsDead && a.IsInWorld && !a.Owner.NonCombatant
			&& self.Owner.RelationshipWith(a.Owner) == PlayerRelationship.Enemy && a.CanBeViewedByPlayer(self.Owner);

		Target NearestReachableEnemy(Actor self)
		{
			var position = self.CenterPosition;
			return self.World.FindActorsInCircle(position, WDist.FromCells(searchRadius))
				.Where(a => a != ordered.Actor && IsEnemy(self)(a))
				.OrderBy(a => (a.CenterPosition - position).LengthSquared).ThenBy(a => a.ActorID)
				.Select(Target.FromActor)
				.FirstOrDefault(t => attack.ChooseArmamentsForTarget(t, false).Any() && CanFight(self, t));
		}

		// Already in reach of it, or a free cell in reach of it exists.
		bool CanFight(Actor self, in Target t)
		{
			var range = attack.GetMaximumRangeVersusTarget(t);
			if (IsInRange(self.CenterPosition, t, range, UsesDevilRange(t)))
				return true;

			// Around each targetable position, not only the centre: a building is targetable at every cell it covers
			// (^Building HitShape), and the cells within reach of a 6x4 main building's centre are its own but for five
			// along one side; once those were taken, the rest of the attackers counted it as surrounded.
			var map = self.World.Map;
			var radius = (range.Length + 1023) / 1024;
			var seen = new HashSet<CPos>();
			foreach (var position in t.Positions)
				foreach (var cell in map.FindTilesInCircle(map.CellContaining(position), radius))
					if (seen.Add(cell) && mobile.CanStayInCell(cell) && mobile.CanEnterCell(cell) && t.IsInRange(map.CenterOfCell(cell), range))
						return true;

			return false;
		}

		public override IEnumerable<Target> GetTargets(Actor self)
		{
			return ChildActivity != null ? ChildActivity.GetTargets(self) : Target.None;
		}

		public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self)
		{
			return ChildActivity != null ? ChildActivity.TargetLineNodes(self) : Enumerable.Empty<TargetLineNode>();
		}
	}
}
