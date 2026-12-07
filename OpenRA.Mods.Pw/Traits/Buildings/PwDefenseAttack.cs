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

using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Lets a finished defense building explicitly attack a visible actor, including an allied actor.")]
	public class PwDefenseAttackInfo : TraitInfo, Requires<AttackOmniInfo>
	{
		public override object Create(ActorInitializer init) { return new PwDefenseAttack(init.Self); }
	}

	public class PwDefenseAttack : IResolveOrder
	{
		public const string OrderID = "PwDefenseAttack";

		readonly AttackOmni attack;

		public PwDefenseAttack(Actor self)
		{
			attack = self.Trait<AttackOmni>();
		}

		public bool CanAim(Actor self) => self.IsInWorld && !self.IsDead && !self.WillDispose && !attack.IsTraitDisabled;

		public bool CanTarget(Actor self, Actor victim)
		{
			if (!CanAim(self) || victim == self || !victim.IsInWorld || victim.IsDead || victim.WillDispose
				|| !victim.CanBeViewedByPlayer(self.Owner))
				return false;

			var target = Target.FromActor(victim);
			return target.IsValidFor(self) && attack.ChooseArmamentsForTarget(target, true).Any();
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString != OrderID || order.Target.Type != TargetType.Actor || !CanTarget(self, order.Target.Actor)
				|| !attack.IsReachableTarget(order.Target, false))
				return;

			attack.AttackTarget(order.Target, AttackSource.Default, false, false, true, attack.Info.TargetLineColor);
			self.ShowTargetLines();
		}
	}
}
