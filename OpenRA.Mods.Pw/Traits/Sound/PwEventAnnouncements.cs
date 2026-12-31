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

using System;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	static class PwEventAnnouncements
	{
		[FluentReference("name")]
		const string TrainingNotice = "notification-training-completed";

		public static void ResearchCompleted(Player owner)
		{
			if (owner != owner.World.LocalPlayer)
				return;

			// JW2_05 entries 29 to 32 are indexed by the owner's race.
			var clip = owner.Faction.InternalName switch
			{
				"primitive" => "ui-29.wav",
				"elf" => "ui-30.wav",
				"tyrano" => "ui-31.wav",
				"demon" => "ui-32.wav",
				_ => null,
			};

			if (clip != null)
				Game.Sound.Play(SoundType.World, clip);
		}

		public static void ConstructionCompleted(Actor worker)
		{
			PlayCompletionVoice(worker, "Built");
		}

		public static void TrainingCompleted(Actor unit)
		{
			PlayCompletionVoice(unit, "Trained");

			var owner = unit.Owner;
			if (owner != unit.World.LocalPlayer || owner.Spectating)
				return;

			var tooltip = unit.Info.TraitInfos<TooltipInfo>().FirstOrDefault();
			var name = tooltip != null ? FluentProvider.GetMessage(tooltip.Name) : unit.Info.Name;
			TextNotificationsManager.AddFeedbackLine(TrainingNotice, "name", name);
		}

		static void PlayCompletionVoice(Actor unit, string phrase)
		{
			if (unit.Owner != unit.World.LocalPlayer)
				return;

			// The CHR completion cues are head-relative and independent of actor voice playback.
			var voiceSet = unit.TraitsImplementing<IVoiced>()
				.FirstOrDefault(v => v.HasVoice(unit, phrase))?.VoiceSet;
			if (voiceSet == null)
				return;

			var voices = unit.World.Map.Rules.Voices[voiceSet];
			var clip = voices.VoicePools.Value[phrase].GetNext();
			if (clip != null)
				Game.Sound.Play(SoundType.World, voices.DefaultPrefix + clip + voices.DefaultVariant);
		}
	}

	[TraitLocation(SystemActors.Player)]
	[Desc("The local player's attack alert: when one of its units or buildings is hit by another player's actor, the",
		"faction's spoken warning and a marker on the minimap (rings at the place, ExposureRadarWidget draws them). As in",
		"the original, the two are one event: one ten-second wait shared by every unit and building, and the warning plays",
		"whenever a marker is admitted.")]
	public sealed class PwAttackAnnouncementInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) => new PwAttackAnnouncement();
	}

	public sealed class PwAttackAnnouncement : INotifyDamage
	{
		[FluentReference]
		internal const string AttackNotice = "notification-under-attack";

		internal readonly record struct Marker(WPos Position, int StartTick);

		const int CooldownMs = 10000;
		internal const int PresentationDurationMs = 5683;

		// The stock marker starts at a 12-pixel radius and runs for ten eight-frame cycles.
		const int Frames = 8;
		const int Capacity = 16;
		static readonly int Lifetime = PwTime.Ticks(80);
		static readonly int NearbyDistance = WDist.FromCells(15).Length;
		static readonly Color[] RingColors = [Color.FromArgb(156, 4, 0), Color.Red, Color.FromArgb(255, 97, 8)];

		readonly List<Marker> markers = [];
		long nextAlertTime;

		internal IReadOnlyList<Marker> Markers => markers;

		void INotifyDamage.Damaged(Actor self, AttackInfo e)
		{
			var owner = self.Owner;
			var world = self.World;
			// Notifications use the UI channel, so the world sound filter cannot suppress these for us.
			if (owner != world.LocalPlayer || owner.Spectating || Game.Sound.DisableWorldSounds || e.Damage.Value <= 0 ||
				e.Attacker == null || e.Attacker == world.WorldActor || e.Attacker.Owner == owner)
				return;

			// A hunter fighting the wild creature it hunts (prey fights back) is not an attack on the player: no warning, and
			// the cooldown stays open. A wild creature hitting any other unit or building still warns.
			if (self.TraitOrDefault<PwHunter>()?.Hunting == true && PwHunter.IsPrey(self, e.Attacker))
				return;

			var now = Game.RunTime;
			var position = self.CenterPosition;
			if (world.Map.Contains(world.Map.CellContaining(position)) && TryAdd(now, world.WorldTick, position))
			{
				Game.Sound.PlayNotification(world.Map.Rules, owner, "Speech", "BaseAttack", owner.Faction.InternalName);
				TextNotificationsManager.AddFeedbackLine(AttackNotice);
			}
		}

		internal bool TryAdd(long now, int tick, WPos position)
		{
			if (now < nextAlertTime)
				return false;

			// The stock repeat gate advances even when the queue rejects the marker.
			nextAlertTime = now + CooldownMs;
			markers.RemoveAll(m => tick - m.StartTick >= Lifetime);
			if (markers.Count == Capacity || markers.Exists(m => Math.Max(
				Math.Abs(m.Position.X - position.X), Math.Abs(m.Position.Y - position.Y)) < NearbyDistance))
				return false;

			markers.Add(new Marker(position, tick));
			return true;
		}

		// Draw the final frame on the retirement tick.
		internal static int FrameAt(int age) => age < 0 || age > Lifetime ? -1 : Math.Min(age, Lifetime - 1) / PwTime.TicksPerOriginal % Frames;

		internal static int RingCount(int frame) => Math.Min(RingColors.Length, Frames - frame);
		internal static int Radius(int frame, int ring) => 12 - frame - ring;
		internal static Color RingColor(int ring) => RingColors[ring];
	}
}
