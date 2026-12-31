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
		const string RussianFace = "fonts/briefing-cp1251";
		const string EnglishFace = "fonts/briefing-cp1252";
		const int Width = 12;
		const int Height = 18;
		const int FontBytes = PwBitmapFontData.GlyphCount * (1 + Width * Height);

		internal static void RemoveGenerated(InstallContext context, bool russian)
		{
			var face = russian ? RussianFace : EnglishFace;
			context.RemoveGenerated(face + ".fnt");
			context.RemoveGenerated(face + ".pnt");
		}

		public static bool Export(InstallContext context, bool russian, GameFolder source = null)
		{
			var archive = (source ?? context.Game).Archive("Jw2_01.trc");
			if (!archive.Contains(FontMember) || !archive.Contains(PaletteMember))
				return false;

			var font = archive.Read(FontMember);
			var palette = archive.Read(PaletteMember);
			if (font.Length != FontBytes || palette.Length != PwBitmapFontData.PaletteBytes)
				return false;

			var face = russian ? RussianFace : EnglishFace;
			context.WriteFile(face + ".fnt", font);
			context.WriteFile(face + ".pnt", palette);
			return true;
		}

		public static PwBitmapFontData Load(IReadOnlyFileSystem files, bool english = false)
		{
			var face = english ? EnglishFace : RussianFace;
			return PwBitmapFontData.Decode(Read(files, face + ".fnt", FontBytes),
				Read(files, face + ".pnt", PwBitmapFontData.PaletteBytes), Width, Height, english ? 1252 : 1251);
		}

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
