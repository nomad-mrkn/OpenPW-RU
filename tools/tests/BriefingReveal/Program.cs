using System;
using System.Linq;
using OpenRA.Mods.Pw;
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

// The widget draws only rows whose top is inside or above the inclusive bottom edge.
var recapSamples = new (long Time, int FirstTop)[]
{
	(0, 481), (79, 481), (80, 480), (1279, 466), (1280, 465), (1360, 464),
	(2000, 456), (7000, 394), (7039, 394), (7040, 393),
	(12000, 331), (17839, 259), (17840, 258), (90000, 258)
};
foreach (var (elapsed, expected) in recapSamples)
{
	var firstTop = PwBriefingCrawl.EntryRow - 2 - PwBriefingCrawl.Travel(elapsed, 3, 7);
	if (firstTop != expected || (firstTop <= PwBriefingCrawl.EntryRow) != (elapsed >= 1280))
		throw new InvalidOperationException($"Unexpected recap position at {elapsed} ms.");
}

var clock = new PwBriefingCrawl.RecapClock();
foreach (var (time, top) in new[] { (0, 481), (79, 481), (80, 480), (400, 479), (479, 479), (480, 478) })
	if (PwBriefingCrawl.EntryRow - 2 - PwBriefingCrawl.Travel(clock.Sample(time), 3, 7) != top)
		throw new InvalidOperationException($"Unexpected delayed recap position at {time} ms.");

clock = new PwBriefingCrawl.RecapClock();
for (var frame = 0; frame <= 420; frame++)
{
	var time = frame * 1000 / 60;
	if (PwBriefingCrawl.Travel(clock.Sample(time), 3, 7) != PwBriefingCrawl.Travel(time, 3, 7))
		throw new InvalidOperationException($"Recap drift at frame {frame}.");
}

// Include the lower boundary and the original P01, D01 and E01 epilogues.
foreach (var (blanks, top) in new[] { (0, 465), (1, 442), (5, 350), (7, 304), (8, 281), (16, 97) })
{
	const int Lines = 13;
	var distance = PwBriefingCrawl.Travel(90000, Lines, blanks);
	if (PwBriefingCrawl.EntryRow - 2 + (Lines - 1) * PwBriefingCrawl.LinePitch - distance != top)
		throw new InvalidOperationException($"Unexpected recap stop for {blanks} trailing lines.");
}

const string Glyphs = "АКПЯадимощуеё ";
int?[] advances = [9, 8, 9, 10, 8, 7, 7, 10, 7, 12, 8, 7, 12, 12];
if (!Glyphs.Select(PwBriefingCrawl.ReferenceAdvance).SequenceEqual(advances))
	throw new InvalidOperationException("Cyrillic or space advances differ from the reference.");

var wrapped = PwBriefingCrawl.Wrap("Абв Где\n\nЁж", 40, c => PwBriefingCrawl.ReferenceAdvance(c) ?? 1);
if (!wrapped.SequenceEqual(new[] { "Абв", "Где", "", "Ёж" }))
	throw new InvalidOperationException("Briefing wrap lost a word or an authored line break.");

Console.WriteLine("Briefing crawl clock, viewport, line pitch and advances passed.");

var shortObjective = PwBriefingCrawl.HeaderLines("Objective: Take vengeance on A-tamantar!",
	PwBriefingCrawl.HeaderWidth, c => PwBriefingCrawl.ReferenceAdvance(c) ?? 1).ToArray();
if (shortObjective.Length != 1 || shortObjective[0] != ("Objective : Take vengeance on A-tamantar!", 0))
	throw new InvalidOperationException("The first Demon objective should fit on one line.");

var title = PwBriefingCrawl.HeaderLines("Stage 1\nTitle: Test\nObjective: Obstruct the Skeletons and Zombies in Sellbaros",
	PwBriefingCrawl.HeaderWidth, c => PwBriefingCrawl.ReferenceAdvance(c) ?? 1).ToArray();
if (title.Length != 4 || title[2] != ("Objective : Obstruct the Skeletons and", 0) || title[3] != ("Zombies in Sellbaros", 96))
	throw new InvalidOperationException("The objective must wrap under its value on the fourth header line.");

if (PwBriefingCrawl.IllustrationDelayMs != 15000 || PwBriefingCrawl.Travel(PwBriefingCrawl.IllustrationDelayMs, 14) != 171)
	throw new InvalidOperationException("The illustration must appear mid-crawl without resetting the clock.");

Console.WriteLine("Briefing objective wrap, indent and illustration timing passed.");

const string Translated = "Первобытные, миссия 1\nЦель: Остановите скелетов и зомби";
var translated = PwBriefingCrawl.TranslatedHeaderLines(Translated, 25, text => text.Length).ToArray();
if (!translated.SequenceEqual(new[] { ("Первобытные, миссия 1", 0), ("Цель: Остановите скелетов", 0), ("и зомби", 6) }))
	throw new InvalidOperationException("The UI font must receive intact translated lines with measured indentation.");

Console.WriteLine("Translated briefing lines, punctuation and indentation passed.");

// Include the one-pixel outline on both axes, even on the fallback face.
foreach (var (width, height, fits) in new[] { (74, 10, true), (75, 10, false), (74, 14, false), (84, 10, false), (74, 12, false) })
	if (PwBriefingCrawl.CaptionFits(80, 12, width, height) != fits)
		throw new InvalidOperationException($"Unexpected caption fit for {width}x{height} inside 80x12.");

Console.WriteLine("Briefing caption padding and outline passed.");

const int CellWidth = 3;
const int CellHeight = 2;
const int GlyphIndex = 0xc0;
var syntheticFont = new byte[256 * (1 + CellWidth * CellHeight)];
var syntheticPalette = new byte[256 * 4];
syntheticFont[GlyphIndex] = 2;
var start = 256 + GlyphIndex * CellWidth * CellHeight;
syntheticFont[start + 1] = 9;
syntheticFont[start + 3] = 255;
syntheticPalette[9 * 4] = 255;
syntheticPalette[9 * 4 + 1] = 64;
syntheticPalette[9 * 4 + 2] = 16;
syntheticPalette[255 * 4 + 2] = 255;

var bitmap = PwBitmapFontData.Decode(syntheticFont, syntheticPalette, CellWidth, CellHeight, 1251);
var english = PwBitmapFontData.Decode(syntheticFont, syntheticPalette, CellWidth, CellHeight, 1252);
foreach (var c in Enumerable.Range('А', 'я' - 'А' + 1).Select(n => (char)n).Concat("Ёё"))
	if (english.GlyphIndex(c) != null || PwBriefingCrawl.ReferenceAdvance(c) is not > 0)
		throw new InvalidOperationException($"Expected the Cyrillic fallback for {c} with an English bitmap font.");

Console.WriteLine("English briefing bitmap defers Russian letters to the fallback font.");

if (bitmap.GlyphIndex('А') != GlyphIndex || bitmap.GlyphIndex('A') != 65
	|| bitmap.GlyphIndex('я') != 255 || bitmap.GlyphIndex('界') != null || bitmap.Advance(GlyphIndex) != 2)
	throw new InvalidOperationException("Incorrect bitmap code page or advance table.");

var pixels = Enumerable.Repeat((byte)0xcc, 32).ToArray();
bitmap.CopyGlyph(GlyphIndex, pixels, 16);
byte[] expectedPixels = [
	0, 0, 0, 0, 16, 65, 255, 255, 0, 0, 0, 0, 0xcc, 0xcc, 0xcc, 0xcc,
	255, 0, 0, 255, 0, 0, 0, 0, 0, 0, 0, 0, 0xcc, 0xcc, 0xcc, 0xcc];
if (!pixels.SequenceEqual(expectedPixels))
	throw new InvalidOperationException("The indexed glyph was copied with incorrect color, transparency or stride.");

if (PwBitmapFontData.Decode(null, syntheticPalette, CellWidth, CellHeight, 1251) != null
	|| PwBitmapFontData.Decode(syntheticFont[..^1], syntheticPalette, CellWidth, CellHeight, 1251) != null
	|| PwBitmapFontData.Decode(syntheticFont, null, CellWidth, CellHeight, 1251) != null
	|| PwBitmapFontData.Decode(syntheticFont, syntheticPalette[..^1], CellWidth, CellHeight, 1251) != null)
	throw new InvalidOperationException("A missing or truncated font or palette must leave the fallback available.");

Console.WriteLine("Bitmap glyph indices, advance, palette, transparency and missing-font decoding passed.");

var failures = 0;
void Expect(string name, bool ok)
{
	Console.WriteLine($"{(ok ? "PASS" : "FAIL")}\t{name}");
	if (!ok)
		failures++;
}

int Advance(char c) => PwBriefingCrawl.ReferenceAdvance(c) ?? 1;
var exact = new string('A', 46);
var wide = new string('W', 50);
Expect("exact", PwBriefingCrawl.Wrap(exact, 460, Advance).SequenceEqual(new[] { exact }));
Expect("trailing-space", PwBriefingCrawl.Wrap(exact + " ", 460, Advance).SequenceEqual(new[] { exact }));
Expect("explicit-breaks", PwBriefingCrawl.Wrap(exact + " \n\n", 460, Advance).SequenceEqual(new[] { exact, "", "" }));
Expect("scissor", PwBriefingCrawl.Wrap(wide, 460, Advance).SequenceEqual(new[] { wide[..38], wide[38..] }));
Expect("whole-words-first", PwBriefingCrawl.Wrap("aa bbbbb cc", 4, _ => 1).SequenceEqual(new[] { "aa", "bbbb", "b cc" }));
Expect("combining", PwBriefingCrawl.Wrap("aи\u0306b", 2, _ => 1).SequenceEqual(new[] { "a", "и\u0306", "b" }));
Expect("oversized-element", PwBriefingCrawl.Wrap("a👩‍💻b", 1, _ => 1).SequenceEqual(new[] { "a", "👩‍💻", "b" }));
Expect("native-label", PwBriefingCrawl.HeaderLines("A: abcdef", 8, _ => 1)
	.SequenceEqual(new[] { ("A : abcd", 0), ("ef", 4) }));
Expect("translated-label", PwBriefingCrawl.TranslatedHeaderLines("Цель: abcdef", 10, s => s.Length)
	.SequenceEqual(new[] { ("Цель: abcd", 0), ("ef", 6) }));
Expect("translated-next", PwBriefingCrawl.TranslatedHeaderLines("Цель: a abcdef", 10, s => s.Length)
	.SequenceEqual(new[] { ("Цель: a", 0), ("abcd", 6), ("ef", 6) }));
Expect("translated-cluster", PwBriefingCrawl.TranslatedHeaderLines("aи\u0306b", 2, s => s.Length)
	.SequenceEqual(new[] { ("a", 0), ("и\u0306", 0), ("b", 0) }));
Expect("long-label", PwBriefingCrawl.TranslatedHeaderLines("Label: testing", 5, s => s.Length)
	.SequenceEqual(new[] { ("Label", 0), (":", 0), ("testi", 0), ("ng", 0) }));
Expect("native-long-label", PwBriefingCrawl.HeaderLines("Label: testing", 5, _ => 1)
	.SequenceEqual(new[] { ("Label", 0), (":", 0), ("testi", 0), ("ng", 0) }));
Expect("trailing-spaces", PwBriefingCrawl.Wrap(exact + "  ", 460, Advance).SequenceEqual(new[] { exact }));
Expect("native-narrow-indent", PwBriefingCrawl.HeaderLines(new string('W', 24) + ": A", 320, Advance)
	.All(row => row.Offset + row.Text.Sum(Advance) <= 320));
int Measure(string text) => text.Length + text.Count(c => c == 'W');
Expect("translated-narrow-indent", PwBriefingCrawl.TranslatedHeaderLines("A: W", 4, Measure)
	.SequenceEqual(new[] { ("A:", 0), ("W", 0) }));
Expect("translated-run", PwBriefingCrawl.TranslatedHeaderLines("A: x", 4, s => s.Length + (s == "A: x" ? 1 : 0))
	.SequenceEqual(new[] { ("A:", 0), ("x", 0) }));
Expect("zero-limit", PwBriefingCrawl.Wrap("ab", 0, _ => 1).SequenceEqual(new[] { "a", "b" }));
Expect("spacing", PwBriefingCrawl.Wrap(" a  b\n \n", 5, _ => 1).SequenceEqual(new[] { " a  b", " ", "" }));
if (failures > 0)
	throw new InvalidOperationException($"{failures} briefing layout checks failed.");

void Check(long elapsedMs, string expected)
{
	var visible = line.VisibleText(elapsedMs);
	if (visible != expected)
		throw new InvalidOperationException($"At {elapsedMs} ms expected '{expected}', got '{visible}'.");
}
