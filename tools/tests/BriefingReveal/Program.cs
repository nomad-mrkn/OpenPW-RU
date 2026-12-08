using System;
using OpenRA.Mods.Pw.Widgets;

const string Text = "Ёи\u0306!";
var line = new PwBriefingLine(Text);
if (PwBriefingLine.LineSpacing != 23)
	throw new InvalidOperationException("Expected 23 pixels between consecutive story lines.");

if (PwBriefingLine.DurationMs != 2829)
	throw new InvalidOperationException("Expected the reference interval between successive line starts.");

Check(0, "");
Check(942, "");
Check(943, "Ё");
Check(1885, "Ё");
Check(1886, "Ёи\u0306");
Check(2828, "Ёи\u0306");
Check(2829, Text);
Check(60000, Text);

var blank = new PwBriefingLine("");
if (!blank.IsEmpty || blank.VisibleText(0) != "")
	throw new InvalidOperationException("Expected a blank paragraph separator.");

Console.WriteLine("Briefing reveal timing and Russian text elements passed.");

void Check(long elapsedMs, string expected)
{
	var visible = line.VisibleText(elapsedMs);
	if (visible != expected)
		throw new InvalidOperationException($"At {elapsedMs} ms expected '{expected}', got '{visible}'.");
}
