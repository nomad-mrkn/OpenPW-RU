#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the
 * License, or (at your option) any later version. For more information, see COPYING.
 */
#endregion

using System;
using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("Shows the local player's attack alerts on the minimap.")]
	public sealed class PwMinimapAttackIndicatorInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) => new PwMinimapAttackIndicator();
	}

	public sealed class PwMinimapAttackIndicator : INotifyDamage
	{
		internal readonly record struct Marker(WPos Position, int StartTick);

		const int CooldownMs = 10000;
		const int Lifetime = 80 * PwTime.TicksPerOriginal;
		const int Frames = 8;
		const int Capacity = 16;
		static readonly int NearbyDistance = WDist.FromCells(15).Length;

		static readonly Color[] RingColors = [Color.FromArgb(156, 4, 0), Color.Red, Color.FromArgb(255, 97, 8)];

		readonly List<Marker> markers = [];
		long nextAlertTime;

		internal IReadOnlyList<Marker> Markers => markers;

		internal static bool CanShow(Player local, Player viewer) => local != null && local == viewer && !local.Spectating;

		void INotifyDamage.Damaged(Actor self, AttackInfo e)
		{
			var world = self.World;
			var local = world.LocalPlayer;
			if (local == null || local.Spectating || self.Owner != local
				|| e.Attacker == null || e.Attacker == world.WorldActor || e.Attacker.Owner == local || e.Damage.Value <= 0)
				return;

			var position = self.CenterPosition;
			if (world.Map.Contains(world.Map.CellContaining(position)) && TryAdd(Game.RunTime, world.WorldTick, position))
				PwEventAnnouncements.UnderAttack(local);
		}

		internal bool TryAdd(long now, int tick, WPos position)
		{
			if (now < nextAlertTime)
				return false;

			// The repeat gate consumes the notification even if its position is already marked.
			nextAlertTime = now + CooldownMs;
			markers.RemoveAll(m => tick - m.StartTick >= Lifetime);
			if (markers.Count == Capacity || markers.Exists(m => Math.Max(
				Math.Abs(m.Position.X - position.X), Math.Abs(m.Position.Y - position.Y)) < NearbyDistance))
				return false;

			markers.Add(new Marker(position, tick));
			return true;
		}

		internal static int FrameAt(int age)
		{
			if (age < 0 || age > Lifetime)
				return -1;

			// The retirement pass still paints the last frame once.
			return Math.Min(age, Lifetime - 1) / PwTime.TicksPerOriginal % Frames;
		}

		internal static int2 Project(MPos position, Rectangle bounds, Rectangle mapRect, float mapScale)
		{
			return new int2(mapRect.X + (int)(mapScale * (position.U - bounds.Left)),
				mapRect.Y + (int)(mapScale * (position.V - bounds.Top)));
		}

		internal static int RingCount(int frame) => Math.Min(RingColors.Length, Frames - frame);
		internal static int Radius(int frame, int ring) => 12 - frame - ring;
		internal static Color RingColor(int ring) => RingColors[ring];
	}
}
