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

using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Use the original heading-dependent stride speeds on ground and in the air.")]
	public class PwDiagonalSpeedInfo : TraitInfo, Requires<IFacingInfo>
	{
		[FieldLoader.Require]
		[Desc("Cardinal speed in hundredths of a world unit per world tick.")]
		public readonly int Cardinal;

		[FieldLoader.Require]
		[Desc("Diagonal speed in hundredths of a world unit per world tick.")]
		public readonly int Diagonal;

		public override object Create(ActorInitializer init) => new PwDiagonalSpeed(init.Self, this);
	}

	public class PwDiagonalSpeed : ISpeedModifier
	{
		// Mobile truncates the percentage product. Aircraft also truncate each
		// rotated component. Interleave realizable speeds on either side of
		// the measured rate without accumulating state in a getter.
		readonly struct Rate
		{
			readonly int low;
			readonly int high;
			readonly int fraction;
			readonly int period;

			public Rate(int speed, int requested, Aircraft aircraft = null)
			{
				int Step(int percent)
				{
					var step = speed * percent / 100;
					return aircraft == null ? step * 100 : (aircraft.FlyStep(step, aircraft.Facing) * 100).HorizontalLength;
				}

				if (speed <= 0 || requested <= 0)
					throw new YamlException("PwDiagonalSpeed requires positive base and heading speeds.");

				high = (requested + speed - 1) / speed;
				while (Step(high) < requested)
					high++;

				low = high - 1;
				var lower = Step(low);
				period = Step(high) - lower;
				fraction = requested - lower;
			}

			public int At(int tick) => period == 0 || tick % period * fraction % period < fraction ? high : low;
		}

		readonly World world;
		readonly IFacing facing;
		readonly Rate cardinal;
		readonly Rate diagonal;
		readonly PwDiagonalSpeedInfo info;
		WAngle? lastFacing;
		Rate flight;

		public PwDiagonalSpeed(Actor self, PwDiagonalSpeedInfo info)
		{
			this.info = info;
			world = self.World;
			facing = self.Trait<IFacing>();
			var speed = facing is Aircraft aircraft ? aircraft.Info.Speed : self.Trait<Mobile>().Info.Speed;
			cardinal = new Rate(speed, info.Cardinal);
			diagonal = new Rate(speed, info.Diagonal);
		}

		// Facing survives the midpoint, where Mobile switches both cells to the destination.
		int ISpeedModifier.GetSpeedModifier()
		{
			var diagonalHeading = facing.Facing.Angle % 256 is >= 64 and < 192;
			if (facing is not Aircraft aircraft)
				return (diagonalHeading ? diagonal : cardinal).At(world.WorldTick);

			// Flight can turn between compass points. Cache the effective integer
			// step for this yaw, including FlyStep's component rounding.
			if (lastFacing != facing.Facing)
			{
				lastFacing = facing.Facing;
				flight = new Rate(aircraft.Info.Speed, diagonalHeading ? info.Diagonal : info.Cardinal, aircraft);
			}

			return flight.At(world.WorldTick);
		}
	}
}
