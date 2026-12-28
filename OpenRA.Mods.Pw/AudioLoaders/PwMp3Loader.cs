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
	// The pinned MP3Sharp decoder returns native mono or stereo PCM on both paths.
	// OpenRA's probe misses the raw MPEG-2 campaign ending.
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

				return engine.TryParseSound(stream, out sound);
			}
			catch
			{
				// The stream is unreadable or the decoder rejected it.
				sound = null;
				return false;
			}
		}
	}
}
