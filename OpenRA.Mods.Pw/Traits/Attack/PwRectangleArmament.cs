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
		[Desc("Attack rectangles from CHR 0x370, relative to the unit position or top-left building corner in pixels.")]
		public readonly Dictionary<string, Rectangle> Bounds = [];

		[Desc("Use the rectangle for stride contact but retain normal melee side occupancy.")]
		public readonly bool ApproachOnly = false;

		public override object Create(ActorInitializer init) => new PwRectangleArmament(init.Self, this);
	}

	public sealed class PwRectangleArmament : PwOrderedArmament
	{
		readonly Dictionary<string, Rectangle> bounds;
		readonly Rectangle source;
		readonly bool approachOnly;

		public PwRectangleArmament(Actor self, PwRectangleArmamentInfo info)
			: base(self, info)
		{
			bounds = info.Bounds;
			approachOnly = info.ApproachOnly;
			if (!bounds.TryGetValue(self.Info.Name, out source) && !approachOnly)
				throw new YamlException($"Missing attack rectangle for '{self.Info.Name}'.");
		}

		// Buildings retain the engine's footprint search and strike range. The
		// rectangle only governs the final approach from an adjacent position.
		internal override bool UsesOrderedRange(in Target target) =>
			!approachOnly && HasBounds(target) && !target.Actor.Info.HasTraitInfo<BuildingInfo>();

		internal bool HasBounds(in Target target) =>
			source.Width > 0 && target.Type == TargetType.Actor && bounds.ContainsKey(target.Actor.Info.Name);

		internal bool HasApproachBounds(in Target target) => approachOnly && HasBounds(target);

		internal bool UsesHoldContact(Actor self, in Target target) =>
			UsesOrderedRange(target) && target.Actor.Info.HasTraitInfo<MobileInfo>() && PwHold.IsHolding(self);

		// The idle search at 0x458c53 precedes rectangle contact at 0x457b43.
		// The zero-reach branch never compares the fallback weapon radius.
		public override bool IsWithinStationaryScanRange(Actor self, in Target target) =>
			UsesHoldContact(self, target) ? IsInOrderedRange(self.CenterPosition, target, MaxRange())
				: base.IsWithinStationaryScanRange(self, target);

		// Pw.exe 0x457b43..0x457bf6 doubles the attacker's rectangle. Solve for all
		// attacker positions that overlap the target, including edge contact.
		internal Rectangle Origins(in Target target)
		{
			var victim = bounds[target.Actor.Info.Name];
			var pos = target.Actor.Info.HasTraitInfo<BuildingInfo>()
				? target.Actor.World.Map.CenterOfCell(target.Actor.Location) - new WVec(512, 512, 0)
				: target.CenterPosition;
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
