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

using System.IO;
using OpenRA.Mods.Common.AudioLoaders;

namespace OpenRA.Mods.Pw.AudioLoaders
{
	// Keep stereo reporting for the engine loader path. OpenRA's probe accepts ID3 and MPEG-1.
	// For the raw MPEG-2 ending, use the pinned decoder's native PCM format directly.
	public class PwMp3Loader : ISoundLoader
	{
		readonly ISoundLoader engine = new Mp3Loader();

		bool ISoundLoader.TryParseSound(Stream stream, out ISoundFormat sound)
		{
			try
			{
				var start = stream.Position;
				var mpeg2 = stream.ReadByte() == 0xff && stream.ReadByte() == 0xf3;
				stream.Position = start;
				if (mpeg2)
				{
					sound = new Mp3Format(stream);
					return true;
				}

				if (engine.TryParseSound(stream, out var mp3))
				{
					sound = new StereoMp3(mp3);
					return true;
				}
			}
			catch
			{
				// The stream is unreadable or the decoder rejected it.
			}

			sound = null;
			return false;
		}

		sealed class StereoMp3 : ISoundFormat
		{
			readonly ISoundFormat mp3;

			public StereoMp3(ISoundFormat mp3)
			{
				this.mp3 = mp3;
			}

			public int Channels => 2;
			public int SampleBits => mp3.SampleBits;
			public int SampleRate => mp3.SampleRate;
			public float LengthInSeconds => mp3.LengthInSeconds;
			public Stream GetPCMInputStream() => mp3.GetPCMInputStream();
			public void Dispose() => mp3.Dispose();
		}
	}
}
