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
	static class PwEventAnnouncements
	{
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
	[Desc("Plays the local player's faction warning when a unit or building is attacked.")]
	public sealed class PwAttackAnnouncementInfo : TraitInfo
	{
		public override object Create(ActorInitializer init) => new PwAttackAnnouncement();
	}

	public sealed class PwAttackAnnouncement : INotifyDamage
	{
		const int CooldownMs = 10000;
		long nextAlertTime;

		void INotifyDamage.Damaged(Actor self, AttackInfo e)
		{
			var owner = self.Owner;
			var world = self.World;
			if (owner != world.LocalPlayer || owner.Spectating || e.Damage.Value <= 0 ||
				e.Attacker == null || e.Attacker == world.WorldActor || e.Attacker.Owner == owner)
				return;

			var now = Game.RunTime;
			if (now < nextAlertTime || !world.Map.Contains(world.Map.CellContaining(self.CenterPosition)))
				return;

			nextAlertTime = now + CooldownMs;
			Game.Sound.PlayNotification(world.Map.Rules, owner, "Speech", "BaseAttack", owner.Faction.InternalName);
		}
	}
}
