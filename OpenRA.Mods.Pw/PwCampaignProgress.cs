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
		static string FilePath => Path.Combine(Platform.SupportDir, "pw-campaign.yaml");

		static HashSet<string> won;
		static bool pendingSave;

		static void MergeSavedWins()
		{
			try
			{
				// A concurrent initial read must not prevent another instance replacing the file on Windows.
				using var stream = File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
				var node = MiniYaml.FromStream(stream, FilePath).Single();
				if (node.Key != "Won" || string.IsNullOrWhiteSpace(node.Value.Value) || node.Value.Nodes.Length != 0)
					throw new InvalidDataException("Expected a single Won list.");

				won.UnionWith(FieldLoader.GetValue<string[]>("Won", node.Value.Value));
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
				if (won != null)
					return won;

				won = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				try
				{
					MergeSavedWins();
				}
				catch (Exception e)
				{
					Log.Write("debug", $"Campaign progress {FilePath} could not be read: {e.Message}");
				}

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
			try
			{
				// Serialize the entire merge and replace across game instances sharing this profile.
				using var mutex = new Mutex(false, SaveMutexName());
				try
				{
					if (!mutex.WaitOne(TimeSpan.FromSeconds(2)))
						throw new TimeoutException("Another instance is saving campaign progress.");
				}
				catch (AbandonedMutexException)
				{
					// We own the mutex now. The previous writer only published complete files.
				}

				try
				{
					Save();
				}
				finally
				{
					mutex.ReleaseMutex();
				}
			}
			catch (Exception e)
			{
				Log.Write("debug", $"Campaign progress {FilePath} could not be saved: {e.Message}");
			}
		}

		static void Save()
		{
			MergeSavedWins();
			var yaml = new MiniYamlNode("Won", FieldSaver.FormatValue(Won.OrderBy(f => f, StringComparer.Ordinal).ToArray()));
			var temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
			try
			{
				File.WriteAllLines(temp, new[] { yaml }.ToLines());
				File.Move(temp, FilePath, true);
				pendingSave = false;
			}
			finally
			{
				File.Delete(temp);
			}
		}
	}
}
