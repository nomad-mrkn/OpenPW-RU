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
using OpenRA.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Separate workers that overlap after a shared ground move.")]
	public class PwWorkerSpacingInfo : TraitInfo, Requires<MobileInfo>, Requires<PwGroundStrideInfo>
	{
		[FieldLoader.Require]
		public readonly int2 Origin = int2.Zero;

		[FieldLoader.Require]
		public readonly WDist Width = WDist.Zero;

		[FieldLoader.Require]
		public readonly WDist Height = WDist.Zero;

		public override object Create(ActorInitializer init) => new PwWorkerSpacing(this, init.Self, init.GetOrDefault<PwWorkerPlacementInit>());
	}

	public partial class PwWorkerSpacing : IResolveOrder, INotifyOwnerChanged, INotifyRemovedFromWorld,
		INotifyIdle, IWrapMove, ITick, ISync
	{
		readonly PwWorkerSpacingInfo info;
		readonly Mobile mobile;

		[VerifySync]
		int waitingFor;

		public PwWorkerSpacing(PwWorkerSpacingInfo info, Actor self, PwWorkerPlacementInit placement)
		{
			this.info = info;
			gait = self.Info.TraitInfo<PwGroundStrideInfo>();
			mobile = self.Trait<Mobile>();
			counter = placement?.Counter ?? 0;
			pixelPosition = placement != null;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			waitingFor = 0;
			if (order.OrderString == PwHold.OrderID && state == 21 && Contact(self, self.CenterPosition) is { } peer)
			{
				neighbor = peer;
				settlingHold = true;
			}
			else if (order.OrderString is "Stop" or PwHold.OrderID or PwHunter.OrderID)
				EndWalk();

			// The two workers have distinct destinations inside one map cell. Mobile
			// takes them to that cell, choosing available subcells in arrival order.
			if (order.OrderString != "Move" || order.Target.Type != TargetType.Terrain ||
				!order.Target.IsValidFor(self) || mobile.IsTraitDisabled || !mobile.Info.LocomotorInfo.SharesCell)
				return;

			var cell = self.World.Map.CellContaining(order.Target.CenterPosition);
			if (!self.World.Map.Contains(cell) ||
				(!mobile.Info.LocomotorInfo.MoveIntoShroud && !self.Owner.Shroud.IsExplored(cell)))
				return;

			var partner = order.ExtraActors is [Actor actor] ? actor : null;
			var first = self.World.Map.CenterOfSubCell(cell, SubCell.First) == order.Target.CenterPosition;
			if (TryWalk(self, order, cell) || !first && partner == null)
				return;

			var owner = self.Owner;
			void Arrived()
			{
				if (self.Owner != owner || self.CurrentActivity?.NextActivity != null || self.Location != cell || !CanSettle(self))
					return;

				var other = partner != null && self != partner && partner.IsInWorld && !partner.IsDead && partner.Owner == self.Owner
					? partner.TraitOrDefault<PwWorkerSpacing>() : null;
				if (other != null && other.waitingFor == self.ActorID)
				{
					other.waitingFor = 0;
					if (partner.IsIdle && partner.Location == cell && other.CanSettle(partner) && Overlap(self.CenterPosition, partner.CenterPosition))
						Separate(self, partner, other, cell);

					return;
				}

				if (first && mobile.ToSubCell != SubCell.First && !self.World.ActorMap.AnyActorsAt(cell, SubCell.First))
				{
					mobile.SetLocation(cell, SubCell.First, cell, SubCell.First);
					self.QueueActivity(mobile.LocalMove(self, self.CenterPosition, self.World.Map.CenterOfSubCell(cell, SubCell.First)));
					// The other worker can arrive during this move. Publish readiness only once stationary.
					if (other != null)
						self.QueueActivity(new CallFunc(Arrived));
				}
				else if (other != null)
					waitingFor = (int)partner.ActorID;
			}

			self.QueueActivity(new CallFunc(Arrived));
		}

		void INotifyOwnerChanged.OnOwnerChanged(Actor self, Player oldOwner, Player newOwner)
		{
			waitingFor = 0;
			EndWalk();
		}

		bool CanSettle(Actor self, bool allowHold = false) =>
			!mobile.IsTraitDisabled && !mobile.IsTraitPaused && !mobile.IsImmovable && (allowHold || !PwHold.IsHolding(self));

		bool Overlap(WPos a, WPos b) =>
			Math.Abs(a.X - b.X) < info.Width.Length && Math.Abs(a.Y - b.Y) < info.Height.Length;

		void Separate(Actor self, Actor partner, PwWorkerSpacing other, CPos cell)
		{
			var actors = self.World.ActorMap;
			var map = self.World.Map;

			// Restore the horizontal rank from the order generator. Keep both actors
			// on real subcells so the next move starts from the visible positions.
			var left = self.ActorID < partner.ActorID ? self : partner;
			var right = left == self ? partner : self;
			var lm = left == self ? mobile : other.mobile;
			var rm = right == self ? mobile : other.mobile;
			var west = cell + new CVec(-1, 0);
			if (!map.Contains(west) || !lm.CanStayInCell(west) || !lm.CanEnterCell(west))
				return;

			bool Blocks(Actor a) => a != self && a != partner;
			var slots = Enumerable.Range(1, map.Grid.SubCellOffsets.Length - 1).Select(i => (SubCell)i);
			var center = map.CenterOfCell(cell);
			var choices =
				from l in slots
				let lp = map.CenterOfSubCell(west, l)
				where lp.X > map.CenterOfCell(west).X && !actors.AnyActorsAt(west, l, Blocks)
				from r in slots
				let rp = map.CenterOfSubCell(cell, r)
				where rp.X >= center.X && !actors.AnyActorsAt(cell, r, Blocks) && !Overlap(lp, rp)
				orderby (lp - left.CenterPosition).HorizontalLengthSquared + (rp - right.CenterPosition).HorizontalLengthSquared
				select (l, r, lp, rp);
			foreach (var (l, r, lp, rp) in choices)
			{
				lm.SetLocation(west, l, west, l);
				rm.SetLocation(cell, r, cell, r);
				left.QueueActivity(lm.LocalMove(left, left.CenterPosition, lp));
				if (right.CenterPosition != rp)
					right.QueueActivity(rm.LocalMove(right, right.CenterPosition, rp));
				break;
			}
		}
	}
}
