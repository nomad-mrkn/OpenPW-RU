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
using OpenRA.GameRules;
using OpenRA.Graphics;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Effects;
using OpenRA.Mods.Common.Projectiles;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Warheads;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Traits.Render;
using OpenRA.Traits;
using Util = OpenRA.Mods.Common.Util;

namespace OpenRA.Mods.Pw.Projectiles
{
	[Desc("A Primitive Wars bullet with the original target-tracking, path-piercing, and fixed-endpoint modes.")]
	public class PwBulletInfo : BulletInfo, IRulesetLoaded<WeaponInfo>
	{
		[Desc("Original projectile behavior: 0 for fixed endpoint, 2 for target tracking, or 4 for path piercing.")]
		public readonly int Mode = 2;

		[Desc("Advance in the original two-pixel steps, measured on the longer horizontal axis.")]
		public readonly bool PixelSteps = false;

		[Desc("Finish a fixed-endpoint shot in its first two-pixel batch, as for a zero step count in the weapon record.")]
		public readonly bool CompleteOnFirstUpdate = false;

		[Desc("World ticks from projectile creation to the first two-pixel batch.")]
		public readonly int LaunchDelay = PwTime.TicksPerOriginal;

		[Desc("Draw the moving projectile using the original RGB565 brightening table (mode 4).")]
		public readonly bool Glow = false;

		[Desc("Flight sprite adjustment from the projectile point in original pixels.")]
		public readonly int2 FlightOffset = int2.Zero;

		public override IProjectile Create(ProjectileArgs args) { return new PwBullet(this, args); }

		void IRulesetLoaded<WeaponInfo>.RulesetLoaded(Ruleset rules, WeaponInfo weapon)
		{
			if (Mode != 0 && Mode != 2 && Mode != 4)
				throw new YamlException("PwBullet Mode must be 0, 2, or 4.");

			if (CompleteOnFirstUpdate && (!PixelSteps || Mode != 0))
				throw new YamlException("CompleteOnFirstUpdate requires PixelSteps and Mode 0.");

			if (PixelSteps && (LaunchDelay < 0 || Speed.Length != 1 || Speed[0].Length <= 0 || LaunchAngle.Length != 1 ||
				PwTime.Ticks(Speed[0].Length) % (2 * PwSplashGeometry.Pixel) != 0))
				throw new YamlException("PixelSteps requires a constant launch angle and a whole number of two-pixel steps per original tick.");
		}
	}

	public class PwBullet : Bullet
	{
		const int MaxPiercedActors = 16;
		const int PathStep = 64;
		const int ActorSearchPadding = 1024;

		readonly PwBulletInfo info;
		internal Actor Shooter => Args.SourceActor;
		readonly PwSplashGeometry geometry;
		readonly HashSet<Actor> hitActors = [];
		WVec targetOffset;
		readonly MeleeAttack launchOrder;

		// The original hands a tracking shot without splash straight to its target (Pw.exe 0x4770f7 passes the target
		// to the damage routine 0x457d4b): no one beside it is hurt. With splash, the damage spreads around it.
		readonly bool splash;

		// Fired at a unit (mode 2): if it is gone when the shot arrives, a shot without splash hurts no one (Pw.exe
		// 0x477107 skips the damage for a dead target).
		bool tracking;

		bool exploded;

		[VerifySync]
		int flightTicks;

		public PwBullet(PwBulletInfo info, ProjectileArgs args)
			: base(info, PrepareShot(info, args))
		{
			this.info = info;
			geometry = args.SourceActor.World.WorldActor.Trait<PwSplashGeometry>();
			flightTicks = -info.LaunchDelay - ApproachTicks(info, args);
			splash = HasSplash(args.Weapon);
			if (info.PixelSteps && (info.Mode == 4 || (info.Mode == 2 && !splash))
				&& args.SourceActor.CurrentActivity is MeleeAttack { CampaignScan: true } order)
				launchOrder = order;

			tracking = info.Mode == 2 && (args.GuidedTarget.Type == TargetType.Actor ||
				!splash && PwHiddenActors.IsHidden(args.GuidedTarget));
			if (tracking)
				targetOffset = target - args.GuidedTarget.Actor.CenterPosition;
		}

		internal static bool HasSplash(WeaponInfo weapon) =>
			weapon.Warheads.Any(w => w is SpreadDamageWarhead s && !s.Range.IsDefaultOrEmpty);

		static int ApproachTicks(PwBulletInfo info, ProjectileArgs args)
		{
			// OpenRA accepts a shot if a footprint cell is in range. For a tracking shot the original
			// closes to centre range first. Charge that movement time, less the saved flight batches.
			if (!info.PixelSteps || info.Mode != 2 || args.GuidedTarget.Type != TargetType.Actor ||
				!args.GuidedTarget.Actor.Info.HasTraitInfo<BuildingInfo>())
				return 0;

			var speed = args.SourceActor.Info.TraitInfoOrDefault<MobileInfo>()?.Speed
				?? args.SourceActor.Info.TraitInfoOrDefault<AircraftInfo>()?.Speed ?? 0;
			var range = Util.ApplyPercentageModifiers(args.Weapon.Range.Length, args.RangeModifiers ?? Array.Empty<int>());
			var delta = args.GuidedTarget.CenterPosition - args.SourceActor.CenterPosition;
			var outside = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) - range;
			if (speed <= 0 || outside <= PwSplashGeometry.Pixel)
				return 0;

			var stride = PwTime.Ticks(speed);
			var move = (outside - PwSplashGeometry.Pixel + stride - 1) / stride;
			var flight = args.PassiveTarget - args.Source;
			var span = Math.Max(Math.Abs(flight.X), Math.Abs(flight.Y));
			var batch = PwTime.Ticks(info.Speed[0].Length);
			var saved = span / batch - Math.Max(0, span - outside) / batch;
			return PwTime.Ticks(Math.Max(0, move - saved));
		}

		static ProjectileArgs PrepareShot(PwBulletInfo info, ProjectileArgs args)
		{
			if (info.PixelSteps)
			{
				// Armament captured PassiveTarget before the fire delay. Pw.exe 0x47ac00
				// samples both the muzzle and the target rectangle once, at launch.
				var geometry = args.SourceActor.World.WorldActor.Trait<PwSplashGeometry>();
				var origin = args.CurrentSource?.Invoke() ?? args.Source;
				if (info.Mode == 0 && args.GuidedTarget.Type == TargetType.Actor &&
					args.GuidedTarget.Actor.Info.HasTraitInfo<BuildingInfo>() &&
					args.SourceActor.TraitOrDefault<PwMeleeAttack>() is { HasStructureReach: true })
				{
					var order = args.SourceActor.CurrentActivity?.ActivitiesImplementing<IMeleeEngagement>()
						.FirstOrDefault(m => m.Engaged == args.GuidedTarget.Actor);
					origin = order?.StructureContact(args.Source) ?? args.Source;
				}

				var aim = args.GuidedTarget.Type == TargetType.Actor ? args.GuidedTarget.CenterPosition : args.PassiveTarget;
				if (info.Mode == 2 && PwHiddenActors.IsHidden(args.GuidedTarget) && !HasSplash(args.Weapon))
					aim = args.GuidedTarget.Actor.CenterPosition;
				var center = info.Mode == 4
					? geometry.PiercingCenter(args.GuidedTarget.Actor, aim)
					: geometry.Center(args.GuidedTarget.Actor, aim);
				var start = geometry.Origin(args.SourceActor, origin, center) * PwSplashGeometry.Pixel;
				var end = center * PwSplashGeometry.Pixel;
				args.Source = new WPos(start.X, start.Y, origin.Z);
				args.PassiveTarget = new WPos(end.X, end.Y, aim.Z);
			}

			if (info.Mode != 4)
				return args;

			var direction = args.PassiveTarget - args.Source;
			// A pixel step consumes two pixels on the major axis, including diagonal shots.
			var horizontalLength = info.PixelSteps
				? Math.Max(Math.Abs(direction.X), Math.Abs(direction.Y))
				: direction.HorizontalLength;
			var range = Util.ApplyPercentageModifiers(args.Weapon.Range.Length, args.RangeModifiers ?? Array.Empty<int>());
			if (horizontalLength == 0 || horizontalLength >= range)
				return args;

			args.PassiveTarget = args.Source + new WVec(
				(int)((long)direction.X * range / horizontalLength),
				(int)((long)direction.Y * range / horizontalLength),
				(int)((long)direction.Z * range / horizontalLength));
			return args;
		}

		public override IEnumerable<IRenderable> Render(WorldRenderer wr)
		{
			if (!info.Glow)
				return base.Render(wr);

			var world = Args.SourceActor.World;
			if (Animation == null || (info.PixelSteps && flightTicks <= 0) || world.FogObscures(pos))
				return SpriteRenderable.None;

			var sequence = Animation.CurrentSequence;
			return [PwDamageRenderable.FromSprite(world, Animation.Image, pos, sequence.Scale, info.FlightOffset, zOffset: sequence.ZOffset)];
		}

		public override void Tick(World world)
		{
			var previous = target;
			if (info.Mode == 2 && Args.GuidedTarget.Type == TargetType.Actor)
				target = Args.GuidedTarget.Actor.CenterPosition + targetOffset;

			if (info.PixelSteps)
			{
				// A whole flight stride runs before projectiles in the port.
				// Sample travel against the pre-stride center, but keep the
				// current target for impact, including death and miss checks.
				var preStride = tracking && Args.GuidedTarget.Type == TargetType.Actor &&
					Args.GuidedTarget.Actor.TraitOrDefault<PwAirStride>() is { Striding: true };
				TickPixelSteps(world, preStride ? previous : target);
				return;
			}

			if (info.Mode != 4)
			{
				base.Tick(world);
				return;
			}

			var from = pos;
			exploded = false;
			base.Tick(world);

			if (!exploded)
				CheckPath(world, from, pos);
		}

		// A campaign unit can lose its target during windup and select another
		// before releasing the shot. Target changes end when the first batch moves.
		void UpdateLaunchTarget()
		{
			var actor = Args.SourceActor;
			if (actor.IsDead || !actor.IsInWorld || launchOrder != actor.CurrentActivity
				|| launchOrder.IsCanceling || Args.GuidedTarget.Actor is not { IsDead: true }
				|| ((IMeleeEngagement)launchOrder).Engaged is not { IsDead: false, IsInWorld: true } next
				|| !next.CanBeViewedByPlayer(actor.Owner) || actor.Owner.RelationshipWith(next.Owner) != PlayerRelationship.Enemy)
				return;

			var candidate = Target.FromActor(next);
			var range = new WDist(Util.ApplyPercentageModifiers(Args.Weapon.Range.Length, Args.RangeModifiers ?? Array.Empty<int>()));
			if (!candidate.IsValidFor(actor) || !Args.Weapon.IsValidAgainst(candidate, actor.World, actor)
				|| !candidate.IsInRange(actor.CenterPosition, range))
				return;

			Args.GuidedTarget = candidate;
			PrepareShot(info, Args);
			lastPos = pos = source = Args.Source;
			target = Args.PassiveTarget;
			if (info.Mode == 2)
			{
				tracking = true;
				targetOffset = target - next.CenterPosition;
			}

			Args.Facing = (target - source).Yaw;
		}

		void TickPixelSteps(World world, WPos aim)
		{
			Animation?.Tick();
			var tick = flightTicks++;
			if (tick < 0 || tick % PwTime.TicksPerOriginal != 0)
				return;

			if (tick == 0 && launchOrder != null)
			{
				UpdateLaunchTarget();
				aim = target;
			}

			// 0x477347 advances a full batch on the launch tick. The step after
			// the closest point ends flight, even if it starts a new batch.
			var delta = new int2(aim.X - source.X, aim.Y - source.Y) / PwSplashGeometry.Pixel;
			var span = Math.Max(1, Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)));
			var last = Math.Max(1, span / 2);
			// 0x47738f decrements after stepping. A zero counter wraps and the endpoint stops the loop.
			var batch = PwTime.Ticks(info.Speed[0].Length) / (2 * PwSplashGeometry.Pixel);
			var steps = info.CompleteOnFirstUpdate ? last + 1 : (1 + tick / PwTime.TicksPerOriginal) * batch;
			var n = Math.Min(last, steps);

			// At 0x47abae the minor-axis accumulator starts with one increment.
			// Each axis can advance at most once per step (0x47acd6).
			var offset = int2.Min(new int2(n, n), delta.Abs() * (n + 1) / span) * (2 * PwSplashGeometry.Pixel);
			lastPos = pos;
			var z = WPos.LerpQuadratic(source, target, info.LaunchAngle[0], n, last).Z;
			pos = new WPos(source.X + Math.Sign(delta.X) * offset.X, source.Y + Math.Sign(delta.Y) * offset.Y, z);

			if (!string.IsNullOrEmpty(info.TrailImage))
			{
				var at = pos;
				world.AddFrameEndTask(w => w.Add(new SpriteEffect(at, Args.Facing, w,
					info.TrailImage, info.TrailSequences.Random(w.SharedRandom), info.TrailPalette)));
			}

			if (info.Blockable && BlocksProjectiles.AnyBlockingActorsBetween(world, Args.SourceActor.Owner, lastPos, pos, info.Width, out var blocked))
			{
				pos = blocked;
				Explode(world);
			}
			else if (steps > last || world.Map.DistanceAboveTerrain(pos).Length < 0)
			{
				if (tracking)
					pos = target;

				Explode(world);
			}
			else if (info.Mode == 4)
				CheckPath(world, lastPos, pos);
		}

		protected override void Explode(World world)
		{
			exploded = true;
			if (info.Mode == 2 && Args.GuidedTarget.Type == TargetType.Actor && !Args.GuidedTarget.Actor.IsDead)
			{
				if (pos != target)
					return;

				world.AddFrameEndTask(w => w.Remove(this));
				var victim = Args.GuidedTarget.Actor;
				var impactPosition = info.PixelSteps ? pos : victim.CenterPosition;
				var trackingWarheadArgs = new WarheadArgs(Args)
				{
					ImpactOrientation = new WRot(WAngle.Zero, Util.GetVerticalAngle(lastPos, pos), Args.Facing),
					ImpactPosition = impactPosition,
					WeaponTarget = Target.FromActor(victim),
				};

				Args.Weapon.Impact(splash ? Target.FromPos(impactPosition) : Target.FromActor(victim), trackingWarheadArgs);
				return;
			}

			if (tracking && !splash && (pos != target || !PwHiddenActors.IsHidden(Args.GuidedTarget)))
			{
				world.AddFrameEndTask(w => w.Remove(this));
				ImpactEffects(pos);
				return;
			}

			if (info.Mode != 4)
			{
				base.Explode(world);
				return;
			}

			CheckPath(world, lastPos, pos);
			world.AddFrameEndTask(w => w.Remove(this));

			ImpactEffects(pos);
		}

		// The weapon's impact without its damage (the effect art, sounds).
		void ImpactEffects(WPos at)
		{
			var warheadArgs = new WarheadArgs(Args)
			{
				ImpactOrientation = new WRot(WAngle.Zero, Util.GetVerticalAngle(lastPos, pos), Args.Facing),
				ImpactPosition = at,
			};

			foreach (var warhead in Args.Weapon.Warheads)
				if (warhead is not DamageWarhead and not GrantExternalConditionWarhead)
					warhead.DoImpact(Target.FromPos(at), warheadArgs);
		}

		void CheckPath(World world, WPos from, WPos to)
		{
			if (hitActors.Count >= MaxPiercedActors || from == to)
				return;

			var distance = (to - from).Length;
			var steps = Math.Max((distance + PathStep - 1) / PathStep, 1);
			var aimed = Args.GuidedTarget.Type == TargetType.Actor ? Args.GuidedTarget.Actor : null;
			// ActorMap indexes centres. A piercer can enter a building several cells before reaching its centre.
			var padding = Math.Max(ActorSearchPadding, world.ActorMap.LargestActorRadius.Length);
			var candidates = world.ActorMap.ActorsInBox(
				new WPos(Math.Min(from.X, to.X) - padding, Math.Min(from.Y, to.Y) - padding, Math.Min(from.Z, to.Z)),
				new WPos(Math.Max(from.X, to.X) + padding, Math.Max(from.Y, to.Y) + padding, Math.Max(from.Z, to.Z)));

			for (var step = 1; step <= steps && hitActors.Count < MaxPiercedActors; step++)
			{
				var position = WPos.Lerp(from, to, step, steps);
				foreach (var victim in candidates)
				{
					if (victim == Args.SourceActor || victim.IsDead || hitActors.Contains(victim))
						continue;

					// Allies are passed through, unless aimed at (Pw.exe FUN_0047afc0 tests the shooter's alliances).
					if (Args.SourceActor != null && victim != aimed
						&& Args.SourceActor.Owner.RelationshipWith(victim.Owner) == PlayerRelationship.Ally)
						continue;

					var target = Target.FromActor(victim);
					if (!target.IsValidFor(Args.SourceActor) ||
						!Args.Weapon.IsValidAgainst(target, world, Args.SourceActor) ||
						!ContainsPosition(victim, position))
						continue;

					hitActors.Add(victim);
					Args.Weapon.Impact(target, new WarheadArgs(Args)
					{
						ImpactPosition = position,
						WeaponTarget = target
					});

					if (hitActors.Count >= MaxPiercedActors)
						break;
				}
			}
		}

		bool ContainsPosition(Actor actor, WPos position)
		{
			// Pixel-stepped paths aim at the CHR hit rectangle. Compare against each
			// victim's translated hit shape, including units beyond the ordered target.
			if (info.PixelSteps)
			{
				var offset = geometry.Offset(actor) * PwSplashGeometry.Pixel;
				position -= new WVec(offset.X, offset.Y, 0);
			}

			foreach (var targetable in actor.EnabledTargetablePositions)
				if (targetable is HitShape shape && shape.DistanceFromEdge(actor, position).Length <= 0)
					return true;

			return false;
		}
	}
}
