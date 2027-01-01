using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Primitives;
using OpenRA.Widgets;

#pragma warning disable CA1050 // .NET looks up StartupHook in the global namespace.
// The Null platform skips PwBriefingLogic. Mount the real widget for the opening frames only.
public static class StartupHook
{
	public static void Initialize()
	{
		Game.AfterGameStart += () =>
		{
			var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			var world = renderer.World;
			if (world.Type != WorldType.Regular)
				return;

			if (!Game.IsHeadless || Game.IsUncapped)
				throw new InvalidOperationException("Use Game.Platform=Null with rendering enabled.");

			Game.RunAfterTick(() =>
			{
				CheckDismissal(world);
				CheckPageChange(world);
				Ui.Root.AddChild(new Opening(world, world.WorldActor.Info.TraitInfo<PwBriefingInfo>()));
			});
		};
	}

	static void CheckPageChange(World world)
	{
		var closes = 0;
		var info = new PwBriefingInfo();
		info.Pages.Add(0, "|First");
		info.Pages.Add(1, "|Second");
		var widget = new PwBriefingWidget(world, info, () => closes++);
		Ui.Root.AddChild(widget);
		widget.Tick();

		var type = typeof(PwBriefingWidget);
		var area = type.GetField("buttonArea", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(widget);
		var rect = (Rectangle)type.GetMethod("OnWindow", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new[] { area });
		var inside = new int2(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
		void Mouse(MouseInputEvent action, int2 point) =>
			Ui.HandleInput(new MouseInput(action, MouseButton.Left, point, default, Modifiers.None, 1));

		Mouse(MouseInputEvent.Down, inside);
		Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Down, Key = Keycode.RETURN });
		Mouse(MouseInputEvent.Up, inside);
		if (closes != 0)
			throw new InvalidOperationException("Releasing a press from the first page skipped the second briefing page.");

		Mouse(MouseInputEvent.Up, inside);
		if (closes != 0)
			throw new InvalidOperationException("A release without a press dismissed the briefing.");

		Mouse(MouseInputEvent.Down, new int2(4, 4));
		Mouse(MouseInputEvent.Up, inside);
		if (closes != 1)
			throw new InvalidOperationException("A same-page drag onto Continue must still close the last page.");
	}

	static void CheckDismissal(World world)
	{
		var closes = 0;
		var info = new PwBriefingInfo();
		info.Pages.Add(0, "|First");
		var widget = new PwBriefingWidget(world, info, () => closes++);
		Ui.Root.AddChild(widget);
		var escape = new KeyInput { Event = KeyInputEvent.Down, Key = Keycode.ESCAPE };
		if (!widget.TakeKeyboardFocus() || !Ui.HandleKeyPress(escape) || widget.HasKeyboardFocus || closes != 1)
			throw new InvalidOperationException("Escape must close the focused briefing and release focus.");

		// The root can route another input to the same widget until RunAfterTick removes it.
		if (!Ui.Root.Children.Contains(widget) || !Ui.HandleKeyPress(escape) || closes != 1)
			throw new InvalidOperationException($"Repeated Escape before removal produced {closes} callbacks.");
	}

	sealed class Opening(World world, PwBriefingInfo info) : PwBriefingWidget(world, info, () => { })
	{
		const int FirstLineMs = 1320 + 23 * 80;
		readonly Map map = world.Map;
		readonly string source = info.PageList.Single().Text;
		readonly string sourceTitle = PwBriefingInfo.Unescape(info.Header);
		long? firstFrame;

		T Field<T>(string name) => (T)typeof(PwBriefingWidget).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(this);

		void CheckNativeLayout(string mission)
		{
			if (!sourceTitle.Contains("Название:", StringComparison.Ordinal) || !source.Any(c => c is >= '\u0400' and <= '\u04ff') ||
				Field<bool>("englishBitmapFont") || Field<bool>("translatedHeader") || Field<Array>("translatedLines") != null)
				throw new InvalidDataException($"Expected native Russian text and layout for {mission}.");

			var button = ChromeProvider.GetImage("briefing-" + mission.Split('-')[0], "continue");
			if (button == null || button != Field<Sprite>("button") || button != Field<Sprite>("buttonHover"))
				throw new InvalidDataException($"Unexpected native Continue button for {mission}.");

			static string Compact(string text) => new(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
			var lines = Field<((string Text, int X)[] Glyphs, int Width)[]>("storyLines");
			if (Compact(string.Concat(lines.SelectMany(l => l.Glyphs).Select(g => g.Text))) != Compact(source))
				throw new InvalidDataException($"The native briefing layout lost text for {mission}.");
		}

		public override void Draw()
		{
			base.Draw();
			firstFrame ??= Game.RunTime;
			if (Game.RunTime - firstFrame < FirstLineMs)
				return;

			var mission = Path.GetFileName(Path.TrimEndingDirectorySeparator(map.Package.Name));
			var locale = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE");
			var native = Environment.GetEnvironmentVariable("OPENPW_TEST_NATIVE_RU") == "1";
			var translated = locale == "ru" && !native;
			var key = "pw-briefing-" + mission;
			var story = source;
			var title = sourceTitle;
			string caption = null;
			if (translated && (!MapCache.UnknownMap.TryGetMessage(key + ".story", out story) ||
				!MapCache.UnknownMap.TryGetMessage(key, out title)))
				throw new InvalidDataException(key);
			if (locale == "ru" && !MapCache.UnknownMap.TryGetMessage("pw-briefing-continue", out caption))
				throw new InvalidDataException("pw-briefing-continue");

			var page = Field<List<(Sprite Picture, string Text)>>("pages").Single();
			var lines = Field<Array>(translated ? "translatedLines" : "storyLines");
			if (locale is not ("ru" or "en") || page.Picture == null || page.Text != story ||
				Field<string>("header") != title || Field<string>("continueLabel") != caption ||
				Field<bool>("translatedStory") != translated || lines == null || lines.Length == 0)
				throw new InvalidDataException($"Unexpected opening for {mission} ({locale}).");

			if (native)
				CheckNativeLayout(mission);

			Console.WriteLine($"PASS opening {mission} {locale} {map.Uid} lines={lines.Length}");
			Game.Exit();
		}
	}
}
