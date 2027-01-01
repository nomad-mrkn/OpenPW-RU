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
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("AttackFrontal for melee units: a unit that cannot get next to its target, because others hold every cell in",
		"reach of it, fights the nearest enemy it can reach instead of standing behind them, then returns to its target.")]
	public class PwMeleeAttackInfo : AttackFrontalInfo
	{
		[Desc("How far, in cells, a blocked unit looks for another enemy.")]
		public readonly int SearchRadius = 6;

		[Desc("Ticks between checks of whether the target can be reached.")]
		public readonly int CheckInterval = PwTime.Ticks(15);

		[Desc("Pixel distance from a targetable building cell at which a melee swing can start during approach.")]
		public readonly int StructureReach = 0;

		[Desc("On Hold, also scan for mobile rectangle contacts out to PwHunter.Radius (1024 world units per cell).")]
		public readonly bool ExtendHoldSearch = false;

		public override object Create(ActorInitializer init) { return new PwMeleeAttack(init.Self, this); }
	}

	public class PwMeleeAttack : AttackFrontal, IRangeModifier, IAdditionalStationaryTargets, IStationaryTargetRanking
	{
		readonly PwMeleeAttackInfo info;
		int approachModifier = 100;

		int IRangeModifier.GetRangeModifier() => approachModifier;

		internal bool HasStructureReach => info.StructureReach > 0;

		internal void StrikeOnApproach(Actor self, in Target target, WDist range)
		{
			var reach = info.StructureReach * PwSplashGeometry.Pixel;
			if (range.Length <= 0 || !target.IsValidFor(self) || !target.IsInRange(self.CenterPosition, new WDist(reach)))
				return;

			// Only this swing can use the outer edge. Keep normal targeting, facing, cooldowns and weapon checks.
			approachModifier = Math.Max(100, (100 * reach + range.Length - 1) / range.Length);
			try
			{
				DoAttack(self, target);
			}
			finally
			{
				approachModifier = 100;
			}
		}

		public PwMeleeAttack(Actor self, PwMeleeAttackInfo info)
			: base(self, info)
		{
			this.info = info;
		}

		IEnumerable<Actor> IAdditionalStationaryTargets.AdditionalStationaryTargets(Actor self, WDist range)
		{
			if (!info.ExtendHoldSearch || !PwHold.IsHolding(self) ||
				self.Info.TraitInfoOrDefault<PwHunterInfo>() is not { } hunter ||
				self.TraitOrDefault<PwRectangleArmament>() is not { } reach)
				yield break;

			// The original idle scan and Hunt share CHR 0x19c. Keep the normal
			// candidates and add only contacts outside the engine's circle.
			var origin = self.CenterPosition;
			var radius = hunter.Radius.Length / PwSplashGeometry.Pixel;
			var extent = hunter.Radius.Length + PwSplashGeometry.Pixel - 1;
			var box = new WVec(extent, extent, 0);
			foreach (var actor in self.World.ActorMap.ActorsInBox(origin - box, origin + box))
			{
				var delta = actor.CenterPosition - origin;
				if (delta.HorizontalLengthSquared <= range.LengthSquared || PwHunter.OriginalDistance(delta) > radius)
					continue;

				var target = Target.FromActor(actor);
				if (reach.UsesHoldContact(self, target) && reach.IsInOrderedRange(origin, target, reach.MaxRange()))
					yield return actor;
			}
		}

		Target IStationaryTargetRanking.ResolveStationaryTie(Actor self, in Target current, in Target candidate)
		{
			if (current.Type != TargetType.Actor || candidate.Type != TargetType.Actor ||
				current.Actor.Info != candidate.Actor.Info || current.Actor.Owner != candidate.Actor.Owner ||
				!current.Actor.Info.HasTraitInfo<MobileInfo>() || current.Actor.Info.HasTraitInfo<CloakInfo>() ||
				StationaryReach(self, current)?.UsesHoldContact(self, current) != true)
				return Target.Invalid;

			// 0x458ceb adds the quarter left in ECX by 0x459510 a second time.
			// At equal scores the last entry in the newest-first list wins.
			static int Score(WVec delta)
			{
				var x = Math.Abs(delta.X) / PwSplashGeometry.Pixel;
				var y = Math.Abs(delta.Y) / PwSplashGeometry.Pixel;
				return Math.Max(x, y) + 2 * (Math.Min(x, y) / 4);
			}

			var origin = self.CenterPosition;
			var best = Score(current.CenterPosition - origin);
			var next = Score(candidate.CenterPosition - origin);
			return next < best || (next == best && candidate.Actor.ActorID < current.Actor.ActorID) ? candidate : current;
		}

		internal static PwRectangleArmament StationaryReach(Actor self, in Target target)
		{
			if (target.Type != TargetType.Actor || !self.Info.HasTraitInfo<MobileInfo>())
				return null;

			var reach = self.TraitOrDefault<PwRectangleArmament>();
			// A stationary swing needs contact for both foot and rectangle-only weapons.
			if (!target.Actor.Info.HasTraitInfo<MobileInfo>())
				return reach?.UsesHoldContact(self, target) == true ? reach : null;

			return reach != null && reach.HasBounds(target) ? reach : null;
		}

		// A target may move after the scan. Retaliation can also bypass the scan entirely.
		sealed class StationaryAttack(Actor actor, in Target victim, PwRectangleArmament reach, Color? color)
			: OpenRA.Mods.Common.Activities.Attack(actor, victim, false, false, color)
		{
			protected override AttackStatus TickAttack(Actor self, AttackFrontal attack)
			{
				if (reach.HasBounds(target) && !reach.IsInOrderedRange(self.CenterPosition, target, reach.MaxRange()))
					return AttackStatus.UnableToAttack;

				return base.TickAttack(self, attack);
			}
		}

		public override Activity GetAttackActivity(
			Actor self, AttackSource source, in Target newTarget, bool allowMove, bool forceAttack, Color? targetLineColor = null)
		{
			if (!allowMove && !forceAttack && StationaryReach(self, newTarget) is { } reach)
			{
				if (reach.UsesHoldContact(self, newTarget))
					return new PwOrderedArmament.OrderedAttack(self, newTarget, reach, false, targetLineColor,
						finishCycle: false, allowMovement: false);

				var stationary = new StationaryAttack(self, newTarget, reach, targetLineColor);

				// ReturnFire reacts only while idle. A missed contact must not
				// prevent retaliation against a second attacker on the same tick.
				if (source == AttackSource.AutoTarget && self.IsIdle && self.TraitOrDefault<AutoTarget>()?.Stance == UnitStance.ReturnFire &&
					!reach.IsInOrderedRange(self.CenterPosition, newTarget, reach.MaxRange()))
					stationary.Cancel(self);

				return stationary;
			}

			if (!allowMove || !self.Info.HasTraitInfo<MobileInfo>())
				return base.GetAttackActivity(self, source, newTarget, allowMove, forceAttack, targetLineColor);

			// The group behaviour (spreading over the target's group, going on to it) is for the Attack command and the units'
			// own targeting; a player's direct order on a unit (right click, source Default) is for that unit alone.
			var target = newTarget;
			if (source == AttackSource.AutoTarget && !forceAttack && target.Type == TargetType.Actor
				&& target.Actor.Info.HasTraitInfo<BuildingInfo>() && self.World.WorldActor.Info.HasTraitInfo<PwBriefingInfo>())
				target = NearestFootprint(self, target);

			return new MeleeAttack(self, this, target, forceAttack, targetLineColor, info.SearchRadius, info.CheckInterval, source);
		}

		// Keep the chosen owner and building type. For adjacent copies, measure the
		// distance to the closest targetable tile, including for ranged attacks.
		Target NearestFootprint(Actor self, Target selected)
		{
			var range = self.TraitOrDefault<AutoTarget>()?.Info.ScanRadius ?? 0;
			if (range <= 0)
				return selected;

			// The campaign prefers defenders to buildings. A circular scan misses
			// contacts near the diagonals of the original pixel distance test.
			if (self.Info.HasTraitInfo<PwGroundStrideInfo>() && GetMaximumRangeVersusTarget(selected) >= WDist.FromCells(2))
			{
				var radius = WDist.FromCells(range).Length;
				var box = new WVec(radius, radius, 0);
				var pos = self.CenterPosition;
				var defender = self.World.ActorMap.ActorsInBox(pos - box, pos + box)
					.Where(a => a.Owner == selected.Actor.Owner && a.IsInWorld && !a.IsDead && a.Info.HasTraitInfo<MobileInfo>()
						&& a.CanBeViewedByPlayer(self.Owner) && !a.TraitsImplementing<IDisableEnemyAutoTarget>().Any(t => t.DisableEnemyAutoTarget(a, self)))
					.Select(a => (Actor: a, Distance: PwHunter.OriginalDistance(a.CenterPosition - pos)))
					.Where(p => p.Distance <= radius / PwSplashGeometry.Pixel)
					.OrderBy(p => p.Distance).ThenBy(p => p.Actor.ActorID)
					.Select(p => Target.FromActor(p.Actor))
					.FirstOrDefault(t => t.IsValidFor(self) && HasAnyValidWeapons(t));
				if (defender.Type == TargetType.Actor)
					return defender;
			}

			int Distance(Target t) => t.Positions.Min(p => PwHunter.OriginalDistance(p - self.CenterPosition));
			var best = Distance(selected);
			foreach (var unit in self.World.FindActorsInCircle(self.CenterPosition, WDist.FromCells(range)))
			{
				if (unit.Info != selected.Actor.Info || unit.Owner != selected.Actor.Owner || unit.IsDead
					|| !unit.CanBeViewedByPlayer(self.Owner) || unit.TraitsImplementing<IDisableEnemyAutoTarget>().Any(t => t.DisableEnemyAutoTarget(unit, self)))
					continue;

				var candidate = Target.FromActor(unit);
				if (!candidate.IsValidFor(self) || !HasAnyValidWeapons(candidate))
					continue;

				var distance = Distance(candidate);
				if (distance < best)
				{
					best = distance;
					selected = candidate;
				}
			}

			return selected;
		}

		internal Activity Hunt(Actor self, in Target target) =>
			new MeleeAttack(self, this, target, false, null, info.SearchRadius, info.CheckInterval, AttackSource.Default, hunting: true);
	}
}
