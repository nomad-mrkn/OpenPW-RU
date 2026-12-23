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
using System.Linq;
using System.Numerics;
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
		readonly List<(Sprite Picture, string Text)> pages = [];
		readonly Action onClose;
		readonly Sprite button, buttonHover;
		readonly Sprite raceBackground, illustration;
		readonly Rectangle headerArea, textArea, buttonArea;
		readonly Rectangle crawlArea = new(180, PwBriefingCrawl.ClipTop, 400, PwBriefingCrawl.EntryRow - PwBriefingCrawl.ClipTop + 1);
		readonly List<Sheet> sheets = [];
		readonly bool crawlStory;
		readonly PwBitmapFont bitmapFont;
		((string Text, int X)[] Glyphs, int Width)[] storyLines, headerLines;
		long? pageStartedAt;
		int page;
		bool hover;

		public PwBriefingWidget(World world, PwBriefingInfo info, Action onClose)
			: this(world, PwBriefingInfo.Unescape(info.Header), info.PageList, onClose, world.LocalPlayer?.Faction.InternalName)
		{
			crawlStory = true;
			if (pages.Count == 1 && info.PageList.First().Picture == "briefing-0.png")
				illustration = LoadPicture("briefing-1.png");

			if (info.UseBitmapFont && BriefingFont.Load(Game.ModData.DefaultFileSystem, info.EnglishBitmapFont) is { } data)
				bitmapFont = new PwBitmapFont(data);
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
				headerArea = new Rectangle(200, headerArea.Y, PwBriefingCrawl.HeaderWidth, headerArea.Height);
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

		public override void Draw()
		{
			var size = Game.Renderer.Resolution;
			WidgetUtils.FillRectWithColor(new Rectangle(0, 0, size.Width, size.Height), Color.Black);
			var (scale, x, y) = Screen();
			var (picture, text) = pages[page];
			pageStartedAt ??= Game.RunTime;
			var elapsed = Game.RunTime - pageStartedAt.Value;
			if (illustration != null && elapsed >= PwBriefingCrawl.IllustrationDelayMs)
				picture = illustration;

			picture ??= raceBackground;
			if (picture != null)
				Game.Renderer.RgbaSpriteRenderer.DrawSprite(picture, new Vector3(x, y, 0), scale);

			var titleFont = Game.Renderer.Fonts["Bold"];
			var storyFont = Game.Renderer.Fonts["Regular"];
			var titleArea = OnWindow(headerArea);
			var titleColor = raceBackground != null ? Color.White : Color.FromArgb(255, 230, 160);
			var storyColor = raceBackground != null ? Color.White : Color.FromArgb(245, 235, 215);
			if (crawlStory)
			{
				var fallback = scale >= 2f ? "Title" : scale >= 1.5f ? "BigBold" : scale >= 1.15f ? "MediumBold" : "Bold";
				DrawTitle(Game.Renderer.Fonts[fallback], headerArea, titleColor);
				DrawCrawl(scale < 1.15f ? storyFont : Game.Renderer.Fonts[fallback], text, crawlArea, storyColor, elapsed);
			}
			else
			{
				DrawLines(titleFont, header, titleArea, titleColor, true);
				DrawLines(storyFont, text, OnWindow(textArea), storyColor, false);
			}

			var area = OnWindow(buttonArea);
			var image = hover ? buttonHover : button;
			Game.Renderer.RgbaSpriteRenderer.DrawSprite(image, new Vector3(area.X, area.Y, 0),
				new Vector3(area.Width, area.Height, 0) / new Vector3(image.Size.X, image.Size.Y, 1));
		}

		void DrawTitle(SpriteFont font, Rectangle area, Color color)
		{
			headerLines ??= Layout(font, header, area.Width, raceBackground != null);

			var top = area.Y;
			var linePitch = raceBackground != null ? 20 : bitmapFont == null ? font.Measure("").Y + 2 : PwBriefingCrawl.LinePitch;
			foreach (var (glyphs, width) in headerLines)
			{
				if (raceBackground != null && top + linePitch > area.Bottom)
					break;

				var left = raceBackground == null ? area.X + (area.Width - width) / 2 : area.X;
				DrawGlyphs(font, glyphs, left, top, color);
				top += linePitch;
			}
		}

		void DrawCrawl(SpriteFont font, string text, Rectangle area, Color color, long elapsed)
		{
			storyLines ??= Layout(font, text, area.Width);
			if (PwBriefingCrawl.Travel(elapsed, storyLines.Length) is not int travel)
				return;

			var top = area.Bottom - 3 - travel;
			Game.Renderer.EnableScissor(OnWindow(area));
			try
			{
				foreach (var (glyphs, _) in storyLines)
				{
					if (top >= area.Bottom)
						break;

					if (top + PwBriefingCrawl.LinePitch > area.Top)
						DrawGlyphs(font, glyphs, area.X, top, color);

					top += PwBriefingCrawl.LinePitch;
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
			if (mi.Event == MouseInputEvent.Up && mi.Button == MouseButton.Left && over)
				Next();

			// Everything under it is out of reach while it shows.
			return true;
		}

		public override bool HandleKeyPress(KeyInput e)
		{
			if (e.Event != KeyInputEvent.Down)
				return false;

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
			Game.Sound.PlayNotification(world.Map.Rules, null, "Sounds", "ClickSound", null);
			if (page + 1 < pages.Count)
			{
				page++;
				pageStartedAt = null;
				storyLines = null;
			}
			else
				Close();
		}

		void Close()
		{
			YieldKeyboardFocus();
			YieldMouseFocus(default);
			Dispose();
			onClose();
		}

		// After this tick: the UI may be iterating its widgets.
		void Dispose()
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
