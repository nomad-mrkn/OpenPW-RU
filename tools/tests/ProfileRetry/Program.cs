using System;
using System.IO;
using OpenRA;
using OpenRA.Mods.Pw;

if (args is ["writer", var directory, var race])
	return ConcurrentProgress.Write(directory, race);

if (args.Length != 1 || args[0] is not ("first" or "retry" or "read" or "merge" or "duplicate" or "unknown" or "ambiguous" or "concurrent"))
	throw new ArgumentException("Run each case in its own process: first, retry, read, merge, duplicate, unknown, ambiguous, concurrent.");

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
