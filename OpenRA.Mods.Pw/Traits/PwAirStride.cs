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
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Use complete CHR steps for level flight on an eight-way heading.")]
	public class PwAirStrideInfo : TraitInfo, Requires<AircraftInfo>
	{
		[FieldLoader.Require]
		public readonly ImmutableArray<int> Cardinal = [];

		[FieldLoader.Require]
		public readonly ImmutableArray<int> Diagonal = [];

		public override object Create(ActorInitializer init) => new PwAirStride(init.Self, this);
	}

	public class PwAirStride : IResolveOrder, IPwStride
	{
		readonly Aircraft aircraft;
		readonly PwAirStrideInfo info;
		readonly int created;
		public bool Striding { get; private set; }
		public int Frame { get; private set; }

		public PwAirStride(Actor self, PwAirStrideInfo info)
		{
			this.info = info;
			aircraft = self.Trait<Aircraft>();
			created = self.World.WorldTick;
			if (info.Cardinal.IsEmpty || info.Cardinal.Length != info.Diagonal.Length)
				throw new YamlException("PwAirStride requires matching cardinal and diagonal frames.");
		}

		bool Cruise(Actor self)
		{
			if (aircraft.IsTraitDisabled || aircraft.ForceLanding ||
				self.World.Map.DistanceAboveTerrain(self.CenterPosition) != aircraft.Info.CruiseAltitude)
				return false;

			foreach (var modifier in self.TraitsImplementing<ISpeedModifier>())
				if (modifier is not PwDiagonalSpeed && modifier.GetSpeedModifier() != 100)
					return false;

			return true;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString != "Move" || order.Queued || order.ExtraActors != null || order.ExtraData != 0 ||
				order.Target.Type != TargetType.Terrain || aircraft.IsTraitPaused || !Cruise(self) || PwHold.IsHolding(self))
				return;

			var pending = self.CurrentActivity is FlyIdle ? self.CurrentActivity.NextActivity : self.CurrentActivity;
			if (pending is not Fly { State: ActivityState.Queued, NextActivity: null })
				return;

			var destination = order.Target.CenterPosition;
			var delta = destination - self.CenterPosition;
			if (!self.World.Map.Contains(self.World.Map.CellContaining(destination)) || delta.HorizontalLengthSquared == 0 ||
				delta.X != 0 && delta.Y != 0 && Math.Abs(delta.X) != Math.Abs(delta.Y))
				return;

			var steps = delta.X == 0 || delta.Y == 0 ? info.Cardinal : info.Diagonal;
			var frame = ((self.World.WorldTick - created) / 2 + (created == 0 ? 1 : 0)) % steps.Length;
			self.QueueActivity(false, new Flight(this, destination, steps, frame, new WVec(Math.Sign(delta.X), Math.Sign(delta.Y), 0)));
		}

		sealed class Flight(PwAirStride stride, WPos destination, ImmutableArray<int> steps, int first, WVec direction) : Activity
		{
			readonly Aircraft aircraft = stride.aircraft;
			int frame = first;
			bool waiting;

			public override bool Tick(Actor self)
			{
				if (IsCanceling || PwHold.IsHolding(self) || aircraft.IsTraitDisabled)
					return true;
				if (aircraft.IsTraitPaused)
					return false;

				waiting = !waiting;
				if (waiting)
					return false;

				var pos = self.CenterPosition;
				var next = pos + direction * (steps[frame] * 32);
				if ((destination - pos).HorizontalLengthSquared < (destination - next).HorizontalLengthSquared)
					return true;

				if (!stride.Cruise(self) || !self.World.Map.Contains(self.World.Map.CellContaining(next)) ||
					self.World.Map.DistanceAboveTerrain(next) != aircraft.Info.CruiseAltitude)
				{
					QueueChild(new Fly(self, Target.FromPos(destination), WDist.FromCells(8), targetLineColor: aircraft.Info.TargetLineColor));
					return true;
				}

				stride.Striding = true;
				stride.Frame = frame;
				frame = (frame + 1) % steps.Length;
				aircraft.Facing = direction.Yaw;
				aircraft.SetPosition(self, next);
				return false;
			}

			protected override void OnLastRun(Actor self) => stride.Striding = false;

			public override IEnumerable<Target> GetTargets(Actor self) => [Target.FromPos(destination)];
			public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self) =>
				[new TargetLineNode(Target.FromPos(destination), aircraft.Info.TargetLineColor)];
		}
	}
}
