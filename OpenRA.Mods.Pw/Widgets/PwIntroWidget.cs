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

		sealed class Clip : IVideo, IDisposable
		{
			readonly Stream frames;
			public ushort FrameCount { get; }
			public byte Framerate => 15;
			public ushort Width => 640;
			public ushort Height { get; }
			public byte[] CurrentFrameData { get; } = new byte[1024 * 512 * 4];
			public int CurrentFrameIndex { get; private set; }
			public bool HasAudio => AudioData != null;
			public byte[] AudioData { get; }
			public int AudioChannels => 2;
			public int SampleBits => 16;
			public int SampleRate => 22050;

			public Clip(int index)
			{
				var (name, count, height) = Clips[index];
				FrameCount = count;
				Height = height;
				var path = "content|movies/" + name;
				var fs = Game.ModData.DefaultFileSystem;
				if (index > 0)
				{
					using var pcm = fs.Open(path + ".pcm");
					if (pcm.Length % 4 != 0 || Math.Abs(pcm.Length - FrameCount * SampleRate / Framerate * 4) > SampleRate * 4)
						throw new InvalidDataException("Unexpected intro audio duration.");

					AudioData = new byte[pcm.Length];
					pcm.ReadExactly(AudioData);
				}

				frames = fs.Open(path + ".bgra");
				try
				{
					if (!frames.CanSeek || frames.Length != (long)FrameCount * Width * Height * 4)
						throw new InvalidDataException("Incomplete intro video.");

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

		public static bool Installed()
		{
			var fs = Game.ModData.DefaultFileSystem;
			for (var i = 0; i < Clips.Length; i++)
			{
				var path = "content|movies/" + Clips[i].Name;
				if (!fs.Exists(path + ".bgra") || (i != 0 && !fs.Exists(path + ".pcm")))
					return false;
			}

			return true;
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
					try
					{
						var widget = new PwIntroWidget(new Clip(index));
						Ui.Root.AddChild(widget);
						widget.TakeKeyboardFocus();
						widget.Play(widget.clip);
						widget.PlayThen(() =>
						{
							if (widget.Parent == null)
								return;

							widget.YieldKeyboardFocus();
							Ui.Root.RemoveChild(widget);
							Next(index + 1);
						});
						return;
					}
					catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
					{
						Log.Write("debug", $"Cannot play {Clips[index].Name}: {ex.Message}");
					}
				}

				if (resume)
					Game.Sound.PlayMusic();
			}

			Next(0);
		}

		PwIntroWidget(Clip clip)
		{
			this.clip = clip;
			AspectRatio = 1;
			DrawOverlay = false;
			var size = Game.Renderer.Resolution;
			Bounds = new WidgetBounds(0, 0, size.Width, size.Height);
		}

		public override void Draw()
		{
			WidgetUtils.FillRectWithColor(RenderBounds, Color.Black);
			base.Draw();
		}

		public override bool HandleKeyPress(KeyInput e)
		{
			if (!Paused && !e.IsRepeat)
				base.HandleKeyPress(e);

			return true;
		}

		public override void Removed()
		{
			clip.Dispose();
			base.Removed();
		}
	}
}
