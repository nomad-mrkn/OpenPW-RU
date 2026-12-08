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

			if (path.StartsWith("units/", StringComparison.Ordinal))
				foreach (var frame in frames)
					if (frame.Type == SpriteFrameType.Rgba32)
						Units.NormalizeDarkTeamShades(frame.Data);

			return true;
		}

		bool TryParseSheet(Stream s, string path, out ISpriteFrame[] frames, out TypeDictionary metadata)
		{
			if (PwHdPack.Category(path) == PwHdCategory.None || mount.Value == null || !mount.Value.TryResolve(path, out var outputPath, out var pin))
				return standard.TryParseSprite(s, path, out frames, out metadata);

			(Game.ModData?.LoadScreen as PwLoadScreen)?.BeginHdSheet();
			var start = s.Position;
			var inputMatches = PwHdPack.MatchesHash(SHA256.HashData(s), pin.InputSha256);
			s.Position = start;
			if (!standard.TryParseSprite(s, path, out frames, out metadata))
				return false;

			if (!inputMatches || !File.Exists(outputPath))
			{
				Log.Write("debug", $"OpenPW HD sheet unavailable or converted input differs: {path}");
				return true;
			}

			using var stream = File.OpenRead(outputPath);
			if (!PwHdPack.MatchesHash(SHA256.HashData(stream), pin.OutputSha256))
			{
				Log.Write("debug", $"OpenPW HD sheet output pin mismatch: {path}");
				return true;
			}

			stream.Position = 0;
			var png = new Png(stream);
			if (png.Type != SpriteFrameType.Rgba32 || png.Width != pin.Size.Width || png.Height != pin.Size.Height)
				throw new InvalidDataException($"OpenPW HD sheet format or dimensions differ from the pin: {path}");

			var regions = metadata.Get<PngSheetMetadata>().Metadata;
			for (var i = 0; i < frames.Length; i++)
			{
				var rect = pin.Uniform ? UniformRegion(png.Width / ProducerScale, frames[i].Size, i) :
					FieldLoader.GetValue<Rectangle>("Region", regions[$"Frame[{i}]"].Split(';')[0]);
				frames[i] = new HdFrame(frames[i], Sample(png, rect));
			}

			return true;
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
