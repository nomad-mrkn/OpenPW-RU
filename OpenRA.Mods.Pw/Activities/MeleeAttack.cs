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
		bool newWorkerOrder;
		Target ordered;
		WPos lastTargetPosition;
		readonly bool forceAttack;
		readonly Color? targetLineColor;
		readonly int searchRadius;
		readonly int checkInterval;
		readonly bool groupWise;
		readonly bool autoTarget;
		readonly bool hunting;
		readonly bool campaignScan;
		readonly bool campaignWorker;

		bool attackedOrdered;
		int ticksToCheck;

		// The enemy this unit is on its way to or fighting (with the engine's Attack running for it), for the spreading.
		Actor engaged;

		Actor IMeleeEngagement.Engaged => engaged;
		internal WPos? ApproachPoint { get; set; }
		internal int? WorkerContactPhase { get; private set; }
		internal bool Pursuing => ChildActivity is PwRangedPursuit { Approaching: true };
		internal bool CampaignScan => campaignScan;

		// The original stops on contact. Keep that launch point for the remaining
		// swings of this order even as Mobile finishes moving to the cell centre.
		WPos? structureContact;
		WPos IMeleeEngagement.StructureContact(WPos origin) => structureContact ??= origin;

		public MeleeAttack(Actor self, AttackFrontal attack, in Target target, bool forceAttack, Color? targetLineColor, int searchRadius, int checkInterval,
			AttackSource source, bool hunting = false)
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
			groupWise = source != AttackSource.Default;
			autoTarget = source == AttackSource.AutoTarget;
			this.hunting = hunting;
			mobile = self.Trait<Mobile>();
			if (!groupWise && !hunting)
			{
				var direct = self.TraitOrDefault<PwOrderedArmament>();
				if (direct is not PwCenterArmament)
					orderedArmament = direct;

				newWorkerOrder = onActor && self.Info.HasTraitInfo<PwWorkerSpacingInfo>();
			}
			else if (groupWise && !forceAttack && !hunting && self.World.WorldActor.Info.HasTraitInfo<PwBriefingInfo>())
			{
				campaignScan = true;
				campaignWorker = self.Info.HasTraitInfo<PwWorkerPlacementInfo>();
				if (self.TraitOrDefault<PwCenterArmament>() is { } center)
					orderedArmament = center;
				else if (self.TraitOrDefault<PwRectangleArmament>() is { } rectangle && rectangle.UsesOrderedRange(target))
					orderedArmament = rectangle;
				else if (target.Type == TargetType.Actor && target.Actor.Info.HasTraitInfo<MobileInfo>()
					&& attack.GetMaximumRangeVersusTarget(target) < MeleeReach)
					ChildHasPriority = false;
			}
		}

		internal bool ReachesBlockedTarget(CPos cell, WPos position)
		{
			if (!campaignWorker || engaged == null || engaged.Location != cell || !engaged.Info.HasTraitInfo<MobileInfo>())
				return false;

			var target = Target.FromActor(engaged);
			return target.IsInRange(position, attack.GetMaximumRangeVersusTarget(target));
		}

		public override bool Tick(Actor self)
		{
			if (!ChildHasPriority && ChildActivity != null)
			{
				// A closer enemy can intercept a melee unit en route to a ranged defender.
				if (!IsCanceling && !ChildActivity.IsCanceling && engaged != null && ordered.IsValidFor(self)
					&& self.World.WorldTick % PwTime.TicksPerOriginal == 0
					&& !ordered.IsInRange(self.CenterPosition, attack.GetMaximumRangeVersusTarget(ordered))
					&& engaged.TraitOrDefault<AttackBase>() is { } victimAttack
					&& victimAttack.GetMaximumRangeVersusTarget(Target.FromActor(self)) >= MeleeReach)
				{
					var distance = (ordered.CenterPosition - self.CenterPosition).HorizontalLengthSquared;
					var next = self.World.FindActorsInCircle(self.CenterPosition, MeleeReach)
						.Where(IsEnemy(self))
						.Where(a => a != engaged && a.CurrentActivity is IMeleeEngagement other && other.Engaged == self
							&& (a.CenterPosition - self.CenterPosition).HorizontalLengthSquared < distance)
						.OrderBy(a => (a.CenterPosition - self.CenterPosition).HorizontalLengthSquared).ThenBy(a => a.ActorID)
						.Select(Target.FromActor)
						.FirstOrDefault(t => attack.ChooseArmamentsForTarget(t, false).Any() && !IsTaken(self, t) && CanFight(self, t));
					if (next.Type == TargetType.Actor)
					{
						ChildActivity.Cancel(self);
						ordered = next;
						engaged = null;
						attackedOrdered = false;
					}
				}

				if (!TickChild(self))
					return false;
			}

			if (IsCanceling)
				return true;

			if (!ordered.IsValidFor(self))
			{
				// The target is gone: on to the next of its group, if this was an attack on an enemy.
				var next = forceAttack || !onActor || !groupWise ? Target.Invalid : NextOfGroup(self);
				if (next.Type != TargetType.Actor)
					return true;

				// A blocked replacement may queue a fallback without setting engaged.
				engaged = null;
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
					(engaged.Info.HasTraitInfo<MobileInfo>() || engaged.Info.HasTraitInfo<AircraftInfo>()) &&
					!ordered.IsInRange(self.CenterPosition, range) &&
					PwRangedPursuit.TryCreate(self, ordered, range, ApproachPoint ?? ordered.CenterPosition, forceAttack, out var pursuit))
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
			// Only an independent scan can yield to the next order.
			var queued = autoTarget && self.CurrentActivity == this && NextActivity != null;
			var other = NearestReachableEnemy(self, queued);
			if (other.Type == TargetType.Actor)
				QueueAttack(self, other, false);
			else if (queued)
				return true;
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
			var armament = OrderedArmament(self, target, range);
			var contact = orderedArmament is PwRectangleArmament reach && reach.HasBounds(target) ? reach : armament;
			var inRange = IsInRange(self.CenterPosition, target, range, armament);
			var mobileTarget = target.Type == TargetType.Actor && target.Actor.Info.HasTraitInfo<MobileInfo>();
			var workerCycle = !groupWise && target == ordered && mobileTarget && armament is PwRectangleArmament
				&& self.Info.HasTraitInfo<PwWorkerSpacingInfo>();
			var structure = contact is PwRectangleArmament && target.Actor.Info.HasTraitInfo<BuildingInfo>();
			// Only the ordered target gets the direct-order stride.
			var closeGap = target == ordered && contact is PwRectangleArmament && inRange
				&& !IsInRange(self.CenterPosition, target, range, contact);
			// Test contact after each original walk frame. The cell path remains
			// the fallback when terrain, a blocker or a moving target interrupts pursuit.
			if (campaignScan && armament == null && range >= MeleeReach && mobileTarget && !inRange
				&& PwRangedPursuit.TryCreate(self, target, range, target.CenterPosition, force, out var pursuit))
				QueueChild(pursuit);
			else if ((!groupWise || campaignScan) && !hunting && range > WDist.Zero
				&& (mobileTarget && !inRange || (mobileTarget || structure) && closeGap)
				&& self.TraitOrDefault<IPwApproach>() is { } stride)
			{
				var victim = target;
				var center = victim.CenterPosition;
				var goal = structure ? victim.Positions.ClosestToIgnoringPath(self.CenterPosition) : center;
				// Workers ordered onto a friendly worker turn toward the clicked pixel.
				// Contact starts on the first full walk frame, regardless of world tick parity.
				var workerOrder = force && target == ordered && mobileTarget && victim.Actor.Owner == self.Owner &&
					ApproachPoint is WPos point && self.World.Map.CellContaining(point) == victim.Actor.Location &&
					self.Info.HasTraitInfo<PwWorkerSpacingInfo>() && victim.Actor.Info.HasTraitInfo<PwWorkerSpacingInfo>();
				if (workerOrder)
					goal = ApproachPoint.Value;

				bool StopApproach(Actor a)
				{
					if (!victim.IsValidFor(a) || IsInRange(a.CenterPosition, victim, range, contact))
						return true;

					// A crossing worker can still be reached from the original destination.
					return victim.CenterPosition != center && (!workerCycle || !victim.Actor.CanBeViewedByPlayer(a.Owner)
						|| !workerOrder && !contact.IsInOrderedRange(center, victim, range));
				}

				var approach = stride.Approach(goal, StopApproach, workerOrder ? victim.Actor : null);
				if (approach != null)
				{
					if (workerOrder)
						WorkerContactPhase = (self.World.WorldTick + 1) % PwTime.TicksPerOriginal;
					QueueChild(approach);
				}
			}

			if (target.Type == TargetType.Actor && range < MeleeReach && armament is not PwCenterArmament && !inRange)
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
				// Recheck reach after a worker stride before centering for a cell move.
				else if (campaignWorker && target.Actor.Info.HasTraitInfo<MobileInfo>() ||
					contact is PwRectangleArmament && !structure)
					QueueChild(new MoveToSide(self, target, range, targetLineColor));
				else if (!ReachesDiagonal(range) && target.Actor.Info.HasTraitInfo<BuildingInfo>())
					QueueChild(MoveToFootprint(self, target, range, targetLineColor));
				else
					QueueChild(mobile.MoveToTarget(self, target, targetLineColor: targetLineColor));
			}

			// An in-range direct order starts on the next full step. A cell-based
			// approach also needs a walk step; CHR pursuit handles its own timing.
			if (!groupWise && !hunting && range >= MeleeReach && target.Type == TargetType.Actor &&
				target.Actor.TraitOrDefault<Mobile>() is { } victimMobile &&
				!victimMobile.CurrentMovementTypes.HasMovementType(MovementType.Horizontal))
			{
				if (target.IsInRange(self.CenterPosition, range))
					QueueChild(new Wait(PwTime.TicksPerOriginal - 1));
				else if (self.TraitOrDefault<IPwApproach>() == null)
					QueueChild(new Wait(PwTime.Ticks(2) - 1));
			}

			// A stationary worker already in contact prepares on the first full step.
			if (newWorkerOrder && target == ordered && inRange && !closeGap && range < MeleeReach &&
				contact is PwRectangleArmament { IsReloading: false } &&
				(structure || target.Actor.TraitOrDefault<Mobile>() is { } stationary &&
					!stationary.CurrentMovementTypes.HasMovementType(MovementType.Horizontal)))
				QueueChild(new Wait(PwTime.TicksPerOriginal - 1));

			// Check the current victim, including group replacements and temporary
			// interceptors. Keep the original order while fighting a substitute.
			var foot = target == ordered ? contact as PwRectangleArmament : null;
			if (mobileTarget && !hunting && (groupWise && !forceAttack || target != ordered) &&
				self.TraitOrDefault<PwRectangleArmament>() is { } reachBounds && reachBounds.HasApproachBounds(target))
				foot = reachBounds;

			if (mobileTarget && armament == null && foot != null &&
				self.TraitOrDefault<IPwApproach>() is { } walk)
			{
				QueueChild(new FootAttack(self, target, foot, walk, force, targetLineColor, this));
				return;
			}

			QueueChild(armament != null
				? new PwOrderedArmament.OrderedAttack(self, target, armament, force, targetLineColor, workerCycle)
				: new Attack(self, target, true, force, targetLineColor));
		}

		// A victim can leave CHR contact while still inside the weapon's cell
		// range. Check contact even when the player repeats the order.
		sealed class FootAttack(Actor actor, in Target victim, PwRectangleArmament reach, IPwApproach stride,
			bool force, Color? color, MeleeAttack order)
			: PwOrderedArmament.OrderedAttack(actor, victim, reach, force, color, !order.groupWise && victim == order.ordered)
		{
			enum ApproachStep { Direct, Side, Finish, Path, Exhausted }
			ApproachStep step;
			WPos lastGoal = victim.CenterPosition;
			WPos corner;

			public override bool Tick(Actor self)
			{
				// Observe changes during child moves too, including a return to the same point.
				if (target.Type == TargetType.Actor && target.Actor.CanBeViewedByPlayer(self.Owner) && target.CenterPosition != lastGoal)
				{
					lastGoal = target.CenterPosition;
					step = ApproachStep.Direct;
				}

				return base.Tick(self);
			}

			protected override void DoAttack(Actor self, AttackFrontal attack, IEnumerable<Armament> armaments)
			{
				if (reach.HasBounds(target) && !reach.IsInOrderedRange(self.CenterPosition, target, reach.MaxRange()))
				{
					if (Approach(self) is { } walk)
						QueueChild(walk);
					else if (reach.FireDelay == 0)
					{
						// Retry the path without repeatedly going idle and acquiring
						// the same enemy. Let a better auto-target interrupt the wait.
						if (step == ApproachStep.Exhausted && target != order.ordered)
						{
							// Reconsider the original target after a blocked interception.
							order.ticksToCheck = order.checkInterval;
							Cancel(self, true);
						}
						else if (step == ApproachStep.Exhausted && WouldReacquire(self) && !BetterTarget(self))
						{
							var remaining = order.checkInterval;
							step = ApproachStep.Path;
							QueueChild(new WaitFor(() => --remaining <= 0 || step == ApproachStep.Direct ||
								!target.IsValidFor(self) || !target.Actor.CanBeViewedByPlayer(self.Owner) || !WouldReacquire(self)));
						}
						else
							Cancel(self, true);
					}

					return;
				}

				base.DoAttack(self, attack, armaments);
			}

			bool BetterTarget(Actor self)
			{
				if (!order.groupWise)
					return false;

				var scanner = self.Trait<AutoTarget>();
				var next = scanner.ScanForTarget(self, scanner.AllowMove, scanner.Info.AllowTurning, ignoreScanInterval: true);
				return next.Type == TargetType.Actor && next.Actor != target.Actor;
			}

			// AttackMove rescans as soon as its child ends, even inside Patrol
			// or Hunt. Only a root attack can yield directly to the queued order.
			bool WouldReacquire(Actor self) =>
				(self.CurrentActivity.NextActivity == null || order.groupWise && self.CurrentActivity != order) &&
				self.TraitOrDefault<AutoTarget>() is { IsTraitDisabled: false, Info.ScanOnIdle: true, Stance: >= UnitStance.Defend } &&
				self.Owner.RelationshipWith(target.Actor.Owner) == PlayerRelationship.Enemy;

			Activity Approach(Actor self)
			{
				var goal = target.CenterPosition;
				bool Stop(Actor a) => !target.IsValidFor(a) || !target.Actor.CanBeViewedByPlayer(a.Owner) ||
					reach.IsInOrderedRange(a.CenterPosition, target, reach.MaxRange());

				if (step == ApproachStep.Direct)
				{
					// Keep walking while a moving victim stays on the same bearing.
					var walk = stride.Approach(goal, a => Stop(a) || target.CenterPosition != goal &&
						PwGroundStride.Heading(a.CenterPosition, goal) != PwGroundStride.Heading(a.CenterPosition, target.CenterPosition));

					// StandToStrike may still be holding the previous swing.
					if (walk == null && reach.FireDelay != 0)
						return null;

					// A hovering target can stand on water. Even without a direct
					// stride to its cell, a bank can be within striking distance.
					step = ApproachStep.Side;
					if (walk != null)
						return walk;
				}

				// Take a short turn if possible. A blocked corner can still have
				// a reachable attack cell on the far side of the target.
				bool Changed(Actor a) => Stop(a) || target.CenterPosition != goal;
				if (step == ApproachStep.Side && Turn(self, Changed) is { } turn)
				{
					step = ApproachStep.Finish;
					return turn;
				}

				if (step == ApproachStep.Finish)
				{
					step = ApproachStep.Path;
					if (stride.Approach(corner, Changed) is { } finish)
						return finish;
				}

				if (step == ApproachStep.Exhausted)
					return null;

				step = ApproachStep.Exhausted;
				// Attack already draws the line to the victim.
				return new MoveToRectangle(self, target, reach, null, reach.MaxRange());
			}

			Activity Turn(Actor self, Func<Actor, bool> changed)
			{
				var origin = self.Location;
				if ((origin - target.Actor.Location).LengthSquared != 1)
					return null;

				var mobile = self.Trait<Mobile>();
				foreach (var cell in RectangleCells(self, mobile, reach.Origins(target), BlockedByActor.All))
				{
					var center = self.World.Map.CenterOfCell(cell);
					if ((cell - origin).LengthSquared != 2 || (cell - target.Actor.Location).LengthSquared != 1 ||
						!target.IsInRange(center, reach.MaxRange()))
						continue;

					var pos = self.CenterPosition;
					var waypoint = origin.X == target.Actor.Location.X
						? new WPos(center.X, pos.Y, pos.Z) : new WPos(pos.X, center.Y, pos.Z);
					if (stride.Approach(waypoint, a => a.Location != origin || changed(a)) is { } turn)
					{
						corner = center;
						return turn;
					}
				}

				return null;
			}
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

		PwOrderedArmament OrderedArmament(Actor self, in Target target, WDist range)
		{
			if (range <= WDist.Zero)
				return null;

			if (orderedArmament != null && target == ordered && orderedArmament.UsesOrderedRange(target))
				return orderedArmament;

			// Guard and attack-move can pick a new opponent. Check that pair's CHR bounds
			// before choosing an approach or starting a swing, including diagonal contact.
			if (groupWise && !forceAttack && !hunting && target.Type == TargetType.Actor &&
				target.Actor.Info.HasTraitInfo<MobileInfo>() && self.TraitOrDefault<PwRectangleArmament>() is { } rectangle &&
				rectangle.UsesOrderedRange(target))
				return rectangle;

			return null;
		}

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

		sealed class MoveToRectangle(Actor actor, in Target target, PwRectangleArmament armament, Color? color, WDist? weaponRange = null)
			: MoveAdjacentTo(actor, target, targetLineColor: color)
		{
			bool HasRectangle => weaponRange.HasValue ? armament.HasBounds(Target) : armament.UsesOrderedRange(Target);
			bool InWeaponRange(WPos position) => !weaponRange.HasValue || Target.IsInRange(position, weaponRange.Value);

			protected override bool ShouldStop(Actor self)
			{
				if (!HasRectangle)
					return true;

				// A cancelled cell move still finishes its current step. Passing through
				// contact on the way to an unusable side cell must not end the detour.
				var area = armament.Origins(Target);
				bool InReach(WPos position) => PwRectangleArmament.InBounds(area, position) && InWeaponRange(position);
				return InReach(self.CenterPosition) && (!weaponRange.HasValue || InReach(self.World.Map.CenterOfCell(Mobile.ToCell)))
					&& Mobile.CanStayInCell(self.Location) && Mobile.CanInteractWithGroundLayer(self);
			}

			protected override (bool AlreadyAtDestination, List<CPos> Path) CalculatePathToTarget(Actor self, BlockedByActor check)
			{
				if (!HasRectangle)
					return (false, PathFinder.NoPath);

				if (searchCellsTick != self.World.WorldTick)
				{
					searchCellsTick = self.World.WorldTick;
					SearchCells.Clear();
					SearchCells.AddRange(RectangleCells(self, Mobile, armament.Origins(Target), BlockedByActor.All));
					if (weaponRange.HasValue)
						SearchCells.RemoveAll(c => !InWeaponRange(self.World.Map.CenterOfCell(c)));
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
			// A ranged attacker does not occupy a melee contact cell.
			if (campaignScan && attack.GetMaximumRangeVersusTarget(target) >= MeleeReach)
				return false;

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
			// Only an immediate repeat on the same actor generation keeps the
			// previous step. A wait or another order starts a new approach.
			if (NextActivity is MeleeAttack { newWorkerOrder: true } next && engaged == next.ordered.Actor && ordered == next.ordered)
				next.newWorkerOrder = false;

			engaged = null;
		}

		// The nearest enemy combatant (to this unit) within searchRadius of where the target was, that it can attack.
		Target NextOfGroup(Actor self)
		{
			var position = self.CenterPosition;
			var next = self.World.FindActorsInCircle(lastTargetPosition, WDist.FromCells(searchRadius))
				.Where(IsEnemy(self))
				.OrderBy(a => (a.CenterPosition - position).LengthSquared).ThenBy(a => a.ActorID)
				.Select(Target.FromActor)
				.FirstOrDefault(t => attack.ChooseArmamentsForTarget(t, false).Any());

			// A defeated defender may leave a building closest to the last contact.
			// Check the attacker's own sight for surviving defenders before switching to it.
			if (campaignScan && next.Type == TargetType.Actor && next.Actor.Info.HasTraitInfo<BuildingInfo>()
				&& self.TraitOrDefault<AutoTarget>() is { IsTraitDisabled: false } scanner)
			{
				var candidate = scanner.ScanForTarget(self, true, true, ignoreScanInterval: true);
				if (candidate.Type == TargetType.Actor
					&& attack.ChooseArmamentsForTarget(candidate, false).Any())
					return candidate;
			}

			return next;
		}

		static Func<Actor, bool> IsEnemy(Actor self) => a => !a.IsDead && a.IsInWorld && !a.Owner.NonCombatant
			&& self.Owner.RelationshipWith(a.Owner) == PlayerRelationship.Enemy && a.CanBeViewedByPlayer(self.Owner);

		Target NearestReachableEnemy(Actor self, bool requirePath)
		{
			var position = self.CenterPosition;
			return self.World.FindActorsInCircle(position, WDist.FromCells(searchRadius))
				.Where(a => a != ordered.Actor && IsEnemy(self)(a))
				.OrderBy(a => (a.CenterPosition - position).LengthSquared).ThenBy(a => a.ActorID)
				.Select(Target.FromActor)
				.FirstOrDefault(t => attack.ChooseArmamentsForTarget(t, false).Any() && CanFight(self, t, requirePath));
		}

		// Already in reach of it, or a free cell in reach of it exists.
		bool CanFight(Actor self, in Target t, bool requirePath = false)
		{
			var range = attack.GetMaximumRangeVersusTarget(t);
			var armament = OrderedArmament(self, t, range);
			if (IsInRange(self.CenterPosition, t, range, armament))
				return true;

			var cells = armament is PwRectangleArmament rectangle
				? RectangleCells(self, mobile, rectangle.Origins(t), BlockedByActor.All)
				: AttackCells(self, t, range);

			// A free cell inside a ring of stationary units can keep the same
			// fallback restarting forever. Check the route before delaying an order.
			return requirePath
				? mobile.PathFinder.FindPathToTargetCells(self, self.Location, cells, BlockedByActor.Stationary).Count != 0
				: cells.Any();
		}

		IEnumerable<CPos> AttackCells(Actor self, Target t, WDist range)
		{
			// Around each targetable position, not only the centre: a building is targetable at every cell it covers
			// (^Building HitShape), and the cells within reach of a 6x4 main building's centre are its own but for five
			// along one side; once those were taken, the rest of the attackers counted it as surrounded.
			var map = self.World.Map;
			var radius = (range.Length + 1023) / 1024;
			var seen = new HashSet<CPos>();
			foreach (var position in t.Positions)
				foreach (var cell in map.FindTilesInCircle(map.CellContaining(position), radius))
					if (seen.Add(cell) && mobile.CanStayInCell(cell) && mobile.CanEnterCell(cell) && t.IsInRange(map.CenterOfCell(cell), range))
						yield return cell;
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
