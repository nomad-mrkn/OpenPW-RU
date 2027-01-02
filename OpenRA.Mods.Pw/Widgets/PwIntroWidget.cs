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
using System.IO;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Primitives;
using OpenRA.Video;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	// The optional local import is independent of the UI language and HD pack.
	public sealed class PwIntroWidget : VideoPlayerWidget
	{
		static readonly (string Name, ushort Frames, ushort Height)[] Clips =
		{
			("wizard", 60, 320), ("arxel", 143, 480), ("opening", 1913, 320),
		};

		readonly Clip clip;
		readonly Action after;
		readonly long deadline;
		bool finishing;

		// Jw2_08.trc members 8..15 on the 16-entry play disc.
		internal static ushort CampaignFrames(string folder) => folder switch
		{
			"primitive-06" => 172, "elf-06" => 140, "tyrano-06" => 159, "demon-06" => 207,
			"primitive-12" => 914, "elf-12" => 971, "tyrano-12" => 1424, "demon-12" => 2057,
			_ => 0,
		};

		sealed class Clip : IVideo, IDisposable
		{
			readonly Stream frames;
			public ushort FrameCount { get; }
			public byte Framerate { get; }
			public ushort Width { get; }
			public ushort Height { get; }
			public byte[] CurrentFrameData { get; }
			public int CurrentFrameIndex { get; private set; }
			public bool HasAudio => AudioData != null;
			public byte[] AudioData { get; }
			public int AudioChannels => 2;
			public int SampleBits => 16;
			public int SampleRate => 22050;

			public Clip(string path, ushort count, ushort height, bool hasAudio)
			{
				FrameCount = count;
				Height = height;
				Width = height == 600 ? (ushort)800 : (ushort)640;
				Framerate = path.EndsWith("/arxel-ru", StringComparison.Ordinal) ? (byte)25 : (byte)15;
				CurrentFrameData = new byte[1024 * (Height > 512 ? 1024 : 512) * 4];
				var fs = Game.ModData.DefaultFileSystem;
				if (hasAudio)
				{
					using var pcm = fs.Open(path + ".pcm");
					if (pcm.Length % 4 != 0 || Math.Abs(pcm.Length - FrameCount * SampleRate / Framerate * 4) > SampleRate * 4)
						throw new InvalidDataException("Unexpected movie audio duration.");

					AudioData = new byte[pcm.Length];
					pcm.ReadExactly(AudioData);
				}

				frames = fs.Open(path + ".bgra");
				try
				{
					if (!frames.CanSeek || frames.Length != (long)FrameCount * Width * Height * 4)
						throw new InvalidDataException("Incomplete movie frames.");

					Reset();
				}
				catch
				{
					frames.Dispose();
					throw;
				}
			}

			void ReadFrame()
			{
				// VideoPlayerWidget expects a power-of-two texture with padded rows.
				for (var y = 0; y < Height; y++)
					frames.ReadExactly(CurrentFrameData, y * 1024 * 4, Width * 4);
			}

			public void AdvanceFrame()
			{
				if (++CurrentFrameIndex < FrameCount)
					ReadFrame();
			}

			public void Reset()
			{
				frames.Position = 0;
				CurrentFrameIndex = 0;
				ReadFrame();
			}

			public void Dispose() => frames.Dispose();
		}

		static (string Name, ushort Frames, ushort Height) Opening(int index) =>
			index == 1 && Game.ModData.DefaultFileSystem.Exists("content|movies/arxel-ru.bgra")
				? ("arxel-ru", (ushort)438, (ushort)480) : Clips[index];

		public static bool Installed()
		{
			var fs = Game.ModData.DefaultFileSystem;
			for (var i = 0; i < Clips.Length; i++)
			{
				var path = "content|movies/" + Opening(i).Name;
				if (!fs.Exists(path + ".bgra") || (i != 0 && !fs.Exists(path + ".pcm")))
					return false;
			}

			return true;
		}

		internal static bool TryPlayCampaign(string folder, Action after)
		{
			var count = CampaignFrames(folder);
			return count != 0 && !Game.IsHeadless && TryPlay("content|campaign-movies/" + folder, count, 320, true, after);
		}

		static bool TryPlay(string path, ushort count, ushort height, bool audio, Action after)
		{
			Clip video;
			try
			{
				var fs = Game.ModData.DefaultFileSystem;
				if (!fs.Exists(path + ".bgra") || (audio && !fs.Exists(path + ".pcm")))
					return false;

				video = new Clip(path, count, height, audio);
			}
			catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
			{
				Log.Write("debug", $"Cannot play {path}: {ex.Message}");
				return false;
			}

			var widget = new PwIntroWidget(video, after);
			Ui.Root.AddChild(widget);
			widget.TakeKeyboardFocus();
			widget.Play(video);
			widget.PlayThen(widget.Finish);
			return true;
		}

		internal static bool TryPlayOpening(string folder, Action after)
		{
			ushort count = folder switch
			{
				"primitive-01" => 600, "elf-01" => 184, "tyrano-01" => 244, "demon-01" => 264,
				_ => 0,
			};

			return count != 0 && TryPlay("content|movies/" + folder, count, 320, true, after);
		}

		internal static void Credits(Action fallback)
		{
			var resume = Game.Sound.MusicPlaying;
			if (resume)
				Game.Sound.PauseMusic();

			void Done()
			{
				if (resume)
					Game.Sound.PlayMusic();
			}

			if (!TryPlay("content|movies/credits", 1050, 600, true, Done))
			{
				Done();
				fallback();
			}
		}

		public static void Start()
		{
			var resume = Game.Sound.MusicPlaying;
			if (resume)
				Game.Sound.PauseMusic();

			void Next(int index)
			{
				if (index < Clips.Length)
				{
					var (name, count, height) = Opening(index);
					if (TryPlay("content|movies/" + name, count, height, index != 0, () => Next(index + 1)))
						return;
				}

				if (resume)
					Game.Sound.PlayMusic();
			}

			Next(0);
		}

		PwIntroWidget(Clip clip, Action after)
		{
			this.clip = clip;
			this.after = after;
			// A missing audio source can leave the video clock at zero on a paused world.
			deadline = Game.RunTime + clip.FrameCount * 1000 / clip.Framerate + 2000;
			AspectRatio = 1;
			DrawOverlay = false;
			var size = Game.Renderer.Resolution;
			Bounds = new WidgetBounds(0, 0, size.Width, size.Height);
		}

		void Finish()
		{
			if (!Ui.Root.Children.Contains(this))
				return;

			Ui.Root.RemoveChild(this);
			after();
		}

		void FinishAfterTick()
		{
			// Stop() rewinds and reads the stream again, which can fail after a disk error.
			finishing = true;
			Game.RunAfterTick(Finish);
		}

		public override void Draw()
		{
			WidgetUtils.FillRectWithColor(RenderBounds, Color.Black);
			if (finishing)
				return;
			if (Game.RunTime >= deadline)
			{
				FinishAfterTick();
				return;
			}

			try
			{
				base.Draw();
			}
			catch (IOException ex)
			{
				Log.Write("debug", $"Movie read failed: {ex.Message}");
				FinishAfterTick();
			}
		}

		public override bool HandleKeyPress(KeyInput e)
		{
			if (!finishing && !Paused && !e.IsRepeat && e.Event == KeyInputEvent.Down && Hotkey.FromKeyInput(e) == CancelKey && Skippable)
				FinishAfterTick();

			return true;
		}

		public override void Removed()
		{
			YieldKeyboardFocus();
			if (!Paused)
				Game.Sound.StopVideo();
			clip.Dispose();
			base.Removed();
		}
	}
}
