#region Copyright & License Information
/*
 * Copyright (c) OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3
 * of the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw
{
	internal static class PwHdPack
	{
		const string ManifestSha256 = "f624e4a6ebc46be4dd4a8628a3a3b86399662a9d101b6dc620fc44f6171ca05c";
		const string InputPinSha256 = "5aeacb479424da81f20a1aba822e0de9a9a47fe7863026a6163f4fe3adee5937";
		const int MaxSheetPixels = 64 * 1024 * 1024;
		public const int ProducerScale = 4;

		public readonly record struct SheetPin(string InputSha256, string OutputSha256, Size Size, PwHdCategory Category, bool Uniform);

		// The shipped sequence portrait indices identify CHR building slots (96 and above).
		static readonly HashSet<string> Buildings = new(StringComparer.Ordinal)
		{
			"demon-deathden", "demon-demonden", "demon-dirtyportal", "demon-flyden", "demon-hell", "demon-highportal",
			"demon-magicden", "demon-tomb", "demon-volcano",
			"elf-bluehall", "elf-bubble", "elf-elflibrary", "elf-elftree", "elf-heaven", "elf-manahall", "elf-manalibrary",
			"elf-redhall", "elf-skyhall", "elf-skylibrary",
			"primitive-blacksmith", "primitive-house", "primitive-landincreaser", "primitive-powerhouse", "primitive-sanctuary",
			"primitive-skyhouse", "primitive-skyincreaser", "primitive-soldierhouse", "primitive-stonetower", "primitive-trap",
			"tyrano-ascomoid", "tyrano-eggnest", "tyrano-landnest", "tyrano-landnisdos", "tyrano-nest", "tyrano-skynest",
			"tyrano-skynisdos", "tyrano-thrownest", "tyrano-tyranonest", "tyrano-upgradenest",
			"wild-alien4", "wild-demonflower", "wild-noxiousweed", "wild-poisonous", "wild-treant"
		};

		internal static PwHdCategory Category(string path)
		{
			if (path.StartsWith("units/", StringComparison.Ordinal))
				return Buildings.Contains(Path.GetFileNameWithoutExtension(path)) ? PwHdCategory.Buildings : PwHdCategory.Units;
			if (path.StartsWith("objects/", StringComparison.Ordinal))
				return PwHdCategory.Doodads;
			if (path.StartsWith("effects/", StringComparison.Ordinal))
				return PwHdCategory.Effects;
			if (path is "chrome/portraits.png" or "chrome/portraits-large.png")
				return PwHdCategory.Portraits;
			return PwHdCategory.None;
		}

		public static PwPackMount<SheetPin> TryOpen(string root, string manifestSha256 = ManifestSha256, string inputPinSha256 = InputPinSha256)
		{
			if (!Directory.Exists(root))
				return null;

			try
			{
				return Read(root, manifestSha256, inputPinSha256);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
			{
				Log.Write("debug", $"OpenPW HD pack unavailable: {ex.Message}");
				return null;
			}
		}

		internal static PwPackMount<SheetPin> Read(string root, string manifestSha256, string inputPinSha256)
		{
			var hd = Path.Combine(root, "hd");
			using var manifest = ReadPinnedJson(Path.Combine(hd, "manifest.json"), manifestSha256);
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

				var category = Category(path);
				var uniform = category == PwHdCategory.Portraits;
				if (category == PwHdCategory.None || input.GetProperty("png_layout").GetString() != (uniform ? "uniform-frames" : "indexed-frames"))
					continue;

				var width = ProducerScale * input.GetProperty("width").GetInt32();
				var height = ProducerScale * input.GetProperty("height").GetInt32();
				if ((long)width * height <= MaxSheetPixels)
					result.Add(path, new SheetPin(inputSha256, output.GetProperty("sha256").GetString(), new Size(width, height), category, uniform));
			}

			return new PwPackMount<SheetPin>(hd, result);
		}

		static JsonDocument ReadPinnedJson(string path, string expectedSha256)
		{
			var bytes = File.ReadAllBytes(path);
			if (!MatchesHash(SHA256.HashData(bytes), expectedSha256))
				throw new InvalidDataException($"OpenPW HD pack pin mismatch: {path}");

			return JsonDocument.Parse(bytes);
		}

		public static bool MatchesHash(byte[] hash, string expected) =>
			Convert.ToHexString(hash).Equals(expected, StringComparison.OrdinalIgnoreCase);
	}
}
