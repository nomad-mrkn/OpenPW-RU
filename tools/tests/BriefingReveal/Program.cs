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

const string Glyphs = "АКПЯадимощуеё ";
int?[] advances = [9, 8, 9, 10, 8, 7, 7, 10, 7, 12, 8, 7, 12, 12];
if (!Glyphs.Select(PwBriefingCrawl.ReferenceAdvance).SequenceEqual(advances))
	throw new InvalidOperationException("Cyrillic or space advances differ from the reference.");

var wrapped = PwBriefingCrawl.Wrap("Абв Где\n\nЁж", 40, c => PwBriefingCrawl.ReferenceAdvance(c) ?? 1);
if (!wrapped.SequenceEqual(new[] { "Абв", "Где", "", "Ёж" }))
	throw new InvalidOperationException("Briefing wrap lost a word or an authored line break.");

Console.WriteLine("Briefing crawl clock, viewport, line pitch and advances passed.");

var title = PwBriefingCrawl.HeaderLines("Stage 1\nTitle: Test\nObjective: Obstruct the Skeletons and Zombies in Sellbaros",
	PwBriefingCrawl.HeaderWidth, c => PwBriefingCrawl.ReferenceAdvance(c) ?? 1).ToArray();
if (title.Length != 4 || title[2] != ("Objective : Obstruct the Skeletons and", 0) || title[3] != ("Zombies in Sellbaros", 96))
	throw new InvalidOperationException("The objective must wrap under its value on the fourth header line.");

if (PwBriefingCrawl.IllustrationDelayMs != 15000 || PwBriefingCrawl.Travel(PwBriefingCrawl.IllustrationDelayMs, 14) != 171)
	throw new InvalidOperationException("The illustration must appear mid-crawl without resetting the clock.");

Console.WriteLine("Briefing objective wrap, indent and illustration timing passed.");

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

void Check(long elapsedMs, string expected)
{
	var visible = line.VisibleText(elapsedMs);
	if (visible != expected)
		throw new InvalidOperationException($"At {elapsedMs} ms expected '{expected}', got '{visible}'.");
}
