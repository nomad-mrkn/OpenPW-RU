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
using System.Numerics;
using System.Security.Cryptography;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Mods.Common.SpriteLoaders;
using OpenRA.Mods.Pw.AssetInstaller;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw
{
	public sealed class PwPngSheetLoader : ISpriteLoader
	{
		const int RenderScale = 2;
		const int ProducerScale = PwHdPack.ProducerScale;

		sealed class HdFrame(ISpriteFrame original, byte[] data) : ISpriteFrame
		{
			public SpriteFrameType Type => SpriteFrameType.Rgba32;
			public Size Size { get; } = new(RenderScale * original.Size.Width, RenderScale * original.Size.Height);
			public Size FrameSize { get; } = new(RenderScale * original.FrameSize.Width, RenderScale * original.FrameSize.Height);
			public Vector2 Offset { get; } = original.Offset;
			public byte[] Data { get; } = data;
			public bool DisableExportPadding { get; } = original.DisableExportPadding;
			public float TextureScale => 1f / RenderScale;
		}

		readonly PngSheetLoader standard = new();
		readonly Lazy<PwPackMount<PwHdPack.SheetPin>> pack;
		readonly Lazy<PwPackMount<PwHdPack.SheetPin>> mount;
		readonly Lazy<PwHdCategory> availableCategories;

		// The shell map and subsequent matches request the same sheets. Keep the sampled
		// frames for this loader only, within a fraction of the process memory limit.
		readonly Dictionary<string, (ISpriteFrame[] Frames, TypeDictionary Metadata)> decoded = new(StringComparer.Ordinal);
		long remainingBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 8;

		internal PwPackMount<PwHdPack.SheetPin> InstalledPack => pack.Value;
		internal PwHdCategory AvailableCategories => availableCategories.Value;
		internal PwHdCategory StartupCategories { get; }
		internal bool StartupCompositorEnabled { get; }
		internal bool LegacyOptIn { get; }

		public PwPngSheetLoader() : this(Game.Settings == null ? new PwHdSettings() : PwHdSettings.Current(Game.Settings),
			PwHdSettings.PackOverride, Game.Settings?.Graphics.HighResolutionWorldRendering ?? false) { }

		PwPngSheetLoader(PwHdSettings settings, string packOverride, bool startupCompositorEnabled) : this(
			new(() => PwHdPack.TryOpen(PwHdSettings.PackRoot(Platform.SupportDir, packOverride))),
			settings, !string.IsNullOrWhiteSpace(packOverride), startupCompositorEnabled) { }

		internal PwPngSheetLoader(string root, string manifestSha256, string inputPinSha256) : this(
			new(() => PwHdPack.Read(root, manifestSha256, inputPinSha256)), new PwHdSettings(), true) { }

		internal PwPngSheetLoader(Lazy<PwPackMount<PwHdPack.SheetPin>> pack, PwHdSettings settings, bool legacyOptIn, bool startupCompositorEnabled = false)
		{
			this.pack = pack;
			LegacyOptIn = legacyOptIn;
			StartupCategories = settings.Select(legacyOptIn);
			StartupCompositorEnabled = startupCompositorEnabled;
			mount = new(() => StartupCategories == PwHdCategory.None ? null : InstalledPack?.Select(p => (StartupCategories & p.Category) != 0));
			availableCategories = new(FindAvailableCategories);
		}

		PwHdCategory FindAvailableCategories()
		{
			var categories = PwHdCategory.None;
			if (InstalledPack == null)
				return categories;

			foreach (var (path, pin) in InstalledPack.Entries)
				if ((categories & pin.Category) == 0 && InstalledPack.TryResolve(path, out var file, out _) && File.Exists(file))
					categories |= pin.Category;
			return categories;
		}

		public bool TryParseSprite(Stream s, string filename, out ISpriteFrame[] frames, out TypeDictionary metadata)
		{
			var path = filename.StartsWith("content|", StringComparison.Ordinal) ? filename[8..] : filename;
			if (!TryParseSheet(s, path, out frames, out metadata))
				return false;

			// Installed bomb sheets encode the impact's palette red in alpha.
			// Premultiplication restores the density that the mode 6 shader reads.
			if (path == "effects/weapon-throw-bomb.png")
				for (var i = 1; i < frames.Length; i++)
					if (frames[i].Type == SpriteFrameType.Rgba32)
					{
						var pixels = frames[i].Data;
						for (var j = 0; j < pixels.Length; j += 4)
							pixels[j] = 255;
					}

			if (path.StartsWith("units/", StringComparison.Ordinal))
				foreach (var frame in frames)
					if (frame is not HdFrame && frame.Type == SpriteFrameType.Rgba32)
						Units.NormalizeDarkTeamShades(frame.Data);

			if (path == "effects/weapon-wizard-firebolt.png")
				for (var i = 20; i < Math.Min(28, frames.Length); i++)
					if (frames[i].Type == SpriteFrameType.Rgba32)
						RestoreFireboltPalette(frames[i].Data);

			return true;
		}

		// Jw2_12.trc member 9, palette at 0xadc. The installed unit converter
		// replaced index 1 (white) with shadow and shifted three violet shades
		// across RGB565 boundaries to avoid the team-colour band.
		static void RestoreFireboltPalette(byte[] data)
		{
			for (var p = 0; p < data.Length; p += 4)
				switch ((data[p], data[p + 1], data[p + 2], data[p + 3]))
				{
					case (0, 0, 0, 128): data.AsSpan(p, 4).Fill(255); break;
					case (134, 103, 137, 255): data[p] = 137; break;
					case (171, 134, 167, 255): data[p + 2] = 169; break;
					case (179, 134, 174, 255): data[p + 2] = 178; break;
				}
		}

		bool TryParseSheet(Stream s, string path, out ISpriteFrame[] frames, out TypeDictionary metadata)
		{
			if (PwHdPack.Category(path) == PwHdCategory.None || mount.Value == null || !mount.Value.TryResolve(path, out var outputPath, out var pin))
				return standard.TryParseSprite(s, path, out frames, out metadata);

			(Game.ModData?.LoadScreen as PwLoadScreen)?.BeginHdSheet();
			var start = s.Position;
			var inputMatches = PwHdPack.MatchesHash(SHA256.HashData(s), pin.InputSha256);
			s.Position = start;
			if (!inputMatches || !File.Exists(outputPath))
			{
				Log.Write("debug", $"OpenPW HD sheet unavailable or converted input differs: {path}");
				return standard.TryParseSprite(s, path, out frames, out metadata);
			}

			using var stream = File.OpenRead(outputPath);
			if (!PwHdPack.MatchesHash(SHA256.HashData(stream), pin.OutputSha256))
			{
				Log.Write("debug", $"OpenPW HD sheet output pin mismatch: {path}");
				return standard.TryParseSprite(s, path, out frames, out metadata);
			}

			// Check both pins even on a cache hit. A changed or missing file must still fall back.
			lock (decoded)
				if (decoded.TryGetValue(path, out var cached))
				{
					frames = (ISpriteFrame[])cached.Frames.Clone();
					metadata = cached.Metadata;
					return true;
				}

			if (!standard.TryParseSprite(s, path, out frames, out metadata))
				return false;

			stream.Position = 0;
			var png = new Png(stream);
			if (png.Type != SpriteFrameType.Rgba32 || png.Width != pin.Size.Width || png.Height != pin.Size.Height)
				throw new InvalidDataException($"OpenPW HD sheet format or dimensions differ from the pin: {path}");

			var regions = metadata.Get<PngSheetMetadata>().Metadata;
			var teamSheet = pin.Category is PwHdCategory.Units or PwHdCategory.Buildings;
			long bytes = 0;
			for (var i = 0; i < frames.Length; i++)
			{
				var rect = pin.Uniform ? UniformRegion(png.Width / ProducerScale, frames[i].Size, i) :
					FieldLoader.GetValue<Rectangle>("Region", regions[$"Frame[{i}]"].Split(';')[0]);
				var data = Sample(png, rect);
				if (teamSheet && frames[i].Type == SpriteFrameType.Rgba32)
					RestoreTeamColors(frames[i], data);

				frames[i] = new HdFrame(frames[i], data);
				bytes += data.Length;
			}

			lock (decoded)
				if (bytes <= remainingBytes && decoded.TryAdd(path, ((ISpriteFrame[])frames.Clone(), metadata)))
					remainingBytes -= bytes;

			return true;
		}

		// HD upscaling blends the magenta owner tags outside the shader's narrow hue band.
		// The packed HD art also bleeds into the next two source pixels.
		internal static void RestoreTeamColors(ISpriteFrame frame, byte[] data)
		{
			const int Radius = 2;
			var source = frame.Data;
			var width = frame.Size.Width;
			var height = frame.Size.Height;
			for (var y = 0; y < height; y++)
				for (var x = 0; x < width; x++)
				{
					var tag = 4 * (y * width + x);
					if (source[tag + 1] != 0 || source[tag + 3] != 255 || source[tag] < 12 || source[tag] - source[tag + 2] is < 0 or > 3)
						continue;

					var right = RenderScale * Math.Min(width, x + Radius + 1);
					var bottom = RenderScale * Math.Min(height, y + Radius + 1);
					for (var v = RenderScale * Math.Max(0, y - Radius); v < bottom; v++)
						for (var u = RenderScale * Math.Max(0, x - Radius); u < right; u++)
						{
							var pixel = 4 * (v / RenderScale * width + u / RenderScale);
							var offset = 4 * (v * RenderScale * width + u);
							if (pixel == tag || Math.Min(data[offset], data[offset + 2]) > 2 * data[offset + 1])
								source.AsSpan(pixel, 4).CopyTo(data.AsSpan(offset, 4));
						}
				}

			Units.NormalizeDarkTeamShades(data);
		}

		static Rectangle UniformRegion(int sheetWidth, Size frameSize, int index)
		{
			var columns = sheetWidth / frameSize.Width;
			return new Rectangle(index % columns * frameSize.Width, index / columns * frameSize.Height, frameSize.Width, frameSize.Height);
		}

		static byte[] Sample(Png png, Rectangle rect)
		{
			// The OPW-21 compositor samples at 2x. Keep one texel per 2x2 producer block.
			const int Stride = ProducerScale / RenderScale;
			const int RgbaBytes = 4;
			var width = RenderScale * rect.Width;
			var height = RenderScale * rect.Height;
			var result = new byte[width * height * RgbaBytes];
			for (var y = 0; y < height; y++)
			{
				var row = (ProducerScale * rect.Y + Stride * y) * png.Width + ProducerScale * rect.X;
				for (var x = 0; x < width; x++)
					png.Data.AsSpan((row + Stride * x) * RgbaBytes, RgbaBytes).CopyTo(result.AsSpan((y * width + x) * RgbaBytes, RgbaBytes));
			}

			return result;
		}
	}
}
