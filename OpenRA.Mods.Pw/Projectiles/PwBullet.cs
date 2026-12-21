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
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Projectiles;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Warheads;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Projectiles
{
	[Desc("A Primitive Wars bullet with the original target-tracking, path-piercing, and fixed-endpoint modes.")]
	public class PwBulletInfo : BulletInfo, IRulesetLoaded<WeaponInfo>
	{
		[Desc("Original projectile behavior: 0 for fixed endpoint, 2 for target tracking, or 4 for path piercing.")]
		public readonly int Mode = 2;

		[Desc("Use the original two-pixel flight steps for a straight, fixed-endpoint shot.")]
		public readonly bool PixelSteps = false;

		public override IProjectile Create(ProjectileArgs args) { return new PwBullet(this, args); }

		void IRulesetLoaded<WeaponInfo>.RulesetLoaded(Ruleset rules, WeaponInfo weapon)
		{
			if (Mode != 0 && Mode != 2 && Mode != 4)
				throw new YamlException("PwBullet Mode must be 0, 2, or 4.");

			if (PixelSteps && (Mode != 0 || Speed.Length != 1 || Speed[0].Length <= 0 ||
				PwTime.Ticks(Speed[0].Length) % (2 * PwSplashGeometry.Pixel) != 0))
				throw new YamlException("PixelSteps requires Mode 0 and a constant whole number of two-pixel steps per original tick.");
		}
	}

	public class PwBullet : Bullet
	{
		const int MaxPiercedActors = 16;
		const int PathStep = 64;
		const int ActorSearchPadding = 1024;

		readonly PwBulletInfo info;
		readonly HashSet<Actor> hitActors = [];
		readonly WVec targetOffset;

		// The original hands a tracking shot without splash straight to its target (Pw.exe 0x4770f7 passes the target
		// to the damage routine 0x457d4b): no one beside it is hurt. With splash, the damage spreads around it.
		readonly bool splash;

		// Fired at a unit (mode 2): if it is gone when the shot arrives, a shot without splash hurts no one (Pw.exe
		// 0x477107 skips the damage for a dead target).
		readonly bool tracking;

		bool exploded;

		[VerifySync]
		int flightTicks;

		public PwBullet(PwBulletInfo info, ProjectileArgs args)
			: base(info, PrepareShot(info, args))
		{
			this.info = info;

			if (info.Mode == 2 && args.GuidedTarget.Type == TargetType.Actor)
				targetOffset = target - args.GuidedTarget.Actor.CenterPosition;

			splash = args.Weapon.Warheads.Any(w => w is SpreadDamageWarhead s && s.Range != null);
			tracking = info.Mode == 2 && args.GuidedTarget.Type == TargetType.Actor;
		}

		static ProjectileArgs PrepareShot(PwBulletInfo info, ProjectileArgs args)
		{
			if (info.PixelSteps)
			{
				// Armament captured PassiveTarget before the fire delay. Pw.exe 0x47ac00
				// samples both the muzzle and the target rectangle once, at launch.
				var geometry = args.SourceActor.World.WorldActor.Trait<PwSplashGeometry>();
				var origin = args.CurrentSource?.Invoke() ?? args.Source;
				var aim = args.GuidedTarget.Type == TargetType.Actor ? args.GuidedTarget.CenterPosition : args.PassiveTarget;
				var center = geometry.Center(args.GuidedTarget.Actor, aim);
				var start = geometry.Origin(args.SourceActor, origin, center) * PwSplashGeometry.Pixel;
				var end = center * PwSplashGeometry.Pixel;
				args.Source = new WPos(start.X, start.Y, origin.Z);
				args.PassiveTarget = new WPos(end.X, end.Y, aim.Z);
				return args;
			}

			if (info.Mode != 4)
				return args;

			var direction = args.PassiveTarget - args.Source;
			var horizontalLength = direction.HorizontalLength;
			var range = Util.ApplyPercentageModifiers(args.Weapon.Range.Length, args.RangeModifiers ?? Array.Empty<int>());
			if (horizontalLength == 0 || horizontalLength >= range)
				return args;

			args.PassiveTarget = args.Source + new WVec(
				(int)((long)direction.X * range / horizontalLength),
				(int)((long)direction.Y * range / horizontalLength),
				(int)((long)direction.Z * range / horizontalLength));
			return args;
		}

		public override void Tick(World world)
		{
			if (info.PixelSteps)
			{
				TickPixelSteps(world);
				return;
			}

			if (info.Mode == 2 && Args.GuidedTarget.Type == TargetType.Actor)
				target = Args.GuidedTarget.Actor.CenterPosition + targetOffset;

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

		void TickPixelSteps(World world)
		{
			Animation?.Tick();
			var tick = flightTicks++;
			if (tick % PwTime.TicksPerOriginal != 0)
				return;

			// 0x477347 advances a full batch on the launch tick. The step after
			// the closest point ends flight, even if it starts a new batch.
			var delta = new int2(target.X - source.X, target.Y - source.Y) / PwSplashGeometry.Pixel;
			var span = Math.Max(1, Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)));
			var batch = PwTime.Ticks(info.Speed[0].Length) / (2 * PwSplashGeometry.Pixel);
			var steps = (1 + tick / PwTime.TicksPerOriginal) * batch;
			var last = Math.Max(1, span / 2);
			var n = Math.Min(last, steps);

			// At 0x47abae the minor-axis accumulator starts with one increment.
			// Each axis can advance at most once per step (0x47acd6).
			var offset = int2.Min(new int2(n, n), delta.Abs() * (n + 1) / span) * (2 * PwSplashGeometry.Pixel);
			lastPos = pos;
			pos = new WPos(source.X + Math.Sign(delta.X) * offset.X, source.Y + Math.Sign(delta.Y) * offset.Y,
				int2.Lerp(source.Z, target.Z, n, last));

			if (info.Blockable && BlocksProjectiles.AnyBlockingActorsBetween(world, Args.SourceActor.Owner, lastPos, pos, info.Width, out var blocked))
			{
				pos = blocked;
				Explode(world);
			}
			else if (steps > last || world.Map.DistanceAboveTerrain(pos).Length < 0)
				Explode(world);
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
				var impactPosition = victim.CenterPosition;
				var trackingWarheadArgs = new WarheadArgs(Args)
				{
					ImpactOrientation = new WRot(WAngle.Zero, Util.GetVerticalAngle(lastPos, pos), Args.Facing),
					ImpactPosition = impactPosition,
					WeaponTarget = Target.FromActor(victim),
				};

				Args.Weapon.Impact(splash ? Target.FromPos(impactPosition) : Target.FromActor(victim), trackingWarheadArgs);
				return;
			}

			if (tracking && !splash)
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
				if (warhead is not DamageWarhead)
					warhead.DoImpact(Target.FromPos(at), warheadArgs);
		}

		void CheckPath(World world, WPos from, WPos to)
		{
			if (hitActors.Count >= MaxPiercedActors || from == to)
				return;

			var distance = (to - from).Length;
			var steps = Math.Max((distance + PathStep - 1) / PathStep, 1);
			var aimed = Args.GuidedTarget.Type == TargetType.Actor ? Args.GuidedTarget.Actor : null;
			var candidates = world.ActorMap.ActorsInBox(
				new WPos(Math.Min(from.X, to.X) - ActorSearchPadding, Math.Min(from.Y, to.Y) - ActorSearchPadding, Math.Min(from.Z, to.Z)),
				new WPos(Math.Max(from.X, to.X) + ActorSearchPadding, Math.Max(from.Y, to.Y) + ActorSearchPadding, Math.Max(from.Z, to.Z)));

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

		static bool ContainsPosition(Actor actor, WPos position)
		{
			foreach (var targetable in actor.EnabledTargetablePositions)
				if (targetable is HitShape shape && shape.DistanceFromEdge(actor, position).Length <= 0)
					return true;

			return false;
		}
	}
}
