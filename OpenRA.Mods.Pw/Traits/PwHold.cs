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
	[Desc("The original's Stop or Hold command (its manual, Unitcontrol.htm; key H): the unit stops where it is and stays,",
		"attacking only enemies within its weapons' range, until it gets another order. Holding puts its AutoTarget in the",
		"Defend stance (fire, don't move) and the next order puts the stance back. A holding unit doesn't hunt.")]
	public class PwHoldInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) { return new PwHold(); }
	}

	public class PwHold : INotifyCreated, IResolveOrder, INotifyOwnerChanged
	{
		public const string OrderID = "PwHold";

		AutoTarget autoTarget;
		UnitStance previous;

		void INotifyCreated.Created(Actor self) => autoTarget = self.TraitOrDefault<AutoTarget>();

		public bool Holding { get; private set; }

		public static bool IsHolding(Actor actor) => actor.TraitOrDefault<PwHold>()?.Holding ?? false;

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString == OrderID)
			{
				self.CancelActivity();
				if (Holding)
					return;

				Holding = true;
				if (autoTarget != null)
				{
					previous = autoTarget.Stance;
					autoTarget.SetStance(self, UnitStance.Defend);
				}

				return;
			}

			if (!Holding)
				return;

			// Any other order ends the hold. A stance the player sets stays; otherwise the stance from before comes back.
			Holding = false;
			if (autoTarget != null && order.OrderString != "SetUnitStance")
				autoTarget.SetStance(self, previous);
		}

		void INotifyOwnerChanged.OnOwnerChanged(Actor self, Player oldOwner, Player newOwner)
		{
			if (!Holding)
				return;

			Holding = false;
			autoTarget?.SetStance(self, previous);
		}
	}
}
