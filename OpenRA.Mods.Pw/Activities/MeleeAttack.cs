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
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Activities
{
	// An order to attack, for PwMeleeAttack. ^Melee reaches the four side neighbours of a one-cell target.
	// A unit cannot walk into a cell another holds. The engine's Attack gives up when none is free, leaving the unit standing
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
		WPos StructureContact(WPos origin);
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
		readonly PwOrderedArmament orderedArmament;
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
		internal bool Pursuing => ChildActivity is PwRangedPursuit;

		// The original stops on contact. Keep that launch point for the remaining
		// swings of this order even as Mobile finishes moving to the cell centre.
		WPos? structureContact;
		WPos IMeleeEngagement.StructureContact(WPos origin) => structureContact ??= origin;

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
			orderedArmament = !groupWise && !hunting ? self.TraitOrDefault<PwOrderedArmament>() : null;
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

				// Spread group orders when the target has no spare side or has reached the attacker cap.
				if (groupWise && onActor && !forceAttack && IsTaken(self, ordered))
				{
					var spread = LeastTakenOfGroup(self);
					if (spread.Type == TargetType.Actor)
						ordered = spread;
				}

				attackedOrdered = true;
				engaged = ordered.Type == TargetType.Actor ? ordered.Actor : null;
				var range = attack.GetMaximumRangeVersusTarget(ordered);
				if (!groupWise && !hunting && engaged != null && range >= MeleeReach && orderedArmament == null &&
					engaged.Info.HasTraitInfo<MobileInfo>() && !ordered.IsInRange(self.CenterPosition, range) &&
					PwRangedPursuit.TryCreate(self, ordered, range, out var pursuit))
				{
					QueueChild(pursuit);
					QueueChild(new Attack(self, ordered, true, forceAttack, targetLineColor));
				}
				else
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

		// Attack can close the last gap from a diagonal beside a unit. For a large building it only
		// searches around the centre, so send short-range attackers to a usable edge from the start.
		void QueueAttack(Actor self, in Target target, bool force)
		{
			structureContact = null;
			var range = attack.GetMaximumRangeVersusTarget(target);
			var armament = OrderedArmament(target, range);
			// Test contact after each original walk frame. The cell path remains
			// the fallback when terrain, a blocker or a moving target interrupts pursuit.
			if (!groupWise && !hunting && target.Type == TargetType.Actor && target.Actor.Info.HasTraitInfo<MobileInfo>()
				&& range > WDist.Zero && !IsInRange(self.CenterPosition, target, range, armament)
				&& self.TraitOrDefault<IPwApproach>() is { } stride)
			{
				var victim = target;
				var goal = victim.CenterPosition;
				var contact = orderedArmament is PwRectangleArmament reach && reach.HasBounds(target) ? reach : armament;
				var approach = stride.Approach(goal, a => !victim.IsValidFor(a) || victim.CenterPosition != goal
					|| IsInRange(a.CenterPosition, victim, range, contact));
				if (approach != null)
					QueueChild(approach);
			}

			if (target.Type == TargetType.Actor && range < MeleeReach && !IsInRange(self.CenterPosition, target, range, armament))
			{
				if (target.Actor.Info.HasTraitInfo<BuildingInfo>() && attack is Traits.PwMeleeAttack { HasStructureReach: true } melee)
				{
					var move = ReachesDiagonal(range)
						? mobile.MoveToTarget(self, target, targetLineColor: targetLineColor)
						: new MoveToMeleeRange(self, target, range, targetLineColor);
					QueueChild(new StructureApproach(melee, target, range, move));
				}
				else if (armament is PwRectangleArmament rectangle)
					QueueChild(new MoveToRectangle(self, target, rectangle, targetLineColor));
				else if (orderedArmament is PwRectangleArmament foot && foot.HasBounds(target))
					QueueChild(new MoveToSide(self, target, range, targetLineColor));
				else if (!ReachesDiagonal(range) && target.Actor.Info.HasTraitInfo<BuildingInfo>())
					QueueChild(MoveToFootprint(self, target, range, targetLineColor));
				else
					QueueChild(mobile.MoveToTarget(self, target, targetLineColor: targetLineColor));
			}

			QueueChild(armament != null
				? new PwOrderedArmament.OrderedAttack(self, target, armament, force, targetLineColor)
				: new Attack(self, target, true, force, targetLineColor));
		}

		internal static Activity MoveToFootprint(Actor self, in Target target, WDist range, Color? color = null)
		{
			var move = new MoveToMeleeRange(self, target, range, color);
			return self.TraitOrDefault<PwWorkerSpacing>() is IWrapMove wrapper ? wrapper.WrapMove(move) : move;
		}

		static bool ReachesDiagonal(WDist range) => range.LengthSquared >= 2 * WDist.FromCells(1).LengthSquared;

		static IEnumerable<CPos> MeleeCells(Actor self, Mobile mobile, Target target, WDist range, BlockedByActor check)
		{
			foreach (var cell in Util.AdjacentCells(self.World, target))
				if (mobile.CanStayInCell(cell) && mobile.CanEnterCell(cell, check: check)
					&& target.IsInRange(self.World.Map.CenterOfCell(cell), range))
					yield return cell;
		}

		sealed class MoveToMeleeRange(Actor actor, in Target target, WDist range, Color? color)
			: MoveWithinRange(actor, target, WDist.Zero, range, targetLineColor: color)
		{
			readonly WDist maxRange = range;

			protected override (bool AlreadyAtDestination, List<CPos> Path) CalculatePathToTarget(Actor self, BlockedByActor check)
			{
				if (searchCellsTick != self.World.WorldTick)
				{
					searchCellsTick = self.World.WorldTick;
					SearchCells.Clear();
					SearchCells.AddRange(MeleeCells(self, Mobile, Target, maxRange, BlockedByActor.All));
				}

				return (false, Mobile.PathFinder.FindPathToTargetCells(self, self.Location, SearchCells, check));
			}
		}

		PwOrderedArmament OrderedArmament(in Target target, WDist range) =>
			orderedArmament != null && target == ordered && range > WDist.Zero && orderedArmament.UsesOrderedRange(target)
				? orderedArmament : null;

		static bool IsInRange(WPos origin, in Target target, WDist range, PwOrderedArmament armament) =>
			armament?.IsInOrderedRange(origin, target, range) ?? target.IsInRange(origin, range);

		static IEnumerable<CPos> RectangleCells(Actor self, Mobile mobile, Rectangle area, BlockedByActor check)
		{
			var map = self.World.Map;
			var start = map.CellContaining(new WPos(area.Left, area.Top, 0));
			var end = map.CellContaining(new WPos(area.Right, area.Bottom, 0));
			foreach (var cell in new CellRegion(map.Grid.Type, start, end))
				if (map.Contains(cell) && PwRectangleArmament.InBounds(area, map.CenterOfCell(cell))
					&& mobile.CanStayInCell(cell) && mobile.CanEnterCell(cell, check: check))
					yield return cell;
		}

		// A completed stride can stop off centre. For a blocked approach keep
		// the ordinary adjacent-cell search, including the diagonal waiting cells.
		sealed class MoveToSide(Actor actor, in Target target, WDist range, Color? color)
			: MoveAdjacentTo(actor, target, targetLineColor: color)
		{
			protected override bool ShouldStop(Actor self) =>
				Target.IsInRange(self.CenterPosition, range) && Mobile.CanStayInCell(self.Location)
					&& Mobile.CanInteractWithGroundLayer(self);
		}

		sealed class MoveToRectangle(Actor actor, in Target target, PwRectangleArmament armament, Color? color)
			: MoveAdjacentTo(actor, target, targetLineColor: color)
		{
			protected override bool ShouldStop(Actor self) =>
				!armament.UsesOrderedRange(Target) || (PwRectangleArmament.InBounds(armament.Origins(Target), self.CenterPosition)
					&& Mobile.CanStayInCell(self.Location) && Mobile.CanInteractWithGroundLayer(self));

			protected override (bool AlreadyAtDestination, List<CPos> Path) CalculatePathToTarget(Actor self, BlockedByActor check)
			{
				if (!armament.UsesOrderedRange(Target))
					return (false, PathFinder.NoPath);

				if (searchCellsTick != self.World.WorldTick)
				{
					searchCellsTick = self.World.WorldTick;
					SearchCells.Clear();
					SearchCells.AddRange(RectangleCells(self, Mobile, armament.Origins(Target), BlockedByActor.All));
				}

				if (SearchCells.Count == 0)
					return (false, PathFinder.NoPath);

				return (false, Mobile.PathFinder.FindPathToTargetCells(self, self.Location, SearchCells, check));
			}
		}

		// A unit in a packed enemy group can have fewer exposed sides than the usual cap.
		// Count friendly attackers against those sides, including the ones already standing there.
		bool IsTaken(Actor self, in Target target)
		{
			var count = Attackers(self, target.Actor);
			if (count >= MaxAttackersPerTarget)
				return true;

			if (count == 0)
				return false;

			var range = attack.GetMaximumRangeVersusTarget(target);
			return !ReachesDiagonal(range)
				&& !MeleeCells(self, mobile, target, range, BlockedByActor.Immovable).Skip(count).Any();
		}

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
		// with room for another attacker.
		Target LeastTakenOfGroup(Actor self)
		{
			var position = self.CenterPosition;
			return self.World.FindActorsInCircle(ordered.CenterPosition, WDist.FromCells(searchRadius))
				.Where(IsEnemy(self))
				.OrderBy(a => (a.CenterPosition - position).LengthSquared).ThenBy(a => a.ActorID)
				.Select(Target.FromActor)
				.FirstOrDefault(t => attack.ChooseArmamentsForTarget(t, false).Any() && !IsTaken(self, t)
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
			var armament = OrderedArmament(t, range);
			if (IsInRange(self.CenterPosition, t, range, armament))
				return true;

			if (armament is PwRectangleArmament rectangle)
				return RectangleCells(self, mobile, rectangle.Origins(t), BlockedByActor.All).Any();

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

		// The original checks contact in pixels, while a Mobile must finish the move to a cell centre.
		// Start the swing in parallel with that last move. The armament keeps its cooldown after arrival.
		sealed class StructureApproach : Activity
		{
			readonly Traits.PwMeleeAttack attack;
			readonly Target target;
			readonly WDist range;

			public StructureApproach(Traits.PwMeleeAttack attack, in Target target, WDist range, Activity move)
			{
				this.attack = attack;
				this.target = target;
				this.range = range;
				ChildHasPriority = false;
				QueueChild(move);
			}

			public override bool Tick(Actor self)
			{
				if (!IsCanceling)
					attack.StrikeOnApproach(self, target, range);

				return TickChild(self);
			}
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
