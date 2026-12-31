using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using OpenRA;
using OpenRA.Mods.Pw;

static class ConcurrentProgress
{
	const string Initial = "qa-01";
	const int Rounds = 12;
	static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

	public static int Write(string directory, string race)
	{
		Platform.OverrideSupportDir(directory);
		Log.AddChannel("debug", null);
		try
		{
			if (!PwCampaignProgress.HasWon(Initial))
				throw new InvalidOperationException("Missing initial win.");

			Console.WriteLine("ready");
			for (var i = 1; i <= Rounds; i++)
			{
				if (Console.ReadLine() != "go")
					return 1;

				PwCampaignProgress.MarkWon(PwCampaignProgress.Folder(race, i));
				Console.WriteLine("saved");
			}

			return 0;
		}
		finally
		{
			Log.Dispose();
		}
	}

	public static void Check(string file)
	{
		File.WriteAllText(file, "Won: " + Initial);
		var expected = new SortedSet<string>(StringComparer.Ordinal) { Initial };
		var writers = new Dictionary<string, Process>();
		try
		{
			foreach (var race in new[] { "demon", "elf", "primitive", "tyrano" })
			{
				var start = new ProcessStartInfo(Environment.ProcessPath)
				{
					UseShellExecute = false,
					RedirectStandardInput = true,
					RedirectStandardOutput = true,
					ArgumentList = { typeof(ConcurrentProgress).Assembly.Location, "writer", Path.GetDirectoryName(file), race }
				};
				writers.Add(race, Process.Start(start));
			}

			void Barrier(string message)
			{
				foreach (var (race, process) in writers)
					if (process.StandardOutput.ReadLineAsync().WaitAsync(Timeout).GetAwaiter().GetResult() != message)
						throw new InvalidOperationException($"{race} failed before {message}.");
			}

			// Start from four stale in-memory snapshots. Check each batch before later wins can mask lost updates.
			Barrier("ready");
			for (var i = 1; i <= Rounds; i++)
			{
				foreach (var (race, process) in writers)
				{
					expected.Add(PwCampaignProgress.Folder(race, i));
					process.StandardInput.WriteLine("go");
				}

				Barrier("saved");
				var saved = File.ReadAllText(file).Trim();
				if (saved != "Won: " + string.Join(", ", expected))
					throw new InvalidOperationException($"Round {i}, expected {expected.Count} wins, got {saved}.");
			}

			foreach (var process in writers.Values)
				if (!process.WaitForExit(Timeout) || process.ExitCode != 0)
					throw new InvalidOperationException("Writer failed to exit cleanly.");

			if (!expected.All(PwCampaignProgress.HasWon))
				throw new InvalidOperationException("Reload lost a win.");

			Console.WriteLine($"Reloaded {expected.Count} wins after {Rounds} rounds with {writers.Count} writers.");
		}
		finally
		{
			foreach (var process in writers.Values)
			{
				process.StandardInput.Close();
				if (!process.WaitForExit(Timeout))
					process.Kill();

				process.Dispose();
			}
		}
	}
}
