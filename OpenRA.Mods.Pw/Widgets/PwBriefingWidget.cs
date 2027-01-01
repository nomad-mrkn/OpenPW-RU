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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.AssetInstaller;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	// The campaign mission's briefing fits the 800x600 picture and controls into the window.
	// CONTINUE, Enter or Space turns the page, and after the last closes it; Escape closes it at once.
	public class PwBriefingWidget : Widget
	{
		const int ScreenWidth = 800;
		const int ScreenHeight = 600;

		readonly World world;
		readonly string header;
		readonly string continueLabel;
		readonly List<(Sprite Picture, string Text)> pages = [];
		readonly Action onClose;
		readonly Sprite button, buttonHover;
		readonly Sprite raceBackground, illustration;
		readonly Rectangle headerArea, textArea, buttonArea;
		readonly Rectangle crawlArea = new(180, PwBriefingCrawl.ClipTop, 400, PwBriefingCrawl.EntryRow - PwBriefingCrawl.ClipTop + 1);
		readonly List<Sheet> sheets = [];
		readonly bool crawlStory;
		readonly bool englishBitmapFont;
		readonly bool translatedHeader, translatedStory;
		readonly bool recapHeader;
		readonly int? recapTrailingLines;
		string[] translatedLines;
		SpriteFont translatedFont;
		int translatedWidth;
		float translatedScale;
		readonly PwBitmapFont bitmapFont;
		((string Text, int X)[] Glyphs, int Width)[] storyLines, headerLines;
		long? pageStartedAt;
		PwBriefingCrawl.RecapClock recapClock;
		int page;
		bool hover;
		bool leftPressed;
		bool closing;

		public PwBriefingWidget(World world, PwBriefingInfo info, Action onClose)
			: this(world, info, onClose, null) { }

		internal PwBriefingWidget(World world, PwBriefingInfo info, Action onClose, string ending)
			: this(world, PwBriefingInfo.Unescape(info.Header), ending == null ? info.PageList : [("", ending)],
				onClose, world.LocalPlayer?.Faction.InternalName)
		{
			crawlStory = true;
			var mission = Path.GetFileName(world.Map.Package?.Name.TrimEnd('/', '\\'));
			var map = world.Map;
			var singlePage = ending == null && pages.Count == 1 && info.PageList.First().Picture == "briefing-0.png";
			var campaign = PwCampaignProgress.IsCampaign(map);
			if (singlePage && campaign && header.Contains("Title:", StringComparison.Ordinal))
			{
				var (picture, text) = pages[0];
				var story = LocalizeStory(mission, map.Uid, text);
				translatedStory = story != text;
				pages[0] = (picture, story);
			}

			var labels = LocalizeLabels(campaign ? mission : null, map.Uid, header);
			if (labels.Header != null)
			{
				header = labels.Header;
				translatedHeader = true;
			}

			englishBitmapFont = info.EnglishBitmapFont;
			if (ending != null)
			{
				var preview = Game.ModData.MapCache[map.Uid];
				var locale = ((PwFileSystemLoader)Game.ModData.FileSystemLoader).UiLocale;
				var suffix = "";
				// A second edition supplies a complete recap. Never pair its title with a different story.
				if (englishBitmapFont != (locale == "en") &&
					preview.TryGetMessage($"pw-recap-header-{locale}", out var title) && !string.IsNullOrWhiteSpace(title) &&
					preview.TryGetMessage($"pw-recap-story-{locale}", out var story) && !string.IsNullOrWhiteSpace(story))
				{
					englishBitmapFont = locale == "en";
					suffix = "-" + locale;
				}
				else
				{
					if (!preview.TryGetMessage("pw-recap-header", out title))
						title = null;
					if (!preview.TryGetMessage("pw-recap-story", out story))
						story = null;
				}

				// A recap can describe a different scenario than the opening briefing (Elf IX).
				if (!string.IsNullOrWhiteSpace(title))
				{
					header = title;
					translatedHeader = false;
					recapHeader = true;
					headerArea = new Rectangle(180, 85, 620, 125);
				}

				if (!string.IsNullOrWhiteSpace(story))
				{
					pages[0] = (null, story);
					if (preview.TryGetMessage($"pw-recap-trailing-lines{suffix}", out var value) &&
						int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var lines) && lines <= 0x1000)
						recapTrailingLines = lines;

					crawlArea = new Rectangle(180, PwBriefingCrawl.ClipTop, 620, PwBriefingCrawl.EntryRow - PwBriefingCrawl.ClipTop + 1);
				}
			}

			continueLabel = labels.Continue;
			if (singlePage && UseIllustration(map.Package))
				illustration = LoadPicture("briefing-1.png");

			if (info.UseBitmapFont && BriefingFont.Load(Game.ModData.DefaultFileSystem, englishBitmapFont) is { } data)
				bitmapFont = new PwBitmapFont(data, clipToAdvance: ending != null);
		}

		static bool UseIllustration(OpenRA.FileSystem.IReadOnlyPackage package)
		{
			const string Pictures = "briefing-pictures.txt";
			try
			{
				// Older conversions have no list and use the second image when present.
				if (!package.Contains(Pictures))
					return true;

				using var stream = package.GetStream(Pictures);
				if (stream != null)
					return stream.ReadAllLines().Contains("1");
			}
			catch (IOException)
			{
				// Treat a failed read like a package that returned no stream.
			}

			Log.Write("debug", $"Could not read {Pictures} in {package.Name}. Trying the second image.");
			return true;
		}

		internal static (string Header, string Continue) LocalizeLabels(string mission, string mapUid, string header)
		{
			// A package name can be reused. Only the mod can associate a translation with a map.
			var mod = MapCache.UnknownMap;
			var key = $"pw-briefing-{mission}";
			var title = !string.IsNullOrWhiteSpace(mission) && !string.IsNullOrWhiteSpace(mapUid) &&
				header.Contains("Title:", StringComparison.Ordinal) &&
				StoryDigestKey(key, mapUid) != null &&
				mod.TryGetMessage(key, out var translated) && !string.IsNullOrWhiteSpace(translated) ? translated : null;
			var action = mod.TryGetMessage("pw-briefing-continue", out var label) && !string.IsNullOrWhiteSpace(label) ? label : null;
			return (title, action);
		}

		// Earlier converters wrote different map metadata. The oldest also joined the crawl lines.
		// Bind each known package to its own page format, never to a digest from a different format.
		static string StoryDigestKey(string key, string mapUid)
		{
			var mod = MapCache.UnknownMap;
			if (!mod.TryGetMessage(key + ".map-id", out var current) || string.IsNullOrWhiteSpace(current))
				return null;

			var preservesLines = PwBriefingInfo.MatchesMap(key, mapUid) ||
				(mod.TryGetMessage(key + ".legacy-map-id", out var legacy) && legacy == mapUid);
			var joinsLines = mod.TryGetMessage(key + ".flat-map-id", out var flat) && flat == mapUid;
			if (preservesLines == joinsLines)
				return null; // Unknown UID or conflicting package formats.

			return key + (joinsLines ? ".flat-story-sha256" : ".story-sha256");
		}

		internal static string LocalizeStory(string mission, string mapUid, string text)
		{
			if (string.IsNullOrWhiteSpace(mission) || string.IsNullOrWhiteSpace(mapUid) || string.IsNullOrWhiteSpace(text))
				return text;

			// Only replace the exact page seen by the widget. A map can supply its own localized text.
			var mod = MapCache.UnknownMap;
			var key = $"pw-briefing-{mission}";
			var digestKey = StoryDigestKey(key, mapUid);
			if (digestKey == null || !mod.TryGetMessage(digestKey, out var digest) ||
				digest != Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant() ||
				!mod.TryGetMessage(key + ".story", out var story) || string.IsNullOrWhiteSpace(story))
				return text;

			return story;
		}

		internal PwBriefingWidget(World world, string header, string story, Action onClose)
			: this(world, header, StoryPages(story), onClose) { }

		PwBriefingWidget(World world, string header, IEnumerable<(string File, string Text)> content, Action onClose, string race = null)
		{
			this.world = world;
			this.onClose = onClose;
			this.header = header;
			foreach (var (file, text) in content)
				pages.Add((LoadPicture(file), text));

			var collection = $"briefing-{race}";
			// Older content installations only have the common Brief.mnt sheet.
			if (race != null && Game.ModData.DefaultFileSystem.Exists($"content|chrome/{collection}.png"))
				raceBackground = ChromeProvider.TryGetImage(collection, "background");

			if (raceBackground != null)
			{
				button = buttonHover = ChromeProvider.GetImage(collection, "continue");
				headerArea = ChromeProvider.GetImage(collection, "area-0").Bounds;
				crawlArea = ChromeProvider.GetImage(collection, "area-1").Bounds;
				// The ink extends past the chrome regions. Lay it out on the original 800x600 canvas.
				var headerWidth = translatedHeader ? PwBriefingCrawl.TranslatedHeaderWidth : PwBriefingCrawl.HeaderWidth;
				headerArea = new Rectangle(200, headerArea.Y, headerWidth, headerArea.Height);
				crawlArea = new Rectangle(crawlArea.X, crawlArea.Y, 460, crawlArea.Height);
				buttonArea = ChromeProvider.GetImage(collection, "area-2").Bounds;
			}
			else
			{
				button = ChromeProvider.GetImage("briefing", "continue");
				buttonHover = ChromeProvider.GetImage("briefing", "continue-hover");
				headerArea = Area("area-0", new Rectangle(99, 25, 602, 76));
				buttonArea = Area("area-2", new Rectangle(336, 532, 130, 32));
			}

			textArea = Area("area-1", new Rectangle(99, 120, 602, 391));
			FitWindow();
		}

		static IEnumerable<(string File, string Text)> StoryPages(string story)
		{
			var (scale, _, _) = Screen();
			var area = Area("area-1", new Rectangle(99, 120, 602, 391));
			var font = Game.Renderer.Fonts["Regular"];
			var linesPerPage = Math.Max(1, ((int)(area.Height * scale) - 2) / (font.Measure("A").Y + 2));
			var lines = story.Split('\n').SelectMany(p =>
				WidgetUtils.WrapText(p, Math.Max(1, (int)(area.Width * scale) - 4), font).Split('\n'));
			foreach (var linesOnPage in lines.Chunk(linesPerPage))
				yield return ("", string.Join('\n', linesOnPage));
		}

		static Rectangle Area(string name, Rectangle fallback)
		{
			return ChromeProvider.TryGetImage("briefing", name)?.Bounds ?? fallback;
		}

		Sprite LoadPicture(string file)
		{
			if (string.IsNullOrEmpty(file) || !world.Map.Package.Contains(file))
				return null;

			using var stream = world.Map.Package.GetStream(file);
			var sheet = new Sheet(SheetType.BGRA, stream);
			sheets.Add(sheet);
			return new Sprite(sheet, new Rectangle(0, 0, ScreenWidth, ScreenHeight), TextureChannel.RGBA);
		}

		void FitWindow()
		{
			var size = Game.Renderer.Resolution;
			Bounds = new WidgetBounds(0, 0, size.Width, size.Height);
		}

		// The 800x600 screen, as large as fits the window, centred: its scale and top left corner.
		static (float Scale, float X, float Y) Screen()
		{
			var size = Game.Renderer.Resolution;
			var scale = Math.Min(size.Width / (float)ScreenWidth, size.Height / (float)ScreenHeight);
			return (scale, (size.Width - ScreenWidth * scale) / 2, (size.Height - ScreenHeight * scale) / 2);
		}

		static Rectangle OnWindow(Rectangle area)
		{
			var (scale, x, y) = Screen();
			return new Rectangle((int)(x + area.X * scale), (int)(y + area.Y * scale), (int)(area.Width * scale), (int)(area.Height * scale));
		}

		public override void Tick()
		{
			if (closing)
				return;

			if (!Game.IsCurrentWorld(world))
			{
				Dispose();
				return;
			}

			FitWindow();
			if (!HasKeyboardFocus)
				TakeKeyboardFocus();

			// Every click is the briefing's while it shows: the minimap under CONTINUE took them too and moved the camera.
			if (!HasMouseFocus)
				TakeMouseFocus(default);
		}

		public override void Draw() => DrawPage(false);

		// The result widget owns the background, button, focus and lifetime during the recap.
		internal void DrawPage(bool recap)
		{
			var size = Game.Renderer.Resolution;
			if (!recap)
				WidgetUtils.FillRectWithColor(new Rectangle(0, 0, size.Width, size.Height), Color.Black);
			var (scale, x, y) = Screen();
			var (picture, text) = pages[page];
			var now = Game.RunTime;
			pageStartedAt ??= now;
			var elapsed = now - pageStartedAt.Value;
			if (illustration != null && elapsed >= PwBriefingCrawl.IllustrationDelayMs)
				picture = illustration;

			picture ??= raceBackground;
			if (!recap && picture != null)
				Game.Renderer.RgbaSpriteRenderer.DrawSprite(picture, new Vector3(x, y, 0), scale);

			var titleFont = Game.Renderer.Fonts["Bold"];
			var storyFont = Game.Renderer.Fonts["Regular"];
			var titleArea = OnWindow(headerArea);
			var titleColor = raceBackground != null ? Color.White : Color.FromArgb(255, 230, 160);
			var storyColor = raceBackground != null ? Color.White : Color.FromArgb(245, 235, 215);
			if (crawlStory)
			{
				var fallback = scale >= 2f ? "Title" : scale >= 1.5f ? "BigBold" : scale >= 1.15f ? "MediumBold" : "Bold";
				var heading = Game.Renderer.Fonts[fallback];
				var translated = scale < 1.15f ? Game.Renderer.Fonts["BriefingBody"] : heading;
				var story = scale < 1.15f ? storyFont : heading;
				DrawTitle(translatedHeader ? translated : heading, headerArea, titleColor);
				DrawCrawl(translatedStory ? translated : story, text, crawlArea, storyColor, elapsed);
			}
			else
			{
				DrawLines(titleFont, header, titleArea, titleColor, true);
				DrawLines(storyFont, text, OnWindow(textArea), storyColor, false);
			}

			if (recap)
				return;

			var area = OnWindow(buttonArea);
			if (continueLabel != null && englishBitmapFont)
			{
				// The English caption is part of the English edition's button image. The Russian
				// edition's button sprite already carries the localized caption. Keep the same hit box.
				WidgetUtils.FillRectWithColor(area, hover ? Color.FromArgb(255, 210, 129) : Color.FromArgb(157, 116, 68));
				WidgetUtils.FillRectWithColor(new Rectangle(area.X + 1, area.Y + 1, area.Width - 2, area.Height - 2),
					Color.FromArgb(51, 36, 22));
				foreach (var role in CaptionFonts)
				{
					var font = Game.Renderer.Fonts[role];
					var label = role == "Tiny" ? WidgetUtils.TruncateText(continueLabel, Math.Max(0, area.Width - 6), font) : continueLabel;
					var sizePx = font.Measure(label);
					if (!PwBriefingCrawl.CaptionFits(area.Width, area.Height, sizePx.X, sizePx.Y))
						continue;

					var top = Math.Max(1, (area.Height - sizePx.Y - font.TopOffset) / 2);
					var position = new Vector2(area.X + (area.Width - sizePx.X) / 2, area.Y + top);
					font.DrawTextWithContrast(label, position, Color.White, Color.Black, 1);
					break;
				}
				return;
			}

			var image = hover ? buttonHover : button;
			Game.Renderer.RgbaSpriteRenderer.DrawSprite(image, new Vector3(area.X, area.Y, 0),
				new Vector3(area.Width, area.Height, 0) / new Vector3(image.Size.X, image.Size.Y, 1));
		}

		static readonly string[] CaptionFonts = ["Bold", "Small", "Tiny"];

		void DrawTitle(SpriteFont font, Rectangle area, Color color)
		{
			if (translatedHeader)
			{
				var window = OnWindow(area);
				var y = window.Y - font.TopOffset;
				var pitch = Math.Max(font.Measure("A").Y + 2, (int)(20 * Screen().Scale));
				foreach (var (line, offset) in PwBriefingCrawl.TranslatedHeaderLines(header, window.Width, s => font.Measure(s).X))
				{
					var x = raceBackground == null ? (window.Width - font.Measure(line).X) / 2 : offset;
					font.DrawTextWithShadow(line, new Vector2(window.X + x, y), color, Color.Black, 1);
					y += pitch;
				}

				return;
			}

			headerLines ??= Layout(font, header, area.Width, raceBackground != null && !recapHeader);

			var top = area.Y;
			var linePitch = raceBackground != null ? 20 : bitmapFont == null ? font.Measure("").Y + 2 : PwBriefingCrawl.LinePitch;
			if (recapHeader)
				linePitch = Math.Min(20, area.Height / headerLines.Length);
			foreach (var (glyphs, width) in headerLines)
			{
				if (raceBackground != null && top + linePitch > area.Bottom)
					break;

				var left = raceBackground == null && !recapHeader ? area.X + (area.Width - width) / 2 : area.X;
				DrawGlyphs(font, glyphs, left, top, color);
				top += linePitch;
			}
		}

		void DrawCrawl(SpriteFont font, string text, Rectangle area, Color color, long elapsed)
		{
			var window = OnWindow(area);
			if (translatedStory)
			{
				// Measure the same Unicode runs we draw, in window pixels. Leave room for the outline on both sides.
				// A DPI change updates the same SpriteFont in place, even at a fixed logical width.
				var windowScale = Game.Renderer.WindowScale;
				if (translatedLines == null || translatedWidth != window.Width || translatedFont != font || translatedScale != windowScale)
				{
					translatedLines = text.Split('\n').SelectMany(p =>
						WidgetUtils.WrapText(p, Math.Max(1, window.Width - 2), font).Split('\n')).ToArray();
					translatedWidth = window.Width;
					translatedFont = font;
					translatedScale = windowScale;
				}
			}
			else
				storyLines ??= Layout(font, text, area.Width);

			var count = translatedLines?.Length ?? storyLines.Length;
			if (recapTrailingLines.HasValue)
				elapsed = recapClock.Sample(elapsed);

			if (PwBriefingCrawl.Travel(elapsed, count, recapTrailingLines) is not int travel)
				return;

			var (scale, _, screenY) = Screen();
			var top = area.Bottom - 3 - travel;
			Game.Renderer.EnableScissor(window);
			try
			{
				for (var i = 0; i < count && top < area.Bottom; i++, top += PwBriefingCrawl.LinePitch)
				{
					if (top + PwBriefingCrawl.LinePitch <= area.Top)
						continue;

					if (translatedStory)
						font.DrawTextWithContrast(translatedLines[i], new Vector2(window.X + 1, screenY + top * scale), color, Color.Black, 1);
					else
						DrawGlyphs(font, storyLines[i].Glyphs, area.X, top, color);
				}
			}
			finally
			{
				Game.Renderer.DisableScissor();
			}
		}

		((string Text, int X)[] Glyphs, int Width)[] Layout(SpriteFont font, string text, int width, bool title = false)
		{
			int Advance(char c) => bitmapFont?.Advance(c) ?? PwBriefingCrawl.ReferenceAdvance(c) ?? font.Measure(c.ToString()).X;

			var lines = title ? PwBriefingCrawl.HeaderLines(text, width, Advance)
				: PwBriefingCrawl.Wrap(text, width, Advance).Select(line => (line, 0));
			return lines.Select(entry =>
			{
				var (line, x) = entry;
				var glyphs = new (string Text, int X)[line.Length];
				for (var i = 0; i < line.Length; i++)
				{
					glyphs[i] = (line[i].ToString(), x);
					x += Advance(line[i]);
				}

				return (glyphs, x);
			}).ToArray();
		}

		void DrawGlyphs(SpriteFont font, (string Text, int X)[] glyphs, int left, int top, Color color)
		{
			var (scale, screenX, screenY) = Screen();
			foreach (var (text, x) in glyphs)
			{
				var position = new Vector3(screenX + (left + x) * scale, screenY + top * scale, 0);
				if (bitmapFont?.Draw(text[0], position, scale) != true)
					font.DrawTextWithShadow(text, new Vector2(position.X, position.Y), color, Color.Black, 1);
			}
		}

		// The text, wrapped to the area's width, from its top (centred for the header), with a dark outline over the picture.
		static void DrawLines(SpriteFont font, string text, Rectangle area, Color color, bool centred)
		{
			var top = area.Y;
			foreach (var paragraph in text.Split('\n'))
			{
				if (paragraph.Length == 0)
				{
					top += font.Measure("A").Y / 2;
					continue;
				}

				foreach (var line in WidgetUtils.WrapText(paragraph, area.Width, font).Split('\n'))
				{
					var measure = font.Measure(line);
					var left = centred ? area.X + (area.Width - measure.X) / 2 : area.X;
					font.DrawTextWithContrast(line, new Vector2(left, top), color, Color.Black, 2);
					top += measure.Y + 2;
				}
			}
		}

		public override bool HandleMouseInput(MouseInput mi)
		{
			var over = OnWindow(buttonArea).Contains(mi.Location);
			hover = over;
			// A drag may start anywhere on this page, but not before the briefing or on an earlier page.
			if (mi.Button == MouseButton.Left && mi.Event == MouseInputEvent.Down)
				leftPressed = true;
			else if (mi.Button == MouseButton.Left && mi.Event == MouseInputEvent.Up)
			{
				var advance = leftPressed && over;
				leftPressed = false;
				if (advance)
					Next();
			}

			// Everything under it is out of reach while it shows.
			return true;
		}

		public override bool HandleKeyPress(KeyInput e)
		{
			if (e.Event != KeyInputEvent.Down)
				return false;

			// A key held through the score table or movie must not skip the new briefing.
			if (e.IsRepeat)
				return e.Key is Keycode.RETURN or Keycode.SPACE or Keycode.ESCAPE;

			if (e.Key == Keycode.RETURN || e.Key == Keycode.SPACE)
				Next();
			else if (e.Key == Keycode.ESCAPE)
				Close();
			else
				return false;

			return true;
		}

		void Next()
		{
			if (closing)
				return;

			Game.Sound.PlayNotification(world.Map.Rules, null, "Sounds", "ClickSound", null);
			if (page + 1 < pages.Count)
			{
				page++;
				leftPressed = false;
				pageStartedAt = null;
				recapClock = default;
				storyLines = null;
			}
			else
				Close();
		}

		void Close()
		{
			// Releasing focus lets the root dispatch another input before deferred removal.
			if (closing)
				return;

			closing = true;
			YieldKeyboardFocus();
			YieldMouseFocus(default);
			Dispose();
			onClose();
		}

		// After this tick: the UI may be iterating its widgets.
		internal void Dispose()
		{
			Game.RunAfterTick(() =>
			{
				Parent?.RemoveChild(this);
				foreach (var sheet in sheets)
					sheet.Dispose();
				bitmapFont?.Dispose();

				sheets.Clear();
			});
		}
	}
}
