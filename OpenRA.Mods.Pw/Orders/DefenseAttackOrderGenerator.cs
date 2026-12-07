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
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Orders;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Orders
{
	public class DefenseAttackOrderGenerator(Actor tower, PwDefenseAttack defense) : IOrderGenerator
	{
		public Actor Tower => tower;
		MouseButton IOrderGenerator.ActionButton => TargetingButtons.Confirm;

		Actor TargetAt(World world, int2 worldPixel) => world.ScreenMap.ActorsAtMouse(worldPixel)
			.Select(a => a.Actor).FirstOrDefault(a => defense.CanTarget(tower, a));

		IEnumerable<Order> IOrderGenerator.Order(World world, CPos cell, int2 worldPixel, MouseInput mi)
		{
			if (TargetingButtons.IsCancel(mi))
				world.CancelInputMode();
			else if (TargetingButtons.IsConfirm(mi))
			{
				var target = TargetAt(world, worldPixel);
				world.CancelInputMode();
				if (target != null)
					yield return new Order(PwDefenseAttack.OrderID, tower, Target.FromActor(target), false);
				else if (defense.CanAim(tower))
					TextNotificationsManager.AddTransientLine(tower.Owner, "notification-defense-invalid-target");
			}
		}

		void IOrderGenerator.Tick(World world)
		{
			if (!defense.CanAim(tower))
				world.CancelInputMode();
		}

		void IOrderGenerator.SelectionChanged(World world, IEnumerable<Actor> selected)
		{
			if (!selected.Contains(tower))
				world.CancelInputMode();
		}

		string IOrderGenerator.GetCursor(World world, CPos cell, int2 worldPixel, MouseInput mi) =>
			TargetAt(world, worldPixel) != null ? "attack" : "generic-blocked";

		IEnumerable<IRenderable> IOrderGenerator.Render(WorldRenderer wr, World world) => [];
		IEnumerable<IRenderable> IOrderGenerator.RenderAboveShroud(WorldRenderer wr, World world) => [];
		IEnumerable<IRenderable> IOrderGenerator.RenderAnnotations(WorldRenderer wr, World world) => [];
		bool IOrderGenerator.HandleKeyPress(KeyInput e) => false;
		void IOrderGenerator.Deactivate() { }
	}
}
