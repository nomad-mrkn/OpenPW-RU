using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using OpenRA;
using OpenRA.Mods.Pw;

if (args is ["writer", var directory, var race])
	return ConcurrentProgress.Write(directory, race);

if (args is ["timeout-writer", var support])
{
	Platform.OverrideSupportDir(support);
	Log.AddChannel("debug", null);
	try
	{
		Check(PwCampaignProgress.HasWon("qa-01"), "initial win");
		Console.WriteLine("ready");
		var timer = Stopwatch.StartNew();
		PwCampaignProgress.MarkWon("qa-02");
		Console.WriteLine($"MarkWon returned after {timer.ElapsedMilliseconds} ms");
		Check(PwCampaignProgress.HasWon("qa-02"), "in-session win");
		return 0;
	}
	finally
	{
		Log.Dispose();
	}
}

if (args.Length != 1 || args[0] is not ("first" or "retry" or "read" or "merge" or "duplicate" or "unknown"
	or "ambiguous" or "concurrent" or "timeout" or "pending" or "invalid-pending" or "damaged-profile" or "damaged-pending"))
	throw new ArgumentException("Run one case per process: first, retry, read, merge, duplicate, unknown, ambiguous, concurrent, timeout, pending, invalid-pending, damaged-profile, damaged-pending.");

var root = Directory.CreateTempSubdirectory("pw-test-");
var file = Path.Combine(root.FullName, "pw-campaign.yaml");
const string First = "qa-01";
const string Second = "qa-02";
const string Both = "Won: qa-01, qa-02";
try
{
	Platform.OverrideSupportDir(root.FullName);
	Log.AddChannel("debug", null);
	if (args[0] == "concurrent")
		ConcurrentProgress.Check(file);
	else if (args[0] is "damaged-profile" or "damaged-pending")
	{
		var id = Guid.NewGuid().ToString("N");
		var record = $"{file}.{id}.pending";
		var profile = Encoding.UTF8.GetBytes("Won: " + First);
		var win = Encoding.UTF8.GetBytes($"OpenPW-Campaign-{id}\n{Second}");
		if (args[0] == "damaged-profile")
		{
			File.WriteAllLines(file, new[] { "Won: " + First, ": qa-04" });
			File.WriteAllBytes(record, win);
			var original = File.ReadAllBytes(file);
			PwCampaignProgress.Refresh();
			Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(original) && File.Exists(record), "preserve keyless profile data");
			profile = [.. profile, 0xff];
		}
		else
			win = [.. win, 0xff];

		File.WriteAllBytes(file, profile);
		File.WriteAllBytes(record, win);
		PwCampaignProgress.Refresh();
		Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(profile), "preserve primary on invalid encoding");
		Check(File.ReadAllBytes(record).AsSpan().SequenceEqual(win), "preserve pending on invalid encoding");
		File.WriteAllText(file, "# Prior victories\r\n\r\nWon: qa-01 # first\r\n", Encoding.Unicode);
		File.WriteAllLines(record, new[] { $"OpenPW-Campaign-{id}", Second });
		PwCampaignProgress.Refresh();
		Check(File.ReadAllText(file).Trim() == Both, "merge repaired records with a commented Unicode profile");
	}
	else if (args[0] == "pending")
	{
		File.WriteAllText(file, "Won: " + First);
		Check(PwCampaignProgress.HasWon(First), "initial cached win");
		var id = Guid.NewGuid().ToString("N");
		var record = $"{file}.{id}.pending";
		File.WriteAllLines(record, new[] { $"OpenPW-Campaign-{id}", Second });
		const string Unknown = "Other: qa-04";
		File.WriteAllText(file, Unknown);
		PwCampaignProgress.Refresh();
		Check(File.ReadAllText(file) == Unknown && File.Exists(record), "do not consume before primary replacement");
		File.WriteAllText(file, "Won: qa-01, qa-03");
		PwCampaignProgress.Refresh();
		Check(PwCampaignProgress.IsOpen("qa", 4) && PwCampaignProgress.HasWon(Second), "refresh stale mission selection");
		Check(File.ReadAllText(file).Trim() == "Won: qa-01, qa-02, qa-03", "merge concurrent primary and pending wins");
	}
	else if (args[0] == "invalid-pending")
	{
		File.WriteAllText(file, "Won: " + First);
		var id = Guid.NewGuid().ToString("N");
		var record = $"{file}.{id}.pending";
		foreach (var lines in new[]
		{
			new[] { $"OpenPW-Campaign-{id}", " qa-02" },
			new[] { $"OpenPW-Campaign-{id}", "qa-02, qa-03" },
			new[] { $"OpenPW-Campaign-{id}", "qa-02", "qa-03" },
			new[] { "Other", Second }
		})
		{
			File.WriteAllLines(record, lines);
			PwCampaignProgress.Refresh();
			Check(File.ReadAllText(file) == "Won: " + First && !PwCampaignProgress.HasWon(Second), "reject malformed win");
			Check(File.Exists(record) && string.Join("\n", File.ReadAllLines(record)) == string.Join("\n", lines), "preserve malformed record");
		}

		File.Delete(record);
	}
	else if (args[0] == "timeout")
	{
		File.WriteAllText(file, "Won: " + First + Environment.NewLine);
		var path = Path.GetFullPath(file);
		if (OperatingSystem.IsWindows())
			path = path.ToUpperInvariant();

		var name = "OpenPW-Campaign-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
		using var mutex = new Mutex(true, name, out var created);
		Check(created, "fresh profile mutex");
		using var writer = Process.Start(new ProcessStartInfo(Environment.ProcessPath)
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			ArgumentList = { typeof(ConcurrentProgress).Assembly.Location, "timeout-writer", root.FullName }
		});
		try
		{
			Check(writer.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult() == "ready", "writer ready");
			Check(writer.WaitForExit(TimeSpan.FromSeconds(15)), "writer exit while mutex held");
			Console.Write(writer.StandardOutput.ReadToEnd());
			Check(writer.ExitCode == 0, "writer success");
			Check(File.ReadAllText(file) == "Won: " + First + Environment.NewLine, "primary changed while mutex held");
		}
		finally
		{
			mutex.ReleaseMutex();
		}

		Check(PwCampaignProgress.HasWon(First), "reload lost first win");
		Check(PwCampaignProgress.HasWon(Second), "reload lost second win after mutex timeout");
		Check(File.ReadAllText(file) == Both + Environment.NewLine, "merged primary after mutex timeout");
	}
	else if (args[0] == "first")
	{
		PwCampaignProgress.MarkWon(First);
		Check(File.ReadAllText(file).Trim() == "Won: " + First, "first save");
	}
	else
	{
		File.WriteAllText(file, "Won: " + First + Environment.NewLine);
		if (args[0] == "read")
		{
			using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
				Check(!PwCampaignProgress.HasWon(First), "exclusive read lock");
		}
		else
			Check(PwCampaignProgress.HasWon(First), "loaded first win");

		if (args[0] == "retry")
		{
			using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				PwCampaignProgress.MarkWon(Second);
				Check(PwCampaignProgress.IsOpen("qa", 3), "in-session access");
				Check(File.ReadAllText(file).Trim() == "Won: " + First, "preserved prior win");
			}
		}
		else if (args[0] is "unknown" or "ambiguous")
		{
			var malformed = args[0] == "unknown" ? "Other: qa-04" : "Won: qa-01\nWon: qa-04";
			File.WriteAllText(file, malformed);
			PwCampaignProgress.MarkWon(Second);
			Check(File.ReadAllText(file) == malformed, "preserve unrecognized file");
			File.WriteAllText(file, "Won: " + First);
		}
		else if (args[0] == "merge")
			File.WriteAllText(file, Both + Environment.NewLine);
		else if (args[0] == "duplicate")
		{
			var stamp = File.GetLastWriteTimeUtc(file);
			PwCampaignProgress.MarkWon("QA-01");
			Check(stamp == File.GetLastWriteTimeUtc(file), "duplicate write skipped");
		}

		PwCampaignProgress.MarkWon(args[0] == "merge" ? "qa-03" : Second);
		var saved = File.ReadAllText(file).Trim();
		Console.WriteLine($"Disk: {saved}");
		Check(saved == (args[0] == "merge" ? Both + ", qa-03" : Both), "durable win set");
		Check(PwCampaignProgress.HasWon(First) && PwCampaignProgress.IsOpen("qa", 3), "in-memory progress");
	}

	Check(Directory.GetFileSystemEntries(root.FullName).Length == 1, "no temporary files");
	Console.WriteLine($"PASS {args[0]}");
	return 0;
}
catch (Exception e)
{
	Console.Error.WriteLine($"FAIL {args[0]} {e}");
	return 1;
}
finally
{
	Log.Dispose();
	root.Delete(true);
}

static void Check(bool ok, string test)
{
	if (!ok)
		throw new InvalidOperationException(test);
}
