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
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public partial class PwWorkerSpacing
	{
		// The stock worker steers toward a free perimeter cell, then the object.
		// Its stopping test uses the actual pixels, including the subcell offset.
		internal sealed class BerryApproach(PwWorkerSpacing worker, PwGroundStrideInfo steps)
		{
			const int ContactDelay = 4;
			Actor target;
			WPos waypoint;
			WPos entrance;
			int2 direction;
			int remaining;
			int settling;
			bool arrived;
			bool started;
			int group = -1;

			WVec Step(int2 heading)
			{
				var length = (heading.X == 0 || heading.Y == 0 ? steps.East[0] : steps.Southeast[0]).X * Pixel;
				return new WVec(heading.X * length, heading.Y * length, 0);
			}

			public bool Striding => direction != int2.Zero && !worker.mobile.IsTraitPaused;

			// Both transitions run after four original ticks. Start the work
			// transition only once this worker holds the bush (0x45e6e0).
			public bool WaitForTransition() => settling++ < ContactDelay;

			// Pw.exe 0x45bcb5, 0x45bd5d: test the BuildMan's CHR 0x370
			// rectangle against the footprint with 42, then 42 - 37 px padding.
			static bool Touches(Actor home, WPos pos, int pad)
			{
				var start = home.World.Map.CenterOfCell(home.Location) - new WVec(512, 512, 0);
				var size = home.Info.TraitInfo<BuildingInfo>().Dimensions;
				var delta = pos - start;
				return delta.X - (7 + pad) * Pixel <= size.X * 1024 && delta.X + (13 + pad) * Pixel >= 0 &&
					delta.Y - (2 + pad) * Pixel <= size.Y * 1024 && delta.Y + (14 + pad) * Pixel >= 0;
			}

			// Idle allies already have a walk-away state machine. Include a
			// touching worker in this walk without replacing any queued order.
			void MakeRoom(Actor self)
			{
				if (group < 0)
					group = self.World.WorldTick;

				worker.groupTick = group;
				worker.groupId = (int)self.ActorID;
				// A worker stepping aside can in turn touch another idle worker.
				// Resolve the higher slots before the carrier takes its step.
				var nearby = self.World.FindActorsInCircle(self.CenterPosition, WDist.FromCells(3))
					.Where(a => a != self && a.IsIdle && !a.IsDead && a.Owner == self.Owner && a.Info == self.Info)
					.OrderByDescending(a => a.ActorID).ToArray();
				foreach (var ally in nearby)
				{
					var peer = ally.Trait<PwWorkerSpacing>();
					if (peer.groupTick < 0 && peer.CanSettle(ally) && peer.StandardSpeed(ally) &&
						worker.Contact(ally, ally.CenterPosition) != null)
					{
						peer.groupTick = group;
						peer.groupId = worker.groupId;
						peer.pixelPosition = true;
						peer.state = 1;
					}

					if (ally.ActorID > self.ActorID && worker.SameGroup(peer))
						peer.AdvanceIdle(ally);
				}

				worker.Push(self);
			}

			// Null hands a blocked or speed-modified leg back to the native mover.
			public bool? Advance(Actor self, Actor goal, bool loaded)
			{
				var mobile = worker.mobile;
				if (mobile.IsTraitPaused || self.World.WorldTick % PwTime.TicksPerOriginal != 0)
					return false;

				if (!goal.Info.HasTraitInfo<BuildingInfo>() || mobile.IsTraitDisabled || mobile.IsImmovable || mobile.FromCell != mobile.ToCell ||
					self.Location.Layer != 0 || self.CenterPosition.Z != 0 || !worker.StandardSpeed(self))
					return null;

				var map = self.World.Map;
				var pos = self.CenterPosition;
				// Pw.exe 0x45e514: the two-cell berry target is (31, 15)
				// from its top left. 0x45bf3a aims at the building's CHR center.
				var aim = goal.CenterPosition + (loaded ? new WVec(0, 4 * Pixel, 0) : new WVec(-Pixel, -Pixel, 0));
				if (target != goal)
				{
					target = goal;
					remaining = Distance(pos, aim) + 64;
					settling = 0;
					arrived = false;
					var x = goal.Location.X;
					var y = goal.Location.Y;
					var size = goal.Info.TraitInfo<BuildingInfo>().Dimensions;
					var dx = Math.Clamp(self.Location.X, x - 1, x + size.X);
					var dy = Math.Clamp(self.Location.Y, y - 1, y + size.Y);
					if (loaded && (dy < y || dy >= y + size.Y))
						dx = Math.Clamp(dx, x, x + size.X - 1);

					waypoint = map.CenterOfCell(new CPos(dx, dy));
					// The original steers with fields 50 and 51 (0x45c224).
					// For a drop-off these point to the nearest tile inside the
					// footprint, while the final facing uses the building center.
					entrance = loaded ? map.CenterOfCell(new CPos(
						Math.Clamp(dx, x, x + size.X - 1), Math.Clamp(dy, y, y + size.Y - 1))) : aim;
					direction = Direction(pos, waypoint);
					if (!started)
					{
						started = true;
						return false;
					}
				}

				// Pw.exe 0x45b832 and 0x45e673/0x45e7f0. The two delayed states
				// enter work and credit the cargo, respectively, after four ticks.
				var xDistance = Math.Abs(aim.X - pos.X);
				var yDistance = Math.Abs(aim.Y - pos.Y);
				if (loaded ? Touches(goal, pos, 5) : xDistance <= 48 * Pixel && yDistance <= 46 * Pixel)
				{
					if (!arrived)
					{
						arrived = true;
						direction = int2.Zero;
						mobile.FinishedMoving(self);
						mobile.Facing = (aim - pos).Yaw;
					}

					return true;
				}

				arrived = false;
				settling = 0;
				if (--remaining <= 0)
					return null;

				MakeRoom(self);
				pos = self.CenterPosition;
				if (loaded ? Touches(goal, pos, 42) : xDistance <= 64 * Pixel && yDistance <= 64 * Pixel)
					waypoint = entrance;

				if (direction == int2.Zero || map.CellContaining(pos + Step(direction)) != self.Location)
					direction = Direction(pos, waypoint);

				if (direction == int2.Zero)
					return null;

				var step = Step(direction);
				// Slide along the footprint when the diagonal points inside it.
				if (loaded && direction.X != 0 && direction.Y != 0)
				{
					var next = map.CellContaining(pos + step);
					if (goal.Info.TraitInfo<BuildingInfo>().Tiles(goal.Location).Contains(next))
					{
						var size = goal.Info.TraitInfo<BuildingInfo>().Dimensions;
						direction = self.Location.Y < goal.Location.Y || self.Location.Y >= goal.Location.Y + size.Y
							? new int2(direction.X, 0) : new int2(0, direction.Y);
						step = Step(direction);
					}
				}

				if (!worker.Position(self, pos + step))
					return null;

				worker.pixelPosition = true;
				mobile.Facing = step.Yaw;
				return false;
			}
		}
	}
}
