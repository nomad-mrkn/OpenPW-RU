using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Widgets;

#pragma warning disable CA1050 // The .NET startup hook must be in the global namespace.
public static class StartupHook
{
	static readonly string Report = Environment.GetEnvironmentVariable("OPW_BRIEFING_AUDIO_REPORT");
	static readonly FieldInfo Renderer = typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static);
	static readonly FieldInfo SoundFiles = typeof(Sound).GetField("fileSystem", BindingFlags.NonPublic | BindingFlags.Instance);
	static readonly FieldInfo BriefingVoice = typeof(PwRaceMusic).GetField("briefingVoice", BindingFlags.NonPublic | BindingFlags.Instance);
	static readonly FieldInfo EndingVoice = typeof(PwCampaignOutro).GetField("endingVoice", BindingFlags.NonPublic | BindingFlags.Instance);
	static bool heardBriefing;
	static bool heardRace;

	public static void Initialize() => Game.AfterGameStart += () => Game.RunAfterDelay(25, Observe);

	static void Observe()
	{
		var world = ((WorldRenderer)Renderer.GetValue(null))?.World;
		var music = Game.Sound?.CurrentMusic;
		if (world?.LocalPlayer != null && world.WorldActor.Info.HasTraitInfo<PwBriefingInfo>()
			&& music != null && !Game.Sound.DummyEngine && Game.Sound.MusicPlaying && Game.Sound.MusicSeekPosition > 0)
		{
			var briefingVisible = Ui.Root.Children.Any(w => w is PwBriefingWidget);
			var voice = (ISound)BriefingVoice.GetValue(world.WorldActor.Trait<PwRaceMusic>());
			if (briefingVisible && !heardBriefing && voice is { Complete: false, SeekPosition: > 0 })
			{
				Record(world, "briefing", briefingVisible);
				heardBriefing = true;
			}
			else if (!briefingVisible && heardBriefing && !heardRace)
			{
				Record(world, "race", briefingVisible);
				heardRace = true;
			}
			else if (heardRace && world.LocalPlayer.PlayerActor.TraitOrDefault<PwCampaignOutro>() is { } outro
				&& EndingVoice.GetValue(outro) is ISound { Complete: false, SeekPosition: > 0 })
			{
				Record(world, "ending", briefingVisible);
				return;
			}
		}

		Game.RunAfterDelay(25, Observe);
	}

	static void Record(World world, string phase, bool briefingVisible)
	{
		var music = Game.Sound.CurrentMusic;
		var files = (IReadOnlyFileSystem)SoundFiles.GetValue(Game.Sound);
		var voice = phase == "ending"
			? (ISound)EndingVoice.GetValue(world.LocalPlayer.PlayerActor.Trait<PwCampaignOutro>())
			: (ISound)BriefingVoice.GetValue(world.WorldActor.Trait<PwRaceMusic>());
		var rules = world.Map.Rules.Music;
		var playlist = world.WorldActor.Trait<MusicPlaylist>();
		var info = world.WorldActor.Info.TraitInfo<PwRaceMusicInfo>();
		var selected = phase switch
		{
			"briefing" => rules[info.Intro],
			"ending" => rules["outro"],
			_ => music
		};
		using var track = files.Open(selected.Filename);
		var report = new
		{
			Phase = phase,
			Map = Path.GetFileName(Game.ModData.MapCache[world.Map.Uid].Path),
			world.Map.Uid,
			Faction = world.LocalPlayer.Faction.InternalName,
			BriefingVisible = briefingVisible,
			Game.Sound.MusicSeekPosition,
			MusicKey = rules.Single(pair => ReferenceEquals(pair.Value, music)).Key,
			VoiceSeekPosition = voice?.SeekPosition,
			Key = rules.Single(pair => ReferenceEquals(pair.Value, selected)).Key,
			selected.Filename,
			selected.Hidden,
			Bytes = track.Length,
			Sha256 = Convert.ToHexStringLower(SHA256.HashData(track)),
			PlaylistMatches = ReferenceEquals(playlist.CurrentSong(), music),
			IntroKey = info.Intro,
			RaceStartKey = info.Start[world.LocalPlayer.Faction.InternalName],
			ModSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(PwRaceMusic).Assembly.Location))),
			EngineSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(Game).Assembly.Location)))
		};
		File.AppendAllText(Report, JsonSerializer.Serialize(report) + "\n");
	}
}
