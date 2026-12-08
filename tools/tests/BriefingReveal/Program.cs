using System;
using System.Linq;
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

if (PwBriefingCrawl.ClipTop != 210 || PwBriefingCrawl.EntryRow != 465 || PwBriefingCrawl.LinePitch != 23)
	throw new InvalidOperationException("The native briefing viewport or line pitch changed.");

var samples = new (long Time, int? Distance)[]
{
	(0, null), (1319, null), (1320, 0), (1399, 0), (1400, 1),
	(32439, 388), (32440, 389), (32520, 390), (60000, 390)
};
foreach (var (elapsed, expected) in samples)
	if (PwBriefingCrawl.Travel(elapsed, 13) != expected)
		throw new InvalidOperationException($"Unexpected crawl offset at {elapsed} ms.");

const string Glyphs = "АКПЯадимощуеё ";
int?[] advances = [9, 8, 9, 10, 8, 7, 7, 10, 7, 12, 8, 7, 12, 12];
if (!Glyphs.Select(PwBriefingCrawl.ReferenceAdvance).SequenceEqual(advances))
	throw new InvalidOperationException("Cyrillic or space advances differ from the reference.");

var wrapped = PwBriefingCrawl.Wrap("Абв Где\n\nЁж", 40, c => PwBriefingCrawl.ReferenceAdvance(c) ?? 1);
if (!wrapped.SequenceEqual(new[] { "Абв", "Где", "", "Ёж" }))
	throw new InvalidOperationException("Briefing wrap lost a word or an authored line break.");

Console.WriteLine("Briefing crawl clock, viewport, line pitch and advances passed.");

void Check(long elapsedMs, string expected)
{
	var visible = line.VisibleText(elapsedMs);
	if (visible != expected)
		throw new InvalidOperationException($"At {elapsedMs} ms expected '{expected}', got '{visible}'.");
}
