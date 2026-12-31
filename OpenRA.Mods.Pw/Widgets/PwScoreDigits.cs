// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.Numerics;
using OpenRA.FileSystem;
using OpenRA.Mods.Pw.AssetInstaller;

namespace OpenRA.Mods.Pw.Widgets
{
	internal sealed class PwScoreDigits : IDisposable
	{
		readonly PwBitmapFont counter;
		readonly PwBitmapFont total;

		public PwScoreDigits(IReadOnlyFileSystem files, bool english)
		{
			if (CounterFont.Load(files) is { } small)
				counter = new PwBitmapFont(small);
			if ((BriefingFont.Load(files, english) ?? BriefingFont.Load(files, !english)) is { } large)
				total = new PwBitmapFont(large, clipToAdvance: true);
		}

		public bool TryDraw(string number, bool isTotal, float x, float y, float scale)
		{
			var face = isTotal ? total : counter;
			if (face == null)
				return false;

			// The stock scoreboard prefixes each value with a space. Its width differs by edition and face.
			var offset = face.Advance(' ').GetValueOrDefault();
			foreach (var c in number)
			{
				face.Draw(c, new Vector3(x + offset * scale, y, 0), scale);
				offset += face.Advance(c).GetValueOrDefault();
			}

			return true;
		}

		public void Dispose()
		{
			counter?.Dispose();
			total?.Dispose();
		}
	}
}
