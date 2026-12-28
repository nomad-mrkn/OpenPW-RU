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
using OpenRA.Mods.Pw.Orders;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("A unit sent with a group to a spot of its own (PwGroupMove) that stopped short of it goes the rest of the way. The",
		"engine's move ends where others block the unit within 8 cells of its destination; once idle there, it tries again",
		"every RetryInterval if the spot is free, up to MaxTries times, until it gets another order or attacks. Not for",
		"units sent to one cell together, which would push each other off it without end.")]
	public class PwMoveFinishInfo : TraitInfo, Requires<MobileInfo>
	{
		[Desc("Ticks between tries.")]
		public readonly int RetryInterval = PwTime.Ticks(5);

		[Desc("Tries before it stays where it is.")]
		public readonly int MaxTries = 20;

		[Desc("Farthest it goes on from, in cells. Beyond the engine's 8 something else kept it from getting there.")]
		public readonly int MaxDistance = 12;

		public override object Create(ActorInitializer init) { return new PwMoveFinish(init.Self, this); }
	}

	public class PwMoveFinish : IResolveOrder, INotifyIdle, INotifyAttack
	{
		readonly PwMoveFinishInfo info;
		readonly Mobile mobile;

		// Its spot from the last order, until it is there or gives up.
		CPos? spot;
		int tries;
		int ticksToRetry;

		public PwMoveFinish(Actor self, PwMoveFinishInfo info)
		{
			this.info = info;
			mobile = self.Trait<Mobile>();
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString == "Move" && order.ExtraData == PwGroupMove.OwnSpot && order.Target.Type == TargetType.Terrain)
			{
				spot = self.World.Map.CellContaining(order.Target.CenterPosition);
				tries = 0;
				ticksToRetry = 0;
			}
			else if (!order.Queued)
				spot = null;
		}

		void INotifyIdle.TickIdle(Actor self)
		{
			if (spot == null || --ticksToRetry > 0)
				return;

			ticksToRetry = info.RetryInterval;
			if (self.Location == spot || ++tries > info.MaxTries || (self.Location - spot.Value).LengthSquared > info.MaxDistance * info.MaxDistance)
			{
				spot = null;
				return;
			}

			// Another of the group may stand there for now, on the way to its own.
			if (mobile.CanEnterCell(spot.Value, self, BlockedByActor.Stationary))
				self.QueueActivity(mobile.MoveTo(spot.Value, targetLineColor: mobile.Info.TargetLineColor));
		}

		// It found something to fight: it doesn't walk back afterwards.
		void INotifyAttack.PreparingAttack(Actor self, in Target target, Armament a, Barrel barrel) => spot = null;
		void INotifyAttack.Attacking(Actor self, in Target target, Armament a, Barrel barrel) { }
	}
}
