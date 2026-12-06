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
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Mods.Common.SpriteLoaders;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw
{
	public sealed class PwPngSheetLoader : ISpriteLoader
	{
		const string ManifestSha256 = "f624e4a6ebc46be4dd4a8628a3a3b86399662a9d101b6dc620fc44f6171ca05c";
		const string InputPinSha256 = "5aeacb479424da81f20a1aba822e0de9a9a47fe7863026a6163f4fe3adee5937";
		const int ProducerScale = 4;
		const int RenderScale = 2;
		const int MaxSheetPixels = 64 * 1024 * 1024;

		readonly record struct SheetPin(string InputSha256, string OutputSha256, Size Size);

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
		readonly string root;
		readonly Lazy<Dictionary<string, SheetPin>> pins;

		public PwPngSheetLoader() : this(Environment.GetEnvironmentVariable("OPENPW_HD_PACK"), ManifestSha256, InputPinSha256) { }

		internal PwPngSheetLoader(string root, string manifestSha256, string inputPinSha256)
		{
			this.root = root;
			pins = new Lazy<Dictionary<string, SheetPin>>(() => LoadPins(root, manifestSha256, inputPinSha256));
		}

		static JsonDocument ReadPinnedJson(string path, string expectedSha256)
		{
			var bytes = File.ReadAllBytes(path);
			if (!MatchesHash(SHA256.HashData(bytes), expectedSha256))
				throw new InvalidDataException($"OpenPW HD pack pin mismatch: {path}");

			return JsonDocument.Parse(bytes);
		}

		static bool MatchesHash(byte[] hash, string expected) =>
			Convert.ToHexString(hash).Equals(expected, StringComparison.OrdinalIgnoreCase);

		static Dictionary<string, SheetPin> LoadPins(string root, string manifestSha256, string inputPinSha256)
		{
			using var manifest = ReadPinnedJson(Path.Combine(root, "hd", "manifest.json"), manifestSha256);
			using var inputPin = ReadPinnedJson(Path.Combine(root, "player-opw24-png-inputs.json"), inputPinSha256);
			var outputs = manifest.RootElement.GetProperty("assets").EnumerateArray().ToDictionary(a => a.GetProperty("path").GetString());
			var result = new Dictionary<string, SheetPin>(StringComparer.Ordinal);
			foreach (var input in inputPin.RootElement.GetProperty("records").EnumerateArray())
			{
				var path = input.GetProperty("path").GetString();
				var inputSha256 = input.GetProperty("sha256").GetString();
				var output = outputs[path];
				if (inputSha256 != output.GetProperty("input_sha256").GetString())
					throw new InvalidDataException($"OpenPW HD pack input hash differs between pins: {path}");

				if (!IsWorldSheet(path) || input.GetProperty("png_layout").GetString() != "indexed-frames")
					continue;

				var width = ProducerScale * input.GetProperty("width").GetInt32();
				var height = ProducerScale * input.GetProperty("height").GetInt32();
				if ((long)width * height <= MaxSheetPixels)
					result.Add(path, new SheetPin(inputSha256, output.GetProperty("sha256").GetString(), new Size(width, height)));
			}

			return result;
		}

		static bool IsWorldSheet(string path) => path.StartsWith("units/", StringComparison.Ordinal) ||
			path.StartsWith("objects/", StringComparison.Ordinal) || path.StartsWith("effects/", StringComparison.Ordinal);

		public bool TryParseSprite(Stream s, string filename, out ISpriteFrame[] frames, out TypeDictionary metadata)
		{
			var path = filename.StartsWith("content|", StringComparison.Ordinal) ? filename[8..] : filename;
			if (string.IsNullOrEmpty(root) || !IsWorldSheet(path) || !pins.Value.TryGetValue(path, out var pin))
				return standard.TryParseSprite(s, filename, out frames, out metadata);

			var start = s.Position;
			var inputMatches = MatchesHash(SHA256.HashData(s), pin.InputSha256);
			s.Position = start;
			if (!standard.TryParseSprite(s, filename, out frames, out metadata))
				return false;

			var outputPath = Path.Combine(root, "hd", path);
			if (!inputMatches || !File.Exists(outputPath))
			{
				Log.Write("debug", $"OpenPW HD sheet unavailable or converted input differs: {path}");
				return true;
			}

			using var stream = File.OpenRead(outputPath);
			if (!MatchesHash(SHA256.HashData(stream), pin.OutputSha256))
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
				var rect = FieldLoader.GetValue<Rectangle>("Region", regions[$"Frame[{i}]"].Split(';')[0]);
				frames[i] = new HdFrame(frames[i], Sample(png, rect));
			}

			return true;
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
