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
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using OpenRA.Mods.Common.AudioLoaders;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw.Tests
{
	// Capture what reaches the audio backend so a test can check the selected sample and playback position.
	sealed class PwTestSoundCapture : IPlatform, ISoundEngine
	{
		readonly Sound previousSound;
		readonly Cache<string, string> expectedClips;
		readonly List<(string Clip, bool HeadRelative)> played = [];

		public PwTestSoundCapture(Map map)
		{
			expectedClips = new Cache<string, string>(file =>
			{
				using var stream = map.Open(file);
				using var wav = new WavFormat(stream);
				using var pcm = wav.GetPCMInputStream();
				return Convert.ToHexString(SHA256.HashData(pcm));
			});

			previousSound = Game.Sound;
			previousSound.StopAudio();
			Game.Sound = new Sound(this, Game.Settings.Sound);
			Game.Sound.Initialize(Game.ModData.SoundLoaders, map);
		}

		public int Count(string[] files)
		{
			var clips = files.Select(file => expectedClips[file]).ToHashSet();
			var matches = played.Where(sound => clips.Contains(sound.Clip)).ToArray();
			return matches.All(sound => sound.HeadRelative) ? matches.Length : -1;
		}

		public void Restore()
		{
			Game.Sound.Dispose();
			Game.Sound = previousSound;
		}

		bool ISoundEngine.Dummy => false;
		float ISoundEngine.Volume { get; set; }
		ISoundEngine IPlatform.CreateSound(string device) => this;
		ISoundSource ISoundEngine.AddSoundSourceFromMemory(byte[] data, int channels, int sampleBits, int sampleRate) =>
			new Source(Convert.ToHexString(SHA256.HashData(data)));

		ISound ISoundEngine.Play2D(ISoundSource source, bool loop, bool relative, WPos pos, float volume, bool attenuateVolume)
		{
			if (source is Source clip)
				played.Add((clip.Hash, relative && pos == WPos.Zero));

			return null;
		}

		SoundDevice[] ISoundEngine.AvailableDevices() => [];
		void IDisposable.Dispose() { }
		void ISoundEngine.StopAllSounds() { }
		void ISoundEngine.SetSoundVolume(float volume, ISound music, ISound video) { }
		void ISoundEngine.PauseSound(ISound sound, bool paused) { }
		void ISoundEngine.StopSound(ISound sound) { }
		void ISoundEngine.SetAllSoundsPaused(bool paused) { }
		void ISoundEngine.SetListenerPosition(WPos pos) { }
		void ISoundEngine.SetSoundLooping(bool looping, ISound sound) { }
		void ISoundEngine.SetSoundPosition(ISound sound, WPos pos) { }
		ISound ISoundEngine.Play2DStream(Stream stream, int channels, int sampleBits, int sampleRate,
			bool loop, bool relative, WPos pos, float volume) => null;
		IPlatformWindow IPlatform.CreateWindow(Size size, WindowMode windowMode, float scaleModifier, int vertexBatchSize,
			int indexBatchSize, int videoDisplay, GLProfile profile) => throw new NotSupportedException();
		IFont IPlatform.CreateFont(byte[] data) => throw new NotSupportedException();

		sealed record Source(string Hash) : ISoundSource
		{
			public void Dispose() { }
		}
	}
}
