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
using System.Collections.Immutable;
using OpenRA.GameRules;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Projectiles;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.World)]
	[Desc("Pixel offsets for Primitive Wars area damage.")]
	public class PwSplashGeometryInfo : TraitInfo
	{
		[Desc("Unit hit rectangle centres relative to the actor position.")]
		public readonly Dictionary<string, int2> Centers = [];

		[Desc("Buildings where piercing shots aim at the centre of the first footprint row.")]
		public readonly ImmutableArray<string> PiercingTopRow = [];

		[Desc("Projectile origins in the eight directions clockwise from north.")]
		public readonly Dictionary<string, ImmutableArray<int2>> Muzzles = [];

		public override object Create(ActorInitializer init) { return new PwSplashGeometry(this); }
	}

	public class PwSplashGeometry
	{
		public const int Pixel = 32;
		public readonly int Padding;
		readonly PwSplashGeometryInfo info;

		public PwSplashGeometry(PwSplashGeometryInfo info)
		{
			this.info = info;
			foreach (var (name, offsets) in info.Muzzles)
				if (offsets.Length != 8)
					throw new YamlException($"Expected eight splash muzzle offsets for '{name}'.");

			foreach (var offset in info.Centers.Values)
				Padding = Math.Max(Padding, Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) * Pixel);
		}

		static int2 Pixels(WPos pos) => new(pos.X / Pixel, pos.Y / Pixel);

		internal int2 Offset(Actor actor) =>
			actor != null && info.Centers.TryGetValue(actor.Info.Name, out var offset) ? offset : int2.Zero;

		internal int2 Center(Actor actor, WPos position) => Pixels(position) + Offset(actor);

		internal int2 PiercingCenter(Actor actor, WPos position)
		{
			if (actor == null || !info.PiercingTopRow.Contains(actor.Info.Name)
				|| actor.Info.TraitInfoOrDefault<BuildingInfo>() is not { } building)
				return Center(actor, position);

			var rise = WDist.FromCells(building.Dimensions.Y - 1).Length / (2 * Pixel);
			return Pixels(actor.CenterPosition) - new int2(0, rise);
		}

		static int MuzzleFacing(int2 delta)
		{
			// Pw.exe 0x40e350 halves both axes until the delta fits Dir08.scr.
			// At a 2:1 tie the table favours vertical over diagonal, diagonal over horizontal.
			var span = delta.Abs();
			while (span.X >= 160 || span.Y >= 120)
				span /= 2;

			if (span.Y >= 2 * span.X)
				return delta.Y > 0 ? 4 : 0;

			if (span.X > 2 * span.Y)
				return delta.X > 0 ? 2 : 6;

			if (delta.Y > 0)
				return delta.X > 0 ? 3 : 5;

			return delta.X > 0 ? 1 : 7;
		}

		internal int2 Origin(Actor actor, WPos source, int2 end)
		{
			// 0x459147 faces from rectangle centre to rectangle centre. Only
			// the muzzle offset itself is relative to the actor's anchor (0x47ac00).
			var facing = MuzzleFacing(end - Center(actor, source));
			var offset = info.Muzzles.TryGetValue(actor.Info.Name, out var offsets) ? offsets[facing] : int2.Zero;
			return Pixels(source) + offset;
		}

		public int2 Impact(WPos position, Actor aimed, WarheadArgs args)
		{
			// A fixed shot stops at its last step. A tracking shot attaches to the victim
			// but its splash still retains each axis's one-pixel remainder from the muzzle.
			if (args.Weapon?.Projectile is PwBulletInfo { PixelSteps: true } shot)
			{
				var point = Pixels(position);
				if (shot.Mode != 2 || args.Source is not WPos muzzle)
					return point;

				var origin = Pixels(muzzle);
				return origin + (point - origin) / 2 * 2;
			}

			// Keep the projectile's endpoint even if the intended victim has since moved.
			var end = Center(aimed, position);
			if (args.Weapon?.Projectile is not PwBulletInfo || args.Source is not WPos source ||
				!info.Muzzles.ContainsKey(args.SourceActor.Info.Name))
				return end;

			// The original advances in two-pixel steps (0x47acd6). An odd delta
			// leaves one pixel between the nearest point and the intended centre.
			var start = Origin(args.SourceActor, source, end);
			var delta = end - start;
			return start + delta / 2 * 2;
		}

		public int Distance(Actor victim, int2 impact)
		{
			// 0x459510 uses horizontal pixel coordinates, even for airborne units.
			var delta = (Center(victim, victim.CenterPosition) - impact).Abs();
			return Math.Max(delta.X, delta.Y) + Math.Min(delta.X, delta.Y) / 4;
		}
	}
}
