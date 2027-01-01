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
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public sealed partial class PwContactPush
	{
		enum ReturnState { Idle, Turn, Walk }

		List<Actor> returnGroup;
		Actor returnPeer;
		(uint Id, int Generation)? interruptedPeer;
		(uint Id, int Generation)[] interruptedGroup;
		(uint Id, int Generation)[] resumedGroup;
		WPos interruptedPosition;
		ReturnState returnState;
		int returnHeading;
		int returnFrame;

		(uint Id, int Generation)[] OriginalGroup => resumedGroup ?? interruptedGroup;

		bool HasReturnSteps(Actor self) => aircraft != null || info.ReturnIdleFrames > 0 || self.Info.HasTraitInfo<PwGroundStrideInfo>();

		bool IdleForReturn(Actor self) => self.IsIdle ||
			aircraft != null && self.CurrentActivity is FlyIdle { NextActivity: null, IsCanceling: false };

		bool CanSeparate(Actor self)
		{
			if (!self.IsInWorld || self.IsDead || self.WillDispose || !IdleForReturn(self) || PwHold.IsHolding(self) || bounds.Width == 0)
				return false;

			if (aircraft != null)
			{
				if (aircraft.IsTraitDisabled || aircraft.IsTraitPaused || aircraft.ForceLanding || aircraft.ReservedActor != null)
					return false;

				if (aircraft.AtLandAltitude)
					return self.IsIdle && aircraft.HasInfluence();

				return aircraft.Info.CanHover && !aircraft.HasInfluence() &&
					self.World.Map.DistanceAboveTerrain(self.CenterPosition) == aircraft.Info.CruiseAltitude;
			}

			return mobile != null && !mobile.IsTraitDisabled && !mobile.IsTraitPaused && !mobile.IsImmovable &&
				mobile.FromCell == mobile.ToCell && self.Location.Layer == 0 && self.CenterPosition.Z == 0;
		}

		// Action 22 restores the exact position. Start a new group only with
		// idle allies sharing the return cell. An interrupted pair can resume.
		internal void OnReturn(Actor self)
		{
			if (!CanSeparate(self) || !HasReturnSteps(self))
				return;

			Actor neighbour = null;
			// The pair may already have resumed while a third member was still hidden.
			// Rejoin even before contact: the pair's next step can reach this member.
			if (interruptedGroup is { } group && interruptedPosition == self.CenterPosition && group.Contains((self.ActorID, self.Generation)))
				foreach (var (id, generation) in group)
					if (self.World.GetActorById(id) is { } member && member != self && member.Owner == self.Owner &&
						member.Generation == generation && member.TraitOrDefault<PwContactPush>() is { } peer && peer.CanSeparate(member))
					{
						if (peer.resumedGroup == group)
						{
							returnGroup = peer.returnGroup;
							returnGroup.Add(self);
							resumedGroup = group;
							ForgetInterruption();
							neighbour = null;
							break;
						}

						// Keep the saved partner when possible. If it stays hidden or moves
						// away, another touching member can restart the same separation.
						if (member.Location != self.Location && peer.returnGroup is null or { Count: 1 } &&
							peer.interruptedGroup == group && peer.interruptedPosition == member.CenterPosition &&
							(neighbour == null || interruptedPeer == (id, generation)) &&
							Touching(member.CenterPosition - self.CenterPosition, peer.bounds))
							neighbour = member;
					}

			// A second hide can interrupt an idle pair just across a cell edge.
			var candidates = self.World.ActorMap.GetActorsAt(self.Location);
			// Hovering allies have no landing cells. The spatial bins can still be
			// one tick behind when both aircraft return in the same frame.
			if (aircraft != null && aircraft.AtLandAltitude)
				candidates = candidates.Concat(self.World.ActorsHavingTrait<Aircraft>()
					.Where(a => a.Location == self.Location && !a.Trait<Aircraft>().AtLandAltitude));
			if (neighbour != null)
				candidates = candidates.Append(neighbour);
			else if (interruptedGroup == null && interruptedPeer is { } saved && self.World.GetActorById(saved.Id) is { } previous &&
				previous.Generation == saved.Generation && previous.Location != self.Location &&
				previous.TraitOrDefault<PwContactPush>() is { returnGroup: null or { Count: 1 } } partner &&
				partner.interruptedPeer == (self.ActorID, self.Generation))
				candidates = candidates.Append(previous);

			foreach (var other in candidates)
			{
				if (other == self || other.Owner != self.Owner)
					continue;

				var peer = other.TraitOrDefault<PwContactPush>();
				if (peer == null || (peer.aircraft == null) != (aircraft == null) || !peer.CanSeparate(other) ||
					!Touching(other.CenterPosition - self.CenterPosition, peer.bounds))
					continue;

				if (other.Location != self.Location)
				{
					// Frame-end callbacks can hide the pair again before the next tick.
					returnPeer = other;
					peer.returnPeer = self;
				}

				var former = other.Location != self.Location && peer.interruptedGroup == interruptedGroup ? interruptedGroup : null;
				ForgetInterruption();
				peer.ForgetInterruption();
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

				// A step away from the interrupted pair can touch a third ally again.
				// Only rejoin members of this separation that stayed in place.
				if (former != null)
				{
					resumedGroup = peer.resumedGroup = former;
					foreach (var (id, generation) in former)
						if (self.World.GetActorById(id) is { } member && member.Owner == self.Owner &&
							member.Generation == generation &&
							member.TraitOrDefault<PwContactPush>() is { returnGroup: null } sibling &&
							sibling.interruptedGroup == former && sibling.interruptedPosition == member.CenterPosition && sibling.CanSeparate(member))
						{
							sibling.ForgetInterruption();
							sibling.resumedGroup = former;
							returnGroup.Add(member);
							sibling.returnGroup = returnGroup;
						}
				}
			}
		}

		void LeaveGroup(Actor self)
		{
			returnGroup?.Remove(self);
			returnGroup = null;
			resumedGroup = null;
			returnPeer = null;
			returnState = ReturnState.Idle;
		}

		// Another actor can replace either participant in this same frame.
		void INotifyRemovedFromWorld.RemovedFromWorld(Actor self)
		{
			// Both participants can be hidden. Keep the reciprocal IDs until either becomes busy.
			if (!IdleForReturn(self) || !PwHiddenActors.IsHidden(Target.FromActor(self)))
				ForgetInterruption();
			else if (returnGroup != null && Neighbour(self) is { } other && other.Location != self.Location)
			{
				// The last step can clear a third ally before the next peer selection.
				// This actor has left the world, so the peer only sees other contacts.
				var peer = other.Trait<PwContactPush>();
				if (peer.returnPeer == self || peer.Neighbour(other) == null)
				{
					interruptedPeer = (other.ActorID, other.Generation);
					peer.interruptedPeer = (self.ActorID, self.Generation);
				}

				// Snapshot the full group even when the neighbour prefers another
				// partner. Later removals must keep the same snapshot as hidden allies.
				var former = OriginalGroup;
				if (former == null || !returnGroup.TrueForAll(a => a.Trait<PwContactPush>().OriginalGroup == former))
					former = returnGroup.Count > 2 ? returnGroup.Select(a => (a.ActorID, a.Generation)).ToArray() : null;

				if (former != null)
				{
					foreach (var member in returnGroup)
					{
						var participant = member.Trait<PwContactPush>();
						participant.interruptedGroup = former;
						participant.interruptedPosition = member.CenterPosition;
					}
				}
			}

			LeaveGroup(self);
		}

		void INotifyBecomingIdle.OnBecomingIdle(Actor self) => ForgetInterruption();

		void ForgetInterruption()
		{
			interruptedPeer = null;
			interruptedGroup = null;
		}

		Actor Neighbour(Actor self)
		{
			Actor next = null;
			Actor hovering = null;
			foreach (var other in returnGroup)
			{
				if (other == self || other.Owner != self.Owner)
					continue;

				var peer = other.Trait<PwContactPush>();
				if (!peer.CanSeparate(other) || !Touching(other.CenterPosition - self.CenterPosition, peer.bounds) ||
					!HasReturnSteps(self) && !peer.HasReturnSteps(other))
					continue;

				// Native repulsion handles two flyers. Keep a landing pair's
				// reservations independent of any flyer sharing their cell.
				if (peer.aircraft != null && !peer.aircraft.AtLandAltitude)
				{
					if (aircraft.AtLandAltitude && (hovering == null || hovering.ActorID < other.ActorID))
						hovering = other;
					continue;
				}

				if (other == returnPeer)
					return other;
				if (next == null || next.ActorID < other.ActorID)
					next = other;
			}

			return next ?? hovering;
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

		bool TryReturnStep(Actor self, int heading, WVec step)
		{
			var next = self.CenterPosition + step;
			if (TryPosition(self, next))
				return true;

			// An off-centre diagonal can hit a blocked side before reaching
			// the open corner. Advance only the component still inside this cell.
			if (step.X == 0 || step.Y == 0 || self.Location != returnPeer.Location || !CanExit(self, heading))
				return false;

			var cell = self.World.Map.CellContaining(next);
			if (cell.X == self.Location.X && cell.Y != self.Location.Y)
				return TryPosition(self, self.CenterPosition + new WVec(step.X, 0, 0));
			if (cell.Y == self.Location.Y && cell.X != self.Location.X)
				return TryPosition(self, self.CenterPosition + new WVec(0, step.Y, 0));

			return false;
		}

		// Class 3 (Pw.exe 0x45d0c1) moves one pixel each original tick,
		// even while landed. Do not queue a flight or change target types.
		void SeparateAircraft(Actor self)
		{
			if (aircraft.AtLandAltitude && !returnPeer.Trait<PwContactPush>().aircraft.AtLandAltitude)
				return;

			var heading = PwGroundStride.Heading(returnPeer.CenterPosition, self.CenterPosition);
			if (heading < 0)
				heading = self.World.SharedRandom.Next(8);

			// Slide along a blocked landing edge instead of repeatedly trying
			// to enter the occupied cell. Never step back towards the other craft.
			var map = self.World.Map;
			var distance = (self.CenterPosition - returnPeer.CenterPosition).HorizontalLengthSquared;
			ReadOnlySpan<int> turns = [0, 1, -1, 2, -2];
			foreach (var turn in turns)
			{
				var away = PwGroundStride.Direction((heading + turn + 8) % 8);
				var next = self.CenterPosition + new WVec(away.X * Pixel, away.Y * Pixel, 0);
				var cell = map.CellContaining(next);
				if (!map.Contains(cell) || map.DistanceAboveTerrain(next) != map.DistanceAboveTerrain(self.CenterPosition) ||
					(next - returnPeer.CenterPosition).HorizontalLengthSquared <= distance)
					continue;

				if (aircraft.AtLandAltitude && cell != self.Location)
				{
					if (!aircraft.CanLand(cell))
						continue;

					// SetPosition alone keeps the previous landing reservation.
					aircraft.RemoveInfluence();
					aircraft.AddInfluence(cell);
				}

				aircraft.SetPosition(self, next);
				return;
			}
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

			if (aircraft != null)
			{
				SeparateAircraft(self);
				return;
			}

			var peer = returnPeer.Trait<PwContactPush>();
			// Pw.exe 0x45cf94 nudges a neighbour of an active unit by one
			// pixel before the idle/turn/walk handlers (0x45d4cb, 0x45f3a5).
			var heading = peer.returnState != ReturnState.Idle ? AwayHeading(self) : -1;
			if (heading >= 0)
			{
				var away = PwGroundStride.Direction(heading);
				TryReturnStep(self, heading, new WVec(away.X * Pixel, away.Y * Pixel, 0));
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

				if (!TryReturnStep(self, returnHeading, step))
					returnState = ReturnState.Idle;
			}
		}
	}
}
