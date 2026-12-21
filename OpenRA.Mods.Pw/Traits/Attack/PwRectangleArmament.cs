#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * either version 3 of the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Checks the original attack rectangles for direct attacks on units.")]
	public sealed class PwRectangleArmamentInfo : ArmamentInfo
	{
		[Desc("Attack rectangles from CHR 0x370, in pixels relative to the unit position.")]
		public readonly Dictionary<string, Rectangle> Bounds = [];

		public override object Create(ActorInitializer init) => new PwRectangleArmament(init.Self, this);
	}

	public sealed class PwRectangleArmament : PwOrderedArmament
	{
		readonly Dictionary<string, Rectangle> bounds;
		readonly Rectangle source;

		public PwRectangleArmament(Actor self, PwRectangleArmamentInfo info)
			: base(self, info)
		{
			bounds = info.Bounds;
			if (!bounds.TryGetValue(self.Info.Name, out source))
				throw new YamlException($"Missing attack rectangle for '{self.Info.Name}'.");
		}

		internal override bool UsesOrderedRange(in Target target) =>
			target.Type == TargetType.Actor && bounds.ContainsKey(target.Actor.Info.Name);

		// Pw.exe 0x457b43..0x457bf6 doubles the attacker's rectangle. Solve for all
		// attacker positions that overlap the target, including edge contact.
		internal Rectangle Origins(in Target target)
		{
			var victim = bounds[target.Actor.Info.Name];
			var pos = target.CenterPosition;
			const int Pixel = PwSplashGeometry.Pixel;
			return Rectangle.FromLTRB(
				pos.X + (victim.Left - 2 * source.Right) * Pixel,
				pos.Y + (victim.Top - 2 * source.Bottom) * Pixel,
				pos.X + (victim.Right - 2 * source.Left) * Pixel,
				pos.Y + (victim.Bottom - 2 * source.Top) * Pixel);
		}

		internal static bool InBounds(Rectangle area, WPos p) =>
			p.X >= area.Left && p.X <= area.Right && p.Y >= area.Top && p.Y <= area.Bottom;

		internal override bool IsInOrderedRange(WPos origin, in Target target, WDist range) => InBounds(Origins(target), origin);
	}
}
