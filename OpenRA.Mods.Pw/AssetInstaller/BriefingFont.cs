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

using OpenRA.FileSystem;

namespace OpenRA.Mods.Pw.AssetInstaller
{
	internal static class BriefingFont
	{
		const string FontMember = "Fe1218rd.fnt";
		const string PaletteMember = "Font.pnt";
		const string FontFile = "fonts/briefing-cp1251.fnt";
		const string PaletteFile = "fonts/briefing-cp1251.pnt";
		const int Width = 12;
		const int Height = 18;
		const int FontBytes = PwBitmapFontData.GlyphCount * (1 + Width * Height);

		public static bool Export(InstallContext context)
		{
			var archive = context.Game.Archive("Jw2_01.trc");
			if (!archive.Contains(FontMember) || !archive.Contains(PaletteMember))
				return false;

			var font = archive.Read(FontMember);
			var palette = archive.Read(PaletteMember);
			if (font.Length != FontBytes || palette.Length != PwBitmapFontData.PaletteBytes)
				return false;

			context.WriteFile(FontFile, font);
			context.WriteFile(PaletteFile, palette);
			return true;
		}

		public static PwBitmapFontData Load(IReadOnlyFileSystem files) => PwBitmapFontData.Decode(
			Read(files, FontFile, FontBytes), Read(files, PaletteFile, PwBitmapFontData.PaletteBytes), Width, Height, 1251);

		static byte[] Read(IReadOnlyFileSystem files, string path, int size)
		{
			if (!files.TryOpen("content|" + path, out var stream))
				return null;

			using (stream)
			{
				if (stream.Length != size)
					return null;

				var bytes = new byte[size];
				stream.ReadExactly(bytes);
				return bytes;
			}
		}
	}
}
