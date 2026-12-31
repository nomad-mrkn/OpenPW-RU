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

using System.Collections.Immutable;
using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Resolve overlapping allied CHR rectangles during an attack or after a scripted return.")]
	public sealed class PwContactPushInfo : TraitInfo
	{
		[ActorReference(typeof(PwRectangleArmamentInfo))]
		[FieldLoader.Require]
		[Desc("Actor carrying the shared CHR 0x370 rectangle table.")]
		public readonly string BoundsSource = null;

		[Desc("CHR idle cycle and symmetric walk steps for returns on units without PwGroundStride.")]
		public readonly int ReturnIdleFrames = 0;
		public readonly ImmutableArray<int> ReturnCardinal = [];
		public readonly ImmutableArray<int> ReturnDiagonal = [];

		public override object Create(ActorInitializer init) => new PwContactPush(init.Self, this);
	}

	public sealed partial class PwContactPush : ITick, INotifyCreated, INotifyRemovedFromWorld, INotifyBecomingIdle
	{
		const int Pixel = 32;
		readonly Rectangle bounds;
		readonly PwContactPushInfo info;
		readonly int created;
		Mobile mobile;
		Aircraft aircraft;
		AttackBase[] attacks;

		public PwContactPush(Actor self, PwContactPushInfo info)
		{
			this.info = info;
			created = self.World.WorldTick;
			if (info.ReturnIdleFrames < 0 || (info.ReturnIdleFrames == 0) != info.ReturnCardinal.IsEmpty ||
				info.ReturnCardinal.Length != info.ReturnDiagonal.Length)
				throw new YamlException("PwContactPush requires an idle count and matching return step sequences.");

			var table = self.World.Map.Rules.Actors[info.BoundsSource].TraitInfo<PwRectangleArmamentInfo>().Bounds;
			table.TryGetValue(self.Info.Name, out bounds);
		}

		void INotifyCreated.Created(Actor self)
		{
			mobile = self.TraitOrDefault<Mobile>();
			aircraft = self.TraitOrDefault<Aircraft>();
			attacks = self.TraitsImplementing<AttackBase>().ToArray();
		}

		bool Touching(WVec delta, Rectangle other) =>
			delta.X < (bounds.Right - other.Left) * Pixel && delta.X > (bounds.Left - other.Right) * Pixel &&
			delta.Y < (bounds.Bottom - other.Top) * Pixel && delta.Y > (bounds.Top - other.Bottom) * Pixel;

		int lastPush = -1;

		void ITick.Tick(Actor self)
		{
			if (returnGroup != null)
				AdvanceReturn(self);

			Push(self);
		}

		internal void Push(Actor self)
		{
			if (lastPush == self.World.WorldTick)
				return;

			lastPush = self.World.WorldTick;
			var phase = (self.CurrentActivity as MeleeAttack)?.WorkerContactPhase;
			if (self.World.WorldTick % PwTime.TicksPerOriginal != (phase ?? 0) || self.IsIdle || self.IsDead || bounds.Width == 0 ||
				PwHold.IsHolding(self))
				return;

			// A ranged approach uses free pixel steps. Leave ordinary melee
			// pathfinding in control of its cells until the attacker takes aim.
			var engaging = mobile != null && self.CurrentActivity is IMeleeEngagement { Engaged: not null };
			if (!attacks.Any(a => !a.IsTraitPaused && !a.IsTraitDisabled &&
				(a.IsAiming || phase.HasValue || engaging && a.GetMaximumRange() >= WDist.FromCells(3))))
				return;

			if (mobile != null)
			{
				if (mobile.IsTraitPaused || mobile.IsTraitDisabled || mobile.IsImmovable || mobile.FromCell != mobile.ToCell ||
					self.Location.Layer != 0 || self.CenterPosition.Z != 0)
					return;
			}
			else if (aircraft == null || aircraft.IsTraitDisabled || aircraft.IsTraitPaused || aircraft.ForceLanding ||
				self.World.Map.DistanceAboveTerrain(self.CenterPosition) != aircraft.Info.CruiseAltitude)
				return;

			// A stationary attacker still receives a one-pixel contact step in
			// the original. Resolve just one neighbour in stable actor order.
			Actor contact = null;
			var pos = self.CenterPosition;
			foreach (var other in self.World.FindActorsInCircle(pos, WDist.FromCells(4)))
			{
				if (other == self || other.IsDead || !other.IsInWorld || other.Owner != self.Owner ||
					other.Location.Layer != self.Location.Layer || contact != null && contact.ActorID > other.ActorID)
					continue;

				var peer = other.TraitOrDefault<PwContactPush>();
				// Unarmed transports participate only in scripted return spacing.
				if (peer == null || peer.bounds.Width == 0 || (peer.aircraft == null) != (aircraft == null) ||
					peer.aircraft != null && peer.attacks.Length == 0 || !Touching(other.CenterPosition - pos, peer.bounds))
					continue;

				contact = other;
			}

			if (contact == null)
				return;

			var away = PwWorkerSpacing.Away(self, contact);

			TryPosition(self, pos + new WVec(away.X * Pixel, away.Y * Pixel, 0));
		}

		SubCell AvailableSubCell(CPos cell) =>
			mobile.CanExistInCell(cell) && mobile.CanStayInCell(cell)
				? mobile.GetAvailableSubCell(cell, mobile.ToSubCell) : SubCell.Invalid;

		bool TryPosition(Actor self, WPos next)
		{
			var cell = self.World.Map.CellContaining(next);
			if (!self.World.Map.Contains(cell) || self.World.Map.DistanceAboveTerrain(next) != self.World.Map.DistanceAboveTerrain(self.CenterPosition))
				return false;

			if (aircraft != null)
			{
				aircraft.SetPosition(self, next);
				return true;
			}

			if (cell != self.Location)
			{
				var sub = AvailableSubCell(cell);
				if (sub == SubCell.Invalid)
					return false;

				mobile.SetLocation(cell, sub, cell, sub);
			}

			mobile.SetCenterPosition(self, next);
			return true;
		}
	}
}
