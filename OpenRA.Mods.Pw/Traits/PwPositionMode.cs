#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3
 * of the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Guard and Hold Position commands for units that expose those commands on the panel.")]
	public class PwPositionModeInfo : TraitInfo, Requires<IMoveInfo>
	{
		public override object Create(ActorInitializer init) => new PwPositionMode();
	}

	public class PwPositionMode : IResolveOrder, INotifyOwnerChanged, ISync
	{
		public const string GuardOrder = "PwGuardPosition";
		public const string HoldOrder = "PwHoldPosition";

		[VerifySync]
		public bool Holding { get; private set; }

		[VerifySync]
		int previousStance;

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			switch (order.OrderString)
			{
				case HoldOrder:
					self.CancelActivity();
					if (Holding)
						return;

					Holding = true;
					var autoTarget = self.TraitOrDefault<AutoTarget>();
					if (autoTarget != null)
					{
						previousStance = (int)autoTarget.Stance;
						autoTarget.SetStance(self, UnitStance.Defend);
					}

					break;
				case GuardOrder:
					self.CancelActivity();
					ReleaseHold(self);
					break;
				case "Move":
				case "Attack":
				case "ForceAttack":
				case "AttackMove":
				case "AssaultMove":
				case "Guard":
				case "Stop":
				case PwPatrol.OrderID:
				case BerryGatherer.OrderID:
				case Builder.OrderID:
				case Builder.ResumeOrderID:
				case Builder.RepairOrderID:
					ReleaseHold(self);
					break;
				case "SetUnitStance":
					Holding = false;
					break;
			}
		}

		void ReleaseHold(Actor self)
		{
			if (!Holding)
				return;

			Holding = false;
			self.TraitOrDefault<AutoTarget>()?.SetStance(self, (UnitStance)previousStance);
		}

		void INotifyOwnerChanged.OnOwnerChanged(Actor self, Player oldOwner, Player newOwner) => Holding = false;
	}
}
