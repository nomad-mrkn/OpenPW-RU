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
using System.Text;
using System.Threading;

namespace OpenRA.Mods.Pw
{
	// The campaign missions the player has won, by map folder (primitive-01, ...), kept between games in the support
	// folder (pw-campaign.yaml). A race's first mission is always open; each won mission opens the next.
	public static class PwCampaignProgress
	{
		const string FileName = "pw-campaign.yaml";
		static string FilePath => Path.Combine(Platform.SupportDir, FileName);

		static HashSet<string> won;
		static bool pendingSave;

		static IEnumerable<string> ReadLines(string path)
		{
			// Allow concurrent replacement on Windows, but never merge lossy text back into a profile.
			using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
			using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
			while (reader.ReadLine() is string line)
			{
				// BOM detection can select a decoder that substitutes invalid bytes.
				if (line.Contains('\uFFFD') || line.Contains('\0'))
					throw new InvalidDataException("Invalid campaign text.");

				yield return line;
			}
		}

		static void MergeSavedWins()
		{
			try
			{
				// MiniYaml normally skips lines without keys. Reject extra data before replacing the file.
				var line = ReadLines(FilePath).Single(l => !string.IsNullOrWhiteSpace(l) && !l.TrimStart().StartsWith('#'));
				var node = MiniYaml.FromString(line, FilePath).Single();
				if (node.Key != "Won" || string.IsNullOrWhiteSpace(node.Value.Value) || node.Value.Nodes.Length != 0)
					throw new InvalidDataException("Expected a single Won list.");

				var saved = FieldLoader.GetValue<string[]>("Won", node.Value.Value);
				if (saved.Length == 0)
					throw new InvalidDataException("Expected at least one campaign win.");

				won.UnionWith(saved);
			}
			catch (FileNotFoundException)
			{
				// New profiles have no campaign file yet.
			}
		}

		static HashSet<string> Won
		{
			get
			{
				if (won == null)
					Refresh();

				return won;
			}
		}

		// Test fixtures can use MissionSelector and list both Campaign and Test.
		internal static bool IsCampaign(Map map) =>
			map.RequiresMod == "pw" && map.Visibility == MapVisibility.MissionSelector &&
			map.Categories.Length == 1 && map.Categories[0] == "Campaign";

		public static bool HasWon(string folder) => Won.Contains(folder);

		// The mission's folder is <race>-<nn>: the first is open, and any whose previous one was won (or which was won).
		public static bool IsOpen(string race, int number) =>
			number <= 1 || HasWon(Folder(race, number - 1)) || HasWon(Folder(race, number));

		public static string Folder(string race, int number) => $"{race}-{number:00}";

		// Refresh on entry to the mission list, never from the per-frame button predicates.
		public static void Refresh()
		{
			won ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			Synchronize(null);
		}

		static string SaveMutexName()
		{
			var path = Path.GetFullPath(FilePath);
			if (OperatingSystem.IsWindows())
				path = path.ToUpperInvariant();

			return "OpenPW-Campaign-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
		}

		public static void MarkWon(string folder)
		{
			if (!Won.Add(folder) && !pendingSave)
				return;

			// Retain the in-session unlock and retry a failed save on the next victory.
			pendingSave = true;
			Synchronize(folder);
		}

		static bool TryAcquire(Mutex mutex, TimeSpan timeout)
		{
			try
			{
				return mutex.WaitOne(timeout);
			}
			catch (AbandonedMutexException)
			{
				// We own the mutex now. The previous writer only published complete files.
				return true;
			}
		}

		static void Synchronize(string victory)
		{
			try
			{
				// Serialize the entire merge and replace across game instances sharing this profile.
				using var mutex = new Mutex(false, SaveMutexName());
				if (!TryAcquire(mutex, victory == null ? TimeSpan.Zero : TimeSpan.FromSeconds(2)))
				{
					if (victory != null)
					{
						// This process may exit before the current writer finishes.
						var id = Guid.NewGuid().ToString("N");
						Publish($"{FilePath}.{id}.pending", new[] { $"OpenPW-Campaign-{id}", victory }, false);
					}
					else
					{
						// A writer may move a win from a pending record into the profile during this read.
						MergePending();
						MergeSavedWins();
					}

					return;
				}

				try
				{
					MergeAndSave();
				}
				finally
				{
					mutex.ReleaseMutex();
				}
			}
			catch (Exception e)
			{
				Log.Write("debug", $"Campaign progress {FilePath} could not be synchronized: {e.Message}");
			}
		}

		static void MergeAndSave()
		{
			var records = MergePending();
			MergeSavedWins();
			if (!pendingSave)
				return;

			var yaml = new MiniYamlNode("Won", FieldSaver.FormatValue(won.OrderBy(f => f, StringComparer.Ordinal).ToArray()));
			Publish(FilePath, new[] { yaml }.ToLines(), true);
			pendingSave = false;
			foreach (var (path, lines) in records)
			{
				try
				{
					if (ReadLines(path).SequenceEqual(lines))
						File.Delete(path);
				}
				catch (Exception e)
				{
					Log.Write("debug", $"Could not remove merged campaign win {path}: {e.Message}");
				}
			}
		}

		static List<(string Path, string[] Lines)> MergePending()
		{
			var records = new List<(string, string[])>();
			string[] paths;
			try
			{
				paths = Directory.GetFiles(Platform.SupportDir, FileName + ".*.pending");
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				// Some profiles allow direct file access but deny directory listings.
				Log.Write("debug", $"Could not list pending campaign wins: {e.Message}");
				return records;
			}

			foreach (var path in paths)
			{
				var id = Path.GetExtension(Path.GetFileNameWithoutExtension(path)).TrimStart('.');
				if (!Guid.TryParseExact(id, "N", out _) || Path.GetFileName(path) != $"{FileName}.{id}.pending")
					continue;

				try
				{
					if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
						continue;

					var lines = ReadLines(path).ToArray();
					if (lines.Length != 2 || lines[0] != $"OpenPW-Campaign-{id}" || string.IsNullOrWhiteSpace(lines[1])
						|| lines[1] != lines[1].Trim() || lines[1].Contains(',') || lines[1] != Path.GetFileName(lines[1]))
						continue;

					won.Add(lines[1]);
					pendingSave = true;
					records.Add((path, lines));
				}
				catch (Exception e)
				{
					Log.Write("debug", $"Could not read pending campaign win {path}: {e.Message}");
				}
			}

			return records;
		}

		static void Publish(string destination, IEnumerable<string> lines, bool overwrite)
		{
			var temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
			var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
			try
			{
				using (stream)
				using (var writer = new StreamWriter(stream))
					foreach (var line in lines)
						writer.WriteLine(line);

				File.Move(temp, destination, overwrite);
			}
			catch
			{
				File.Delete(temp);
				throw;
			}
		}
	}
}
