#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version.
 */
#endregion

using OpenRA.FileSystem;

namespace OpenRA.Mods.Pw.AssetInstaller
{
	// The HUD resource counters use the original 10 x 11 bitmap face. Its white glyphs are shared by both editions;
	// the English face also carries the black shadow and wider advances in its cell table.
	internal static class CounterFont
	{
		const string FontMember = "Fe1011rd.fnt";
		const string PaletteMember = "Font.pnt";
		const string Face = "fonts/hud-digits";
		const int Width = 10;
		const int Height = 11;
		const int FontBytes = PwBitmapFontData.GlyphCount * (1 + Width * Height);

		public static bool Export(InstallContext context) => Export(context, context.Game, Face);

		public static void ExportPaired(InstallContext context, string locale)
		{
			foreach (var language in new[] { "en", "ru" })
			{
				var face = Face + "-" + language;
				if (language == locale && Export(context, context.RecapSource, face))
					continue;

				context.RemoveGenerated(face + ".fnt");
				context.RemoveGenerated(face + ".pnt");
				if (language == locale)
					context.Warnings.Add("chrome: invalid secondary score digits, using the primary font");
			}
		}

		static bool Export(InstallContext context, GameFolder source, string face)
		{
			var archive = source.Archive("Jw2_01.trc");
			if (!archive.Contains(FontMember) || !archive.Contains(PaletteMember))
				return false;

			var font = archive.Read(FontMember);
			var palette = archive.Read(PaletteMember);
			if (font.Length != FontBytes || palette.Length != PwBitmapFontData.PaletteBytes)
				return false;

			context.WriteFile(face + ".fnt", font);
			context.WriteFile(face + ".pnt", palette);
			return true;
		}

		public static PwBitmapFontData Load(IReadOnlyFileSystem files, string locale = null) =>
			locale is "en" or "ru" ? LoadFace(files, Face + "-" + locale) ?? LoadFace(files, Face) : LoadFace(files, Face);

		static PwBitmapFontData LoadFace(IReadOnlyFileSystem files, string face) =>
			PwBitmapFontData.Decode(Read(files, face + ".fnt", FontBytes),
				Read(files, face + ".pnt", PwBitmapFontData.PaletteBytes), Width, Height, 1252);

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
