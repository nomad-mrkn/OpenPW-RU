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
using System.Text;

namespace OpenRA.Mods.Pw.AssetInstaller
{
	// One install run: the game folder, the output folder (the player's content folder unless --out is given) and the
	// mod folder in the repository, where generated YAML is kept. Every written file goes through here and lands in the
	// manifest.
	public sealed class InstallContext
	{
		public readonly GameFolder Game;
		public readonly GameFolder RecapSource;
		public readonly string Output;
		public readonly string ModFolder;
		public readonly bool WriteYaml;

		// Our own test and battle maps (TestMaps): for the developers' runs only, not the players' (PwContentLogic).
		public readonly bool TestMaps;
		public readonly SortedSet<string> Written = new(StringComparer.Ordinal);
		public readonly List<string> Warnings = [];
		readonly HashSet<string> pending = new(StringComparer.Ordinal);
		string PendingManifest => Path.Combine(Output, PwContent.ManifestFile + ".pending");

		public InstallContext(GameFolder game, string output, string modFolder, bool writeYaml, bool testMaps = true, GameFolder recapSource = null)
		{
			Game = game;
			RecapSource = recapSource;
			Output = Path.GetFullPath(output);
			ModFolder = Path.GetFullPath(modFolder);
			WriteYaml = writeYaml;
			TestMaps = testMaps;
		}

		public void WriteFile(string relative, byte[] data)
		{
			TrackWrite(relative);
			File.WriteAllBytes(OutputPath(relative), data);
		}

		public void WriteText(string relative, string text)
		{
			TrackWrite(relative);
			File.WriteAllText(OutputPath(relative), text.Replace("\r\n", "\n"));
		}

		// Only retire files inventoried by an earlier install, including interrupted installs.
		internal void RemoveGenerated(string relative)
		{
			if (pending.Contains(relative))
				File.Delete(OutputPath(relative));

			Written.Remove(relative);
		}

		void TrackWrite(string relative)
		{
			// Record the path before writing so even interrupted writes are checked on a partial retry.
			if (pending.Add(relative))
				File.AppendAllText(PendingManifest, "\n" + relative);

			Written.Add(relative);
		}

		public string OutputPath(string relative)
		{
			var path = Path.Combine(Output, relative.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			return path;
		}

		// YAML the mod loads, generated from game data but kept in git. Checked against the repository copy; with
		// --write-yaml it is written there.
		public void RepoYaml(string relative, string text)
		{
			// One final newline, no blank line after it: the engine's YAML check (since bleed) wants files as its own
			// writer formats them.
			text = text.Replace("\r\n", "\n").TrimEnd('\n') + "\n";
			var path = Path.Combine(ModFolder, relative.Replace('/', Path.DirectorySeparatorChar));
			var current = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : null;
			if (current == text)
				return;

			if (WriteYaml)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllText(path, text);
				Console.WriteLine($"  updated {relative}");
			}
			else
				Warnings.Add($"{relative} differs from what the game data gives (run with --write-yaml to update it)");
		}

		internal void BeginInstall(bool merge)
		{
			Directory.CreateDirectory(Output);
			var path = Path.Combine(Output, PwContent.ManifestFile);
			// Retire the success marker and preserve its inventory in one move.
			if (File.Exists(path))
				File.Move(path, PendingManifest, overwrite: true);
			if (File.Exists(PendingManifest))
				pending.UnionWith(File.ReadLines(PendingManifest).Where(l => !l.StartsWith('#') && l.Length > 0));
			if (merge)
				Written.UnionWith(pending);

			File.Delete(Path.Combine(Output, AudioDecodeReport.FileName));
		}

		// Written last: the mod treats the content as installed once this exists.
		internal void CompleteInstall()
		{
			Written.Add(AudioDecodeReport.FileName);
			var lines = new List<string> { $"# OpenPW content {PwContent.Version}, converted from {Game.Path}" };
			lines.AddRange(Written);
			var manifest = Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n");
			AudioDecodeReport.Validate(Output, Written, manifest);
			var path = Path.Combine(Output, PwContent.ManifestFile);
			var candidate = path + ".new";
			File.WriteAllBytes(candidate, manifest);
			File.Move(candidate, path);
			File.Delete(PendingManifest);
		}
	}
}
