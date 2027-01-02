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
using OpenRA.GameRules;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.AudioLoaders;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.World)]
	[Desc("Plays the local player's race music the way Pw.exe does (docs/game/rules.md, Music): the race's start tune ",
		"once, then its battle tracks in turn. Picking a track in the music player hands over to MusicPlaylist; ",
		"observers hear the plain playlist. List it after MusicPlaylist.")]
	public class PwRaceMusicInfo : TraitInfo, Requires<MusicPlaylistInfo>
	{
		[Desc("The tune played at the start of a game, by faction.")]
		public readonly Dictionary<string, string> Start = [];

		[Desc("The tracks played in turn after the start tune, by faction.")]
		public readonly Dictionary<string, string[]> Battle = [];

		[Desc("The score screen tune after a victory, by faction.")]
		public readonly Dictionary<string, string> Victory = [];

		[Desc("A map narration track. During a campaign briefing it plays alongside the race music.")]
		public readonly string Intro = "intro";

		public override object Create(ActorInitializer init) { return new PwRaceMusic(this); }
	}

	public class PwRaceMusic : IPostWorldLoaded, INotifyGameLoaded, INotifyActorDisposing, IGameOver
	{
		readonly PwRaceMusicInfo info;
		MusicPlaylist playlist;
		World world;
		MusicInfo[] battle;
		int next;
		ISound briefingVoice;
		bool showingBriefing;
		bool battlePending;
		bool battleEnded;

		public PwRaceMusic(PwRaceMusicInfo info)
		{
			this.info = info;
		}

		void IPostWorldLoaded.PostWorldLoaded(World world, WorldRenderer wr)
		{
			if (!world.IsLoadingGameSave && !PwBriefingLogic.WillShow(world))
				Begin(world, false);
		}

		void INotifyGameLoaded.GameLoaded(World world)
		{
			Begin(world, false);
		}

		void IGameOver.GameOver(World world)
		{
			if (world.IsLoadingGameSave || world.LocalPlayer?.PlayerActor.TraitOrDefault<PwCampaignOutro>()?.Interactive == true)
				return;

			PlayScoreMusic();
		}

		internal void PlayScoreMusic()
		{
			var player = world.LocalPlayer;
			if (player?.WinState == WinState.Won && info.Victory.TryGetValue(player.Faction.InternalName, out var name)
				&& Track(name) is MusicInfo tune)
			{
				playlist.SetBackgroundMusic(tune);
				if (!playlist.CurrentSongIsBackground)
					playlist.Stop();
			}
		}

		void INotifyActorDisposing.Disposing(Actor self)
		{
			battlePending = false;
			EndBriefing();
		}

		internal void BeginBriefing(World world) => Begin(world, true);

		public void EndBriefing()
		{
			if (briefingVoice != null && !briefingVoice.Complete)
				Game.Sound.StopSound(briefingVoice);
			briefingVoice = null;
			showingBriefing = false;
			if (battlePending)
			{
				battlePending = false;
				PlayNext();
			}
		}

		// The current tune may finish under the victory cue or the story.
		// Stock waits for the score screen before starting another one.
		internal void EndBattle()
		{
			battleEnded = true;
			battle = [];

			// The simulation continues during the story. Keep new combat sounds out of
			// the mix. MusicPlaylist restores world sounds when disposing this world.
			Game.Sound.DisableWorldSounds = true;
		}

		// Stock keeps playing the faction's music under both narration tracks.
		internal static ISound PlayNarration(World world, MusicInfo track)
		{
			using var stream = world.Map.Open(track.Filename);
			ISoundLoader loader = new PwMp3Loader();
			if (loader.TryParseSound(stream, out var format))
			{
				using (format)
					return Game.Sound.Play(format, Game.Sound.SoundVolume * track.VolumeModifier);
			}

			return null;
		}

		void Begin(World world, bool briefing)
		{
			this.world = world;
			playlist = world.WorldActor.Trait<MusicPlaylist>();
			if (battleEnded || world.IsGameOver)
				return;

			var faction = world.LocalPlayer?.Faction.InternalName;
			if (faction == null || !info.Battle.TryGetValue(faction, out var names))
				return;

			var tracks = new List<MusicInfo>();
			foreach (var name in names)
				if (Track(name) is MusicInfo track)
					tracks.Add(track);

			battle = tracks.ToArray();
			showingBriefing = briefing;
			if (briefing)
			{
				PlayStart(faction);
				if (Track(info.Intro) is MusicInfo narration)
					briefingVoice = PlayNarration(world, narration);
			}
			else if (Track(info.Intro) is MusicInfo intro)
				playlist.Play(intro, () => PlayStart(faction));
			else
				PlayStart(faction);
		}

		void PlayStart(string faction)
		{
			if (battleEnded || world.IsGameOver)
				return;

			if (info.Start.TryGetValue(faction, out var start) && Track(start) is MusicInfo tune)
				playlist.Play(tune, PlayNext);
			else
				PlayNext();
		}

		MusicInfo Track(string name)
		{
			return world.Map.Rules.Music.TryGetValue(name, out var track) && track.Exists ? track : null;
		}

		void PlayNext()
		{
			if (battle.Length == 0 || world.IsGameOver)
				return;

			// If the opening tune ends on the briefing screen, stock waits for Continue.
			if (showingBriefing)
			{
				battlePending = true;
				return;
			}

			var track = battle[next];
			next = (next + 1) % battle.Length;
			playlist.Play(track, PlayNext);
		}
	}
}
