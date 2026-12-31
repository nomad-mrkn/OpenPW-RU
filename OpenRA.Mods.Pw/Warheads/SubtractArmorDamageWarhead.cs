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
using System.Linq;
using OpenRA.GameRules;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Projectiles;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Warheads;
using OpenRA.Mods.Pw.Projectiles;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Warheads
{
	[Desc("Primitive Wars damage (Pw.exe 0x457cc4): the attack value, after firepower modifiers, minus the target's ",
		"PwArmor, at least 1. An explicit Range sets the splash radius. Splash falls off linearly after armour.")]
	public class SubtractArmorDamageWarhead : SpreadDamageWarhead
	{
		public override void DoImpact(in Target target, WarheadArgs args)
		{
			// A prepared hit keeps the living victim through a scripted hide
			// (Pw.exe 0x457cb4, 0x4773e5). Never pass it to the new occupant.
			if (Range.IsDefaultOrEmpty && target.Type == TargetType.Terrain &&
				args.WeaponTarget is { Type: TargetType.Invalid, Actor: { } original } &&
				args.Weapon is { TargetActorCenter: true, Projectile: InstantHitInfo { Blockable: false } or PwBulletInfo { Mode: 2 } })
			{
				if (PwHiddenActors.IsHidden(args.WeaponTarget) && IsValidAgainst(original, args.SourceActor) &&
					original.EnabledTargetablePositions.OfType<HitShape>()
						.MinBy(h => h.DistanceFromEdge(original, original.CenterPosition).Length) is { } shape)
					InflictDamage(original, args.SourceActor, shape, args);

				return;
			}

			if (Range.IsDefaultOrEmpty || target.Type == TargetType.Invalid)
			{
				base.DoImpact(target, args);
				return;
			}

			// Instant hits and tracking shots can arrive as actors or positions.
			// Both use the same splash lookup in Pw.exe (0x457ff0).
			var firedBy = args.SourceActor;
			var world = firedBy.World;
			var geometry = world.WorldActor.Trait<PwSplashGeometry>();
			var aimed = args.WeaponTarget.Actor ?? target.Actor;
			var impact = geometry.Impact(target.CenterPosition, aimed, args);
			var point = new WPos(impact.X * PwSplashGeometry.Pixel, impact.Y * PwSplashGeometry.Pixel, 0);
			var radius = Range[^1].Length;
			var extent = Math.Max(radius + geometry.Padding, world.ActorMap.LargestActorRadius.Length);
			var padding = new WVec(extent, extent, 0);
			foreach (var victim in world.ActorMap.ActorsInBox(point - padding, point + padding))
			{
				if (victim.IsDead || !IsValidAgainst(victim, firedBy) ||
					(victim != aimed && firedBy.Owner.RelationshipWith(victim.Owner) == PlayerRelationship.Ally))
					continue;

				var structure = victim.GetEnabledTargetTypes().Contains("Structure");
				var distance = structure ? 0 : geometry.Distance(victim, impact) * PwSplashGeometry.Pixel;
				if (distance >= radius)
					continue;

				// Structures take the full hit only when the impact is inside their footprint.
				foreach (var shape in victim.EnabledTargetablePositions)
				{
					if (shape is not HitShape hitShape || (structure &&
						hitShape.DistanceFromEdge(victim, new WPos(point.X, point.Y, victim.CenterPosition.Z)).Length > 0))
						continue;

					ApplyDamage(victim, firedBy, hitShape, args, distance, radius);
					break;
				}
			}
		}

		protected override void InflictDamage(Actor victim, Actor firedBy, HitShape shape, WarheadArgs args)
		{
			ApplyDamage(victim, firedBy, shape, args, 0, 0);
		}

		protected int AttackAfterArmor(Actor victim, Actor firedBy, WarheadArgs args)
		{
			// Levels and upgrades add flat attack and armour (IPwStatBonus).
			var bonus = firedBy != null && !firedBy.Disposed ? firedBy.TraitsImplementing<IPwStatBonus>().Sum(b => b.AttackBonus) : 0;
			var attack = Util.ApplyPercentageModifiers(Damage + bonus, args.DamageModifiers);
			// A zero firepower modifier (the Fake illusion, ^Unit FirepowerMultiplier@ILLUSION Modifier 0) is harmless:
			// the usual minimum of 1 applies only to a positive attack value.
			if (attack <= 0)
				return 0;

			var armor = victim.TraitsImplementing<PwArmor>().Sum(a => a.Value) + victim.TraitsImplementing<IPwStatBonus>().Sum(b => b.ArmorBonus);
			armor = Util.ApplyPercentageModifiers(armor, victim.TraitsImplementing<PwArmorMultiplier>().Select(m => m.Modifier));
			return Math.Max(1, attack - armor);
		}

		void ApplyDamage(Actor victim, Actor firedBy, HitShape shape, WarheadArgs args, int distance, int radius)
		{
			var damage = AttackAfterArmor(victim, firedBy, args);
			if (damage <= 0)
				return;

			if (distance > 0)
				damage -= (int)((long)damage * distance / radius);
			damage = Util.ApplyPercentageModifiers(damage, new[] { DamageVersus(victim, shape, args) });
			if (damage <= 0)
				return;

			victim.InflictDamage(firedBy, new Damage(damage, DamageTypes));
		}
	}

	[Desc("Keep direct poison on the original victim. Venom Arrow retains its splash area.")]
	public sealed class PwPoisonWarhead : GrantExternalConditionWarhead
	{
		public override void DoImpact(in Target target, WarheadArgs args)
		{
			// A direct shot can fall back to a terrain impact if the target
			// disappears during preparation. Do not stun its neighbours.
			if (target.Type == TargetType.Terrain && args.WeaponTarget is { Type: TargetType.Invalid, Actor: { } victim }
				&& args.Weapon is { Projectile: PwBulletInfo { Mode: 2 } } && !PwBullet.HasSplash(args.Weapon))
			{
				var source = args.SourceActor;
				if (PwHiddenActors.IsHidden(args.WeaponTarget) && IsValidAgainst(victim, source))
					victim.TraitsImplementing<ExternalCondition>()
						.FirstOrDefault(c => c.Info.Condition == Condition && c.CanGrantCondition(source))
						?.GrantCondition(victim, source, Duration);

				return;
			}

			base.DoImpact(target, args);
		}
	}

	[Desc("Use attack after armour to trap the target of a Bubble shot without removing hit points.")]
	public sealed class PwBubbleWarhead : SubtractArmorDamageWarhead
	{
		[FieldLoader.Require]
		public readonly string Condition = null;

		public override void DoImpact(in Target target, WarheadArgs args)
		{
			var source = args.SourceActor;
			// WPN 39 checks death at 0x477025 before applying the timer to the tracked slot.
			var victim = target.Type == TargetType.Actor ? target.Actor :
				target.Type == TargetType.Terrain && PwHiddenActors.IsHidden(args.WeaponTarget) ? args.WeaponTarget.Actor : null;
			if (victim == null || !IsValidAgainst(victim, source))
				return;

			// WPN 39 passes twice the normal hit value to the status timer (Pw.exe 0x477068-0x477076).
			// ExternalCondition counts the expiry tick, so include the impact tick in the duration.
			var ticks = PwTime.Ticks(2 * AttackAfterArmor(victim, source, args));
			victim.TraitsImplementing<ExternalCondition>()
				.FirstOrDefault(c => c.Info.Condition == Condition && c.CanGrantCondition(source))
				?.GrantCondition(victim, source, ticks - 1);
		}
	}
}
