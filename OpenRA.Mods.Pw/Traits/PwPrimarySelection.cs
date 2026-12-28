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
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits.Render;
using OpenRA.Mods.Pw.Warheads;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Traits
{
	public sealed class PwPrimarySelectionInfo : SelectionInfo
	{
		public override object Create(ActorInitializer init) => new PwPrimarySelection();
	}

	public sealed class PwPrimarySelection : Selection
	{
		Actor primary;
		int selectionHash;

		internal Actor Primary => selectionHash == Hash ? primary : Actors.FirstOrDefault();
		internal Actor Clicked { get; set; }
		internal IEnumerable<Actor> SameType { get; set; }
		internal bool FromMouse { get; set; }
		internal bool KeepSelection { get; set; }

		void Set(Actor actor)
		{
			primary = actor;
			selectionHash = Hash;
		}

		public override void Combine(World world, IEnumerable<Actor> newSelection, bool isCombine, bool isClick)
		{
			// Let the controller finish the click without resetting the building's command panel.
			if (KeepSelection)
				return;

			var previous = Primary;
			base.Combine(world, SameType ?? newSelection, SameType == null && isCombine, SameType == null && isClick);
			if (!FromMouse)
				return;

			if (Clicked != null && isCombine && previous != null && Contains(previous) && SameType == null)
				Set(previous);
			else if (Clicked != null && Contains(Clicked))
				Set(Clicked);
			else
				Rank();
		}

		internal void Rank()
		{
			// Converted Primitive 1's sampled actors keep their reference chain order by ActorID.
			Set(Actors.Count == 0 ? null : Actors.OrderBy(a => a.ActorID).MaxBy(Score));
		}

		static uint Score(Actor actor)
		{
			var health = actor.TraitOrDefault<Health>();
			var mana = actor.TraitOrDefault<PwMana>();
			var weapon = actor.TraitsImplementing<Armament>().FirstOrDefault()?.Weapon;
			var attack = weapon?.Warheads.OfType<SubtractArmorDamageWarhead>().FirstOrDefault()?.Damage ?? 0;
			var armor = actor.TraitsImplementing<PwArmor>().Sum(a => a.Value);
			var bonuses = actor.TraitsImplementing<IPwStatBonus>().Sum(b => b.AttackBonus + b.ArmorBonus);
			// The original adds an unidentified sixth field, observed as zero in the reference cases.
			return unchecked((uint)(PwPlacedStats.HealthLimit(actor, health) + (mana?.Max ?? 0) + (mana?.Mana ?? 0) + attack + armor + bonuses));
		}
	}

	public sealed class PwControlGroupsInfo : ControlGroupsInfo
	{
		public override object Create(ActorInitializer init) => new PwControlGroups(init.World, this);
	}

	public sealed class PwControlGroups : ControlGroups, IControlGroups, IRenderAnnotations
	{
		readonly World world;

		public PwControlGroups(World world, ControlGroupsInfo info) : base(world, info) { this.world = world; }

		void IControlGroups.SelectControlGroup(int group)
		{
			SelectControlGroup(group);
			((PwPrimarySelection)world.Selection).Rank();
		}

		bool IRenderAnnotations.SpatiallyPartitionable => false;

		IEnumerable<IRenderable> IRenderAnnotations.RenderAnnotations(Actor self, WorldRenderer wr)
		{
			if (!Ui.WidgetsVisible || world.LocalPlayer == null || world.RenderPlayer != world.LocalPlayer)
				yield break;

			// The original keeps group numbers on unselected units too.
			var top = wr.Viewport.TopLeft;
			var bottom = wr.Viewport.BottomRight;
			for (var i = 0; i < Groups.Length; i++)
				foreach (var member in GetActorsInControlGroup(i))
				{
					if (member.IsDead || member.Owner != world.LocalPlayer || world.FogObscures(member))
						continue;

					var center = member.CenterPosition;
					var ground = center - new WVec(0, 0, world.Map.DistanceAboveTerrain(center).Length);
					var point = wr.ScreenPxPosition(ground);
					if (point.X < top.X || point.X > bottom.X || point.Y < top.Y || point.Y > bottom.Y)
						continue;

					yield return new PwWithTextDecoration.FootMarker(ground, Game.Renderer.Fonts["TinyBold"], Groups[i],
						Color.FromArgb(255, 243, 204));
				}
		}
	}
}
