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

using System.Collections.Generic;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public sealed partial class PwContactPush
	{
		enum ReturnState { Idle, Turn, Walk }

		List<Actor> returnGroup;
		Actor returnPeer;
		ReturnState returnState;
		int returnHeading;
		int returnFrame;

		bool HasReturnSteps(Actor self) => info.ReturnIdleFrames > 0 || self.Info.HasTraitInfo<PwGroundStrideInfo>();

		bool CanSeparate(Actor self) =>
			self.IsInWorld && !self.IsDead && !self.WillDispose && self.IsIdle && !PwHold.IsHolding(self) &&
			mobile != null && !mobile.IsTraitDisabled && !mobile.IsTraitPaused && !mobile.IsImmovable &&
			mobile.FromCell == mobile.ToCell && self.Location.Layer == 0 && self.CenterPosition.Z == 0 && bounds.Width > 0;

		// Action 22 restores the exact position. Track only the allies sharing
		// that cell at the time of the return, leaving existing orders alone.
		internal void OnReturn(Actor self)
		{
			if (!CanSeparate(self) || !HasReturnSteps(self))
				return;

			foreach (var other in self.World.ActorMap.GetActorsAt(self.Location))
			{
				if (other == self || other.Owner != self.Owner)
					continue;

				var peer = other.TraitOrDefault<PwContactPush>();
				if (peer == null || !peer.CanSeparate(other) || !Touching(other.CenterPosition - self.CenterPosition, peer.bounds))
					continue;

				returnGroup ??= [self];
				if (peer.returnGroup == null)
				{
					returnGroup.Add(other);
					peer.returnGroup = returnGroup;
				}
				else if (peer.returnGroup != returnGroup)
				{
					foreach (var member in peer.returnGroup)
					{
						returnGroup.Add(member);
						member.Trait<PwContactPush>().returnGroup = returnGroup;
					}
				}
			}
		}

		void LeaveGroup(Actor self)
		{
			returnGroup?.Remove(self);
			returnGroup = null;
			returnPeer = null;
			returnState = ReturnState.Idle;
		}

		// Another actor can replace either participant in this same frame.
		void INotifyRemovedFromWorld.RemovedFromWorld(Actor self) => LeaveGroup(self);

		Actor Neighbour(Actor self)
		{
			Actor next = null;
			foreach (var other in returnGroup)
			{
				if (other == self || other.Owner != self.Owner)
					continue;

				var peer = other.Trait<PwContactPush>();
				if (!peer.CanSeparate(other) || !Touching(other.CenterPosition - self.CenterPosition, peer.bounds) ||
					!HasReturnSteps(self) && !peer.HasReturnSteps(other))
					continue;

				if (other == returnPeer)
					return other;
				if (next == null || next.ActorID < other.ActorID)
					next = other;
			}

			return next;
		}

		bool CanExit(Actor self, int heading)
		{
			var direction = PwGroundStride.Direction(heading);
			var cell = self.Location + new CVec(direction.X, direction.Y);
			var map = self.World.Map;
			return map.Contains(cell) && map.CenterOfCell(cell).Z == self.CenterPosition.Z && AvailableSubCell(cell) != SubCell.Invalid;
		}

		int AwayHeading(Actor self)
		{
			var heading = PwGroundStride.Heading(returnPeer.CenterPosition, self.CenterPosition);
			if (heading >= 0 && self.Location != returnPeer.Location)
				return heading;

			// Keep the current axis when either actor can leave the cell. If
			// another unit blocks it, try the remaining exits without a new roll.
			var start = heading >= 0 ? heading : self.World.SharedRandom.Next(8);
			var peer = returnPeer.Trait<PwContactPush>();
			for (var i = 0; i < 8; i++)
			{
				var candidate = (start + i) % 8;
				if (CanExit(self, candidate) || peer.CanExit(returnPeer, (candidate + 4) % 8))
					return candidate;
			}

			// Keep both actors at the return point until a blocked exit opens.
			// A partial step would pin them against opposite edges of the cell.
			return -1;
		}

		void AdvanceReturn(Actor self)
		{
			if (!CanSeparate(self))
			{
				LeaveGroup(self);
				return;
			}

			var next = Neighbour(self);
			if (next != returnPeer)
			{
				returnPeer = next;
				returnState = ReturnState.Idle;
			}

			if (returnPeer == null)
			{
				// The last step away from one ally can bring a third back into contact.
				if (returnGroup.Count <= 2 || !returnGroup.Exists(a => a.Trait<PwContactPush>().Neighbour(a) != null))
					LeaveGroup(self);
				return;
			}

			if (self.World.WorldTick % PwTime.TicksPerOriginal != 0)
				return;

			var peer = returnPeer.Trait<PwContactPush>();
			// Pw.exe 0x45cf94 nudges a neighbour of an active unit by one
			// pixel before the idle/turn/walk handlers (0x45d4cb, 0x45f3a5).
			var heading = peer.returnState != ReturnState.Idle ? AwayHeading(self) : -1;
			if (heading >= 0)
			{
				var away = PwGroundStride.Direction(heading);
				TryPosition(self, self.CenterPosition + new WVec(away.X * Pixel, away.Y * Pixel, 0));
			}

			var gait = self.Info.TraitInfoOrDefault<PwGroundStrideInfo>();
			if (returnState == ReturnState.Idle)
			{
				var idleFrames = gait?.IdleFrames ?? info.ReturnIdleFrames;
				var elapsed = (self.World.WorldTick - created) / PwTime.TicksPerOriginal + (created == 0 ? 1 : 0);
				if (idleFrames > 0 && (elapsed % idleFrames & 31) == 0 && Touching(returnPeer.CenterPosition - self.CenterPosition, peer.bounds))
					returnState = ReturnState.Turn;
			}
			else if (returnState == ReturnState.Turn)
			{
				returnHeading = AwayHeading(self);
				if (returnHeading < 0)
				{
					returnState = ReturnState.Idle;
					return;
				}

				mobile.Facing = new WAngle((8 - returnHeading) * 128);
				returnFrame = 0;
				returnState = ReturnState.Walk;
			}
			else
			{
				returnFrame = (returnFrame + 1) % (gait?.East.Length ?? info.ReturnCardinal.Length);
				WVec step;
				if (gait != null)
					step = self.Trait<PwGroundStride>().Step(returnHeading, returnFrame);
				else
				{
					var direction = PwGroundStride.Direction(returnHeading);
					var distance = (returnHeading % 2 == 0 ? info.ReturnCardinal : info.ReturnDiagonal)[returnFrame] * Pixel;
					step = new WVec(direction.X * distance, direction.Y * distance, 0);
				}

				if (!TryPosition(self, self.CenterPosition + step))
					returnState = ReturnState.Idle;
			}
		}
	}
}
