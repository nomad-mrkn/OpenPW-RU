#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * either version 3 of the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Linq;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Uses the original distance comparator for the Devil's direct attacks on ground units.")]
	public sealed class PwDevilArmamentInfo : ArmamentInfo
	{
		public override object Create(ActorInitializer init) => new PwDevilArmament(init.Self, this);
	}

	public sealed class PwDevilArmament(Actor self, PwDevilArmamentInfo info) : PwOrderedArmament(self, info)
	{
		const int WDistPerPixel = 32;

		internal override bool UsesOrderedRange(in Target target) => target.Type == TargetType.Actor
			&& target.Actor.Info.HasTraitInfo<MobileInfo>() && target.Actor.GetEnabledTargetTypes().Contains("Ground");

		internal override bool IsInOrderedRange(WPos origin, in Target target, WDist range)
		{
			var delta = target.CenterPosition - origin;
			var x = Math.Abs(delta.X);
			var y = Math.Abs(delta.Y);

			// Pw.exe 0x459510: longer axis plus the integer quarter of the shorter axis in original pixels.
			return Math.Max(x, y) + Math.Min(x, y) / (4 * WDistPerPixel) * WDistPerPixel <= range.Length;
		}
	}

	[Desc("Measure mobile target range between the original hit rectangle centres.")]
	public sealed class PwCenterArmamentInfo : ArmamentInfo
	{
		public override object Create(ActorInitializer init) => new PwCenterArmament(init.Self, this);
	}

	public sealed class PwCenterArmament(Actor self, PwCenterArmamentInfo info) : PwOrderedArmament(self, info)
	{
		readonly Actor source = self;

		internal override bool UsesOrderedRange(in Target target) =>
			target.Type == TargetType.Actor && target.Actor.Info.HasTraitInfo<MobileInfo>();

		internal override bool IsInOrderedRange(WPos origin, in Target target, WDist range)
		{
			var geometry = source.World.WorldActor.Trait<PwSplashGeometry>();
			return geometry.Distance(target.Actor, geometry.Center(source, origin)) * PwSplashGeometry.Pixel <= range.Length;
		}
	}

	public abstract class PwOrderedArmament(Actor self, ArmamentInfo info) : Armament(self, info)
	{
		WDist? orderedRange;

		public override WDist MaxRange() => orderedRange ?? PwArmament.BonusRange(self, Weapon) ?? base.MaxRange();

		internal abstract bool UsesOrderedRange(in Target target);
		internal abstract bool IsInOrderedRange(WPos origin, in Target target, WDist range);

		internal class OrderedAttack(Actor self, in Target target, PwOrderedArmament armament, bool forceAttack, Color? targetLineColor,
			bool finishCycle, bool allowMovement = true)
			: Attack(self, target, allowMovement, forceAttack, targetLineColor)
		{
			readonly bool forced = forceAttack;
			readonly bool stationary = !allowMovement;
			bool recovering;
			bool waiting;
			bool chasing;

			public override bool Tick(Actor self)
			{
				// Only wait for a swing started by this order. Keep the engine's
				// cancellation, visibility and weapon checks active during recovery.
				var ready = finishCycle && armament.FireDelay == 0;
				waiting = false;
				var done = base.Tick(self);
				if (ready)
					recovering = armament.FireDelay > 0;

				return done && !waiting;
			}

			protected override AttackStatus TickAttack(Actor self, AttackFrontal attack)
			{
				// OPW-46i 51, 54 and 3-cross0 leave state 29 only at a cycle boundary.
				if (recovering && armament.FireDelay > 0 && !armament.IsTraitDisabled && target.IsValidFor(self))
				{
					waiting = true;
					return AttackStatus.Attacking;
				}

				var range = armament.MaxRange();
				// Resume from the strike position rather than snapping back to
				// the cell path. A blocked stride falls through to normal routing.
				if (recovering && armament.FireDelay == 0 && armament is PwRectangleArmament rectangle
					&& rectangle.HasBounds(target) && !rectangle.IsInOrderedRange(self.CenterPosition, target, range)
					&& self.TraitOrDefault<IPwApproach>() is { } stride)
				{
					var goal = target.CenterPosition;
					// OPW-46i 51/54 follow a friendly worker past the original
					// destination. Keep ordinary enemy and group routing intact.
					var pursuit = forced && rectangle.HasApproachBounds(target) && target.Actor.Owner == self.Owner
						&& target.Actor.Info.HasTraitInfo<PwWorkerSpacingInfo>();
					var walk = stride.Approach(goal, a => !target.IsValidFor(a) || !rectangle.HasBounds(target)
						|| !target.Actor.CanBeViewedByPlayer(a.Owner) || rectangle.IsInOrderedRange(a.CenterPosition, target, range)
						|| !pursuit && !rectangle.IsInOrderedRange(goal, target, range), pursuit ? target.Actor : null, afterStrike: pursuit);
					if (walk != null)
					{
						chasing = pursuit;
						QueueChild(walk);
						waiting = true;
						return AttackStatus.NeedsToMove;
					}
				}

				// In 54 the next swing starts at (38, -34) pixels. Allow CHR
				// contact outside the cell range only as this pursuit finishes.
				var contact = chasing && armament is PwRectangleArmament foot && foot.HasApproachBounds(target)
					&& foot.IsInOrderedRange(self.CenterPosition, target, range);
				chasing = false;
				if (!contact && !armament.UsesOrderedRange(target) &&
					(!stationary || armament is not PwRectangleArmament held || !held.UsesHoldContact(self, target)))
					return base.TickAttack(self, attack);

				var origin = self.CenterPosition;
				var inRange = armament.IsInOrderedRange(origin, target, range);
				if (inRange == target.IsInRange(origin, range))
					return base.TickAttack(self, attack);

				// Adapt the engine's Euclidean checks for this target and tick. Attack and CheckFire
				// still handle facing, target validity, reload and impact using the real actor target.
				var distanceSquared = target.Positions.Min(p => (p - origin).HorizontalLengthSquared);
				var inclusiveDistance = (int)Exts.ISqrt(distanceSquared, Exts.ISqrtRoundMode.Ceiling);
				armament.orderedRange = new WDist(inRange ? inclusiveDistance : inclusiveDistance - 1);
				try
				{
					return base.TickAttack(self, attack);
				}
				finally
				{
					armament.orderedRange = null;
				}
			}
		}
	}
}
