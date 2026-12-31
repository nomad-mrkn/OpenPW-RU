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

using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("The original's Stop or Hold command (its manual, Unitcontrol.htm; key H): the unit stops where it is and stays,",
		"attacking only enemies within its weapons' range, until it gets another order. Holding puts its AutoTarget in the",
		"Defend stance (fire, don't move) and the next order puts the stance back. A holding unit doesn't hunt.",
		"PwGuard stops the unit and permits pursuit without queuing a return or escort.")]
	public class PwHoldInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) { return new PwHold(); }
	}

	public class PwHold : INotifyCreated, IResolveOrder, INotifyOwnerChanged, IDisableEnemyAutoTarget
	{
		public const string OrderID = "PwHold";
		public const string GuardOrderID = "PwGuard";

		AutoTarget autoTarget;
		UnitStance? previous;

		void INotifyCreated.Created(Actor self) => autoTarget = self.TraitOrDefault<AutoTarget>();

		public bool Holding { get; private set; }
		public bool Guarding { get; private set; }

		public static bool IsHolding(Actor actor) => actor.TraitOrDefault<PwHold>()?.Holding ?? false;

		// A scan without pursuit must skip targets outside contact. Otherwise
		// AttackMove can select the same unreachable actor again on every tick.
		bool IDisableEnemyAutoTarget.DisableEnemyAutoTarget(Actor self, Actor attacker)
		{
			if (attacker.TraitOrDefault<AutoTarget>() is not { IsTraitDisabled: false, AllowMove: false } ||
				attacker.TraitOrDefault<PwMeleeAttack>() == null)
				return false;

			var target = Target.FromActor(self);
			return PwMeleeAttack.StationaryReach(attacker, target) is { } reach &&
				!reach.IsInOrderedRange(attacker.CenterPosition, target, reach.MaxRange());
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString is OrderID or GuardOrderID)
			{
				self.CancelActivity();
				Holding = order.OrderString == OrderID;
				Guarding = order.OrderString == GuardOrderID;
				if (autoTarget != null)
				{
					previous ??= autoTarget.Stance;
					autoTarget.SetStance(self, Holding ? UnitStance.Defend : UnitStance.AttackAnything);
				}

				return;
			}

			EndPositionOrder(self, order.OrderString != "SetUnitStance");
		}

		void EndPositionOrder(Actor self, bool restore)
		{
			Holding = false;
			Guarding = false;
			if (restore && previous.HasValue)
				autoTarget.SetStance(self, previous.Value);

			previous = null;
		}

		void INotifyOwnerChanged.OnOwnerChanged(Actor self, Player oldOwner, Player newOwner)
			=> EndPositionOrder(self, true);
	}
}
