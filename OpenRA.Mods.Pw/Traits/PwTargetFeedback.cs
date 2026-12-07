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
using OpenRA.Effects;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.World)]
	public class PwTargetFeedbackInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) { return new PwTargetFeedback(); }
	}

	public class PwTargetFeedback : INotifyOrderIssued
	{
		static readonly Color GatherColor = Color.FromArgb(75, 205, 252);
		static readonly Color AttackColor = Color.FromArgb(255, 102, 72);

		bool INotifyOrderIssued.OrderIssued(World world, string order, Target target)
		{
			if (target.Type != TargetType.Actor || !IsVisible(target.Actor))
				return false;

			if (order == BerryGatherer.OrderID && target.Actor.Info.HasTraitInfo<BerryBushInfo>())
				Flash(world, target.Actor, GatherColor);
			else if (order is "Attack" or "ForceAttack")
				ConfirmAttack(world, target.Actor);
			else
				return false;

			return true;
		}

		internal static void ConfirmAttack(World world, Actor target) => Flash(world, target, AttackColor);

		static bool IsVisible(Actor actor) =>
			actor.IsInWorld && !actor.IsDead && !actor.World.FogObscures(actor);

		static void Flash(World world, Actor target, Color color)
		{
			world.AddFrameEndTask(w =>
			{
				if (!IsVisible(target))
					return;

				w.RemoveAll(e => e is TargetPulse pulse && pulse.Target == target);
				w.Add(new TargetPulse(target, color));
			});
		}

		sealed class TargetPulse(Actor target, Color color) : IEffect
		{
			public Actor Target => target;
			int elapsed;

			public void Tick(World world)
			{
				elapsed += world.Timestep;
				if (elapsed >= 330 || !IsVisible(target))
					world.AddFrameEndTask(w => w.Remove(this));
			}

			public IEnumerable<IRenderable> Render(WorldRenderer renderer)
			{
				if ((elapsed < 110 || elapsed is >= 220 and < 330) && IsVisible(target))
					foreach (var renderable in target.Render(renderer))
						if (!renderable.IsDecoration && renderable is IModifyableRenderable sprite)
							yield return sprite.WithTint(color.ToVector3(), sprite.TintModifiers | TintModifiers.ReplaceColor)
								.WithAlpha(sprite.Alpha * 0.6f);
			}
		}
	}
}
