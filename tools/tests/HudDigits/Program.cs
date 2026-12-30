using System;
using System.Linq;
using OpenRA.Mods.Pw;
using OpenRA.Mods.Pw.Widgets;

// Stock Fe1011rd.fnt advances. English carries the wider spacing; Russian uses the compact table.
if (HudDigitsFont.Measure("1000", compact: false) != 26
	|| HudDigitsFont.Measure("1000", compact: true) != 21
	|| HudDigitsFont.Measure("32", compact: false) != 14
	|| HudDigitsFont.Measure("32", compact: true) != 12
	|| HudDigitsFont.Measure("/0", compact: false) != 12
	|| HudDigitsFont.Measure("/0", compact: true) != 10
	|| HudDigitsFont.Advance('1', compact: false) != 5
	|| HudDigitsFont.Advance('1', compact: true) != 3
	|| HudDigitsFont.Advance('0', compact: false) != 7
	|| HudDigitsFont.Advance('0', compact: true) != 6)
	throw new InvalidOperationException("HUD counter advances differ from the stock digit face.");

const int CellWidth = 10;
const int CellHeight = 11;
const int GlyphIndex = '0';
var syntheticFont = new byte[PwBitmapFontData.GlyphCount * (1 + CellWidth * CellHeight)];
var syntheticPalette = new byte[PwBitmapFontData.PaletteBytes];
syntheticFont[GlyphIndex] = 7;
var start = PwBitmapFontData.GlyphCount + GlyphIndex * CellWidth * CellHeight;
// White digit pixel, black baked shadow pixel and an unindexed transparent pixel.
syntheticFont[start] = 1;
syntheticFont[start + 1] = 7;
syntheticPalette[1 * 4] = 0xf8;
syntheticPalette[1 * 4 + 1] = 0xfc;
syntheticPalette[1 * 4 + 2] = 0xf8;

var data = PwBitmapFontData.Decode(syntheticFont, syntheticPalette, CellWidth, CellHeight, 1252);
if (data == null || data.GlyphIndex('0') != GlyphIndex || !data.IsInk(GlyphIndex, 0, 0)
	|| data.IsInk(GlyphIndex, 1, 0) || data.IsInk(GlyphIndex, 2, 0)
	|| data.IsShadow(GlyphIndex, 0, 0) || !data.IsShadow(GlyphIndex, 1, 0) || data.IsShadow(GlyphIndex, 2, 0)
	|| data.CellRgb(GlyphIndex, 0, 0) != ((byte)255, (byte)255, (byte)255))
	throw new InvalidOperationException("The HUD digit ink and shadow masks must separate bright glyph pixels from the black cell shadow.");

using var font = new HudDigitsFont(data, compact: false);
if (font.InkColor != OpenRA.Primitives.Color.FromArgb(255, 255, 255, 255))
	throw new InvalidOperationException("The HUD digit text color must come from the bright ink palette entry.");

Console.WriteLine("HUD digit advances, ink masks, shadow masks and palette color passed.");
