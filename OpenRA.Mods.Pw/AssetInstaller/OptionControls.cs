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
using System.Linq;
using OpenRA.FileFormats;
using OpenRA.Graphics;

namespace OpenRA.Mods.Pw.AssetInstaller
{
	// The stock options dialog (Jw2_02 P_option_men) pre-rasterizes its title, captions and lettered buttons,
	// so only the text-free controls are reusable: the left/right arrow buttons (frames 15-18), the slider
	// track (frame 19) and the knob (frame 20). They become chrome/options-controls.png, referenced by
	// mods/pw/chrome/chrome.yaml and the F10 speed panel layout.
	// Only the shipped 2002 EN/RU Jw2_02 layout is validated (21 frames; 15-18 17x17, 19 97x17, 20 12x12);
	// an absent member or another layout fails the chrome stage explicitly rather than writing a wrong sheet.
	internal static class OptionControls
	{
		internal const string OutputFile = "chrome/options-controls.png";
		const string Member = "P_option_men";
		const int SheetWidth = 256;
		const int SheetHeight = 32;
		const int ArrowSize = 17;
		const int ButtonSize = 30;
		const int ButtonPadding = 6;
		const int TrackWidth = 97;
		const int TrackHeight = 17;
		const int KnobSize = 12;
		const int KnobCell = 20;
		const int KnobPadding = 4;

		public static void Export(InstallContext c)
		{
			var archive = c.Game.Archive("Jw2_02.trc");
			var data = archive.Read(Member);
			var blocks = Chrome.MenuBlocks(data);
			var paletteBlock = blocks.FirstOrDefault(b => b.Type == 1);
			if (paletteBlock.Type != 1)
				throw new InvalidOperationException($"{Member}: no palette block");

			var frames = blocks.Where(b => b.Type == 2).Select(b => { var at = b.At; return ChrFile.ReadFrame(data, ref at); }).ToArray();
			if (frames.Length < 21)
				throw new InvalidOperationException($"{Member}: expected at least 21 frames, got {frames.Length}");

			for (var i = 15; i <= 18; i++)
				if (frames[i].Width != ArrowSize || frames[i].Height != ArrowSize)
					throw new InvalidOperationException($"{Member}: frame {i} is not {ArrowSize}x{ArrowSize}");

			if (frames[19].Width != TrackWidth || frames[19].Height != TrackHeight)
				throw new InvalidOperationException($"{Member}: frame 19 is not {TrackWidth}x{TrackHeight}");

			if (frames[20].Width != KnobSize || frames[20].Height != KnobSize)
				throw new InvalidOperationException($"{Member}: frame 20 is not {KnobSize}x{KnobSize}");

			var paletteAt = paletteBlock.At;
			var rgba = new byte[4 * SheetWidth * SheetHeight];
			void Blit(ChrFile.Frame frame, int left, int top)
			{
				for (var y = 0; y < frame.Height; y++)
				{
					for (var x = 0; x < frame.Width; x++)
					{
						var index = frame.Pixels[y * frame.Width + x];
						var o = 4 * ((top + y) * SheetWidth + left + x);
						var r = data[paletteAt + 4 * index];
						var g = data[paletteAt + 4 * index + 1];
						var b = data[paletteAt + 4 * index + 2];
						var transparent = index == 0 || (r < 16 && g > 240 && b < 16);
						rgba[o] = r;
						rgba[o + 1] = g;
						rgba[o + 2] = b;
						rgba[o + 3] = transparent ? (byte)0 : (byte)255;
					}
				}
			}

			// The four 30x30 cells keep the control's button bounds in the speed panel; the 17x17 stock
			// button sits at its centre, the knob sits in a 20x20 cell so it draws at native size in the slider.
			Blit(frames[15], ButtonPadding, ButtonPadding);
			Blit(frames[16], ButtonSize + 2 + ButtonPadding, ButtonPadding);
			Blit(frames[17], 2 * (ButtonSize + 2) + ButtonPadding, ButtonPadding);
			Blit(frames[18], 3 * (ButtonSize + 2) + ButtonPadding, ButtonPadding);
			Blit(frames[19], 128, 0);
			Blit(frames[20], 226 + KnobPadding, KnobPadding);

			c.WriteFile(OutputFile, new Png(rgba, SpriteFrameType.Rgba32, SheetWidth, SheetHeight).Save());
		}
	}
}
