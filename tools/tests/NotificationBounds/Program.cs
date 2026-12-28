global using Rectangle = System.Drawing.Rectangle;
using System;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Primitives;
using OpenRA.Widgets;

// Compile the engine widget directly. Only its UI dependencies are test doubles.
static class Program
{
	static int failures;

	static void Check(bool ok, string message)
	{
		if (ok)
			return;

		Console.WriteLine("FAIL " + message);
		failures++;
	}

	static void Exercise(string name, Rectangle area, int gap, int lineHeight, int lines, bool hide = true)
	{
		var display = new TextNotificationsDisplayWidget();
		typeof(TextNotificationsDisplayWidget).GetField(nameof(display.BottomSpacing)).SetValue(display, gap);
		typeof(TextNotificationsDisplayWidget).GetField(nameof(display.HideOverflow)).SetValue(display, hide);
		Game.Renderer.Fonts["Regular"].LineHeight = lineHeight;
		display.Bounds = new(0, 0, 526, 164);
		display.Origin = new(125, 238);
		display.Initialize(new WidgetArgs());
		display.Bounds = new(0, 0, area.Width, area.Height);
		display.Origin = area.Location;

		var sample = string.Join("\n", Enumerable.Repeat(new string('x', (area.Width - 5) / 7), lines));
		var row = new Row(sample) { Bounds = new(0, area.Height - gap - lines * lineHeight, area.Width, lines * lineHeight) };
		if (lines > 0)
			display.AddChild(row);
		Game.Renderer.Calls.Clear();
		display.DrawOuter();
		var clips = Game.Renderer.Calls;
		if (lines == 0 || (hide && lines * lineHeight > area.Height && area.Height - gap < lineHeight))
		{
			Check(row.Draws == 0 && clips.Count == 0, name + " should skip drawing without a complete line");
			Console.WriteLine($"{name} draws={row.Draws} scissor calls={clips.Count}");
			return;
		}

		Check(row.Draws == 1, name + " should draw the newest row exactly once");
		if (!hide || lines * lineHeight <= area.Height)
		{
			Check(clips.Count == 0, name + " unexpected scissor");
			Console.WriteLine($"{name} no overflow clip requested");
			return;
		}

		var rows = Math.Max(0, (area.Height - gap) / lineHeight);
		var expected = new Rectangle(area.X, area.Bottom - rows * lineHeight, area.Width, rows * lineHeight);
		Console.WriteLine($"{name} expected {expected}, got {row.Clip}");
		Check(clips.Count == 2 && clips[1] == null, name + " unbalanced scissor");
		Check(row.Clip == expected, name + " incorrect overflow bounds");
		if (rows > 0 && row.Clip is Rectangle clip)
		{
			var ink = new Rectangle(area.X + 5, expected.Top, row.Width, rows * lineHeight);
			Check(clip.Contains(ink), name + " truncates the first or last glyph or a whole-line edge");
		}

		if (name == "campaign 800x600" && row.Clip is Rectangle frame)
		{
			// Measured at 800x600 with Regular, 14 px line advance, 3 px bottom spacing.
			// The final row descenders reach y=333. The preceding hidden row ends at y=179.
			Check(frame.Contains(106, 181) && frame.Contains(692, 331), name + " clipped an edge label");
			Check(frame.Contains(357, 332) && frame.Contains(569, 333), name + " clipped final descenders");
			Check(!frame.Contains(357, 178) && !frame.Contains(569, 179), name + " leaked the preceding row");
			display.Origin = new(72, 201);
			display.Bounds.Width = 481;
			Game.Renderer.Calls.Clear();
			display.DrawOuter();
			Check(row.Clip == new Rectangle(72, 211, 481, 154), name + " reused a previous frame");
		}
	}

	static int Main()
	{
		Exercise("campaign 800x600", new(100, 171, 600, 164), 3, 14, 15);
		Exercise("same width, origin moved", new(70, 111, 526, 164), 0, 14, 15);
		Exercise("narrow and taller", new(0, 210, 480, 207), 5, 16, 18);
		Exercise("no relayout", new(125, 238, 526, 164), 0, 14, 15);
		Exercise("no complete row", new(10, 20, 321, 12), 3, 14, 3);
		Exercise("empty display", new(100, 171, 600, 164), 3, 14, 0);
		Exercise("one line after spacing", new(20, 100, 390, 17), 3, 14, 4);
		Exercise("spacing consumes remainder", new(20, 100, 390, 16), 3, 14, 4);
		Exercise("spacing exceeds height", new(20, 100, 390, 2), 3, 14, 4);
		Exercise("positive spacing without relayout", new(125, 238, 526, 164), 3, 14, 15);
		Exercise("short message", new(100, 171, 600, 164), 3, 14, 2);
		Exercise("overflow allowed", new(100, 171, 600, 164), 3, 14, 15, false);
		Console.WriteLine($"failures={failures}");
		return failures == 0 ? 0 : 1;
	}
}

sealed class Row(string sample) : Widget
{
	public int Width => sample.Split('\n')[0].Length * 7;
	public int Draws;
	public Rectangle? Clip;

	public override void DrawOuter()
	{
		Draws++;
		Clip = Game.Renderer.Calls.LastOrDefault();
	}
}

static class Game
{
	public static int RunTime => 0;
	public static readonly TestRenderer Renderer = new();
}

sealed class TestRenderer
{
	public readonly Dictionary<string, TestFont> Fonts = new() { ["Regular"] = new() };
	public readonly List<Rectangle?> Calls = [];
	public void EnableScissor(Rectangle bounds) => Calls.Add(bounds);
	public void DisableScissor() => Calls.Add(null);
}

sealed class TestFont
{
	public int LineHeight;
	public System.Drawing.Point Measure(string value) => new(value.Length * 7, LineHeight);
}

namespace OpenRA.Primitives
{
	public struct WidgetBounds(int x, int y, int width, int height)
	{
		public int X = x, Y = y, Width = width, Height = height;
		public readonly int Bottom => Y + Height;
		public readonly Rectangle ToRectangle() => new(X, Y, Width, Height);
	}
}

namespace OpenRA.Widgets
{
	public sealed class WidgetArgs;
	public class Widget
	{
		public WidgetBounds Bounds;
		public System.Drawing.Point Origin;
		public System.Drawing.Point RenderOrigin => Origin;
		public Rectangle RenderBounds => new(Origin.X, Origin.Y, Bounds.Width, Bounds.Height);
		public virtual Rectangle EventBounds => RenderBounds;
		public List<Widget> Children { get; } = [];
		public T Get<T>(string id) where T : new() => new();
		public bool IsVisible() => true;
		public virtual void Initialize(WidgetArgs args) { }
		public virtual void Tick() { }
		public virtual void DrawOuter() { }
		public void AddChild(Widget child) => Children.Add(child);
		public void RemoveChild(Widget child) => Children.Remove(child);
		public Widget Clone() => throw new NotSupportedException();
	}

	public static class Ui
	{
		public static Widget LoadWidget(string id, Widget parent, object[] args) => new();
	}
}

namespace OpenRA.Mods.Common.Widgets
{
	public enum TextNotificationPool { Chat, System, Mission, Feedback, Transients }
	public sealed class TextNotification { public TextNotificationPool Pool { get; set; } }
	public sealed class LabelWidget { public string Font => "Regular"; }
	public static class WidgetUtils
	{
		public static void SetupTextNotification(Widget w, TextNotification n, int width, bool time) => throw new NotSupportedException();
	}
}
