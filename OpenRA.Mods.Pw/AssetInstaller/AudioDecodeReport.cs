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
using System.Security.Cryptography;
using System.Text.Json;
using OpenRA.Mods.Common.AudioLoaders;
using OpenRA.Mods.Pw.AudioLoaders;

namespace OpenRA.Mods.Pw.AssetInstaller
{
	static class AudioDecodeReport
	{
		public const string FileName = "audio-decode-receipt.json";

		public sealed class ValidationException(string message) : IOException(message);

		sealed record Result(string Path, string Sha256, long PcmBytes, string Error);

		static readonly ISoundLoader Wav = new WavLoader();
		static readonly ISoundLoader Mp3 = new PwMp3Loader();

		public static void Validate(string output, IReadOnlyCollection<string> inventory, byte[] manifest)
		{
			var results = new List<Result>();
			var buffer = new byte[65536];
			foreach (var relative in inventory)
			{
				var loader = Path.GetExtension(relative).ToLowerInvariant() switch
				{
					".wav" => Wav,
					".mp3" => Mp3,
					_ => null,
				};
				if (loader != null)
					results.Add(Decode(output, relative, loader, buffer));
			}

			var failed = results.Count(r => r.Error != null);
			var receipt = new
			{
				ManifestSha256 = Convert.ToHexStringLower(SHA256.HashData(manifest)),
				InventoryFiles = inventory.Count,
				AudioFiles = results.Count,
				Passed = results.Count - failed,
				Failed = failed,
				Files = results,
			};
			File.WriteAllText(Path.Combine(output, FileName), JsonSerializer.Serialize(receipt,
				new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }));

			if (failed > 0)
			{
				var first = results.First(r => r.Error != null);
				throw new ValidationException($"Audio decode failed for '{first.Path}': {first.Error} " +
					$"({failed}/{results.Count} failed. See {FileName} in the conversion output.)");
			}
		}

		static Result Decode(string output, string relative, ISoundLoader loader, byte[] buffer)
		{
			string sha256 = null;
			long pcmBytes = 0;
			try
			{
				using var source = File.OpenRead(Path.Combine(output, relative));
				sha256 = Convert.ToHexStringLower(SHA256.HashData(source));
				source.Position = 0;
				if (!loader.TryParseSound(source, out var sound))
					throw new InvalidDataException("The engine sound loader rejected this file.");

				using (sound)
				using (var pcm = sound.GetPCMInputStream())
				{
					int read;
					while ((read = pcm.Read(buffer, 0, buffer.Length)) != 0)
						pcmBytes += read;
				}

				if (pcmBytes == 0)
					throw new InvalidDataException("The engine decoded no PCM samples.");

				return new Result(relative, sha256, pcmBytes, null);
			}
			catch (Exception e)
			{
				return new Result(relative, sha256, pcmBytes, e.Message);
			}
		}
	}
}
