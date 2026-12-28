using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using OpenRA;
using OpenRA.Primitives;
using OpenRA.Widgets;

static class Program
{
	static int Main(string[] args)
	{
		if (args.Length != 1)
		{
			Console.Error.WriteLine("Usage: WindowStack <engine-bin-directory>");
			return 2;
		}

		var folder = Path.GetFullPath(args[0]);
		AssemblyLoadContext.Default.Resolving += (context, name) =>
		{
			var file = Path.Combine(folder, name.Name + ".dll");
			return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
		};

		return WindowStack.Run(Path.Combine(folder, "OpenRA.Game.dll"));
	}
}

// Skip rendering setup while retaining the engine's tree and focus behavior.
public sealed class ProbeWidget : Widget
{
	public int Hides;
	public int Removals;
	public override void Initialize(WidgetArgs args) { }
	public override void Hidden() { Hides++; base.Hidden(); }
	public override void Removed() { Removals++; base.Removed(); }
}

static class WindowStack
{
	static int checks;
	static int failures;

	static void Check(bool ok, string label)
	{
		checks++;
		if (ok)
			return;

		failures++;
		Console.WriteLine($"FAIL {label}");
	}

	static T Blank<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

	static void Set(object instance, string key, object value)
	{
		var field = instance.GetType().GetField(key, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
			?? throw new MissingFieldException(instance.GetType().Name, key);
		field.SetValue(instance, value);
	}

	// Inject only the fixture data required by the real WidgetLoader.
	static void Configure()
	{
		var creator = Blank<ObjectCreator>();
		Set(creator, "typeCache", new Cache<string, Type>(name => name == nameof(ProbeWidget)
			? typeof(ProbeWidget) : throw new InvalidOperationException(name)));
		Set(creator, "ctorCache", new Cache<Type, ConstructorInfo>(creator.GetCtor));

		var loader = Blank<WidgetLoader>();
		var definitions = new Dictionary<string, MiniYamlNode>();
		foreach (var id in new[] { "BROWSER", "PROMPT" })
			definitions.Add(id, new MiniYamlNode("Probe", new MiniYaml("")));
		Set(loader, "widgets", definitions);

		Game.ModData = Blank<ModData>();
		Set(Game.ModData, nameof(ModData.ObjectCreator), creator);
		Set(Game.ModData, nameof(ModData.WidgetLoader), loader);
		Ui.Initialize(Game.ModData);
	}

	static void Exercise(bool nested, int repeats)
	{
		var start = failures;
		var name = $"{(nested ? "menu" : "root")} cycles={repeats}";
		var root = new ProbeWidget();
		Ui.Root = root;
		var owner = nested ? new ProbeWidget() : root;
		if (nested)
			root.AddChild(owner);

		var menu = new ProbeWidget();
		owner.AddChild(menu);
		var browser = (ProbeWidget)Ui.OpenWindow("BROWSER", new WidgetArgs(), nested ? owner : null);
		var field = new ProbeWidget();
		browser.AddChild(field);
		Check(Ui.CurrentWindow() == browser && owner.Children.SequenceEqual([menu, browser]), name + " open");

		for (var i = 1; i <= repeats; i++)
		{
			var step = $"{name} step={i}";
			Check(field.TakeKeyboardFocus() && field.TakeMouseFocus(default), step + " browser focus");
			var prompt = (ProbeWidget)Ui.OpenWindow("PROMPT");
			var count = owner.Children.Count(c => c == browser);
			Check(count == 0, $"{step} hidden browser refs={count}");
			Check(Ui.CurrentWindow() == prompt && root.Children.Last() == prompt, step + " prompt on top");
			Check(browser.Hides == i && field.Hides == i && browser.Removals == 0, step + " hide without dispose");
			Check(Ui.KeyboardFocusWidget == null && Ui.MouseFocusWidget == null, step + " hidden focus released");
			Check(prompt.TakeKeyboardFocus() && prompt.TakeMouseFocus(default), step + " prompt focus");

			Ui.CloseWindow();
			count = owner.Children.Count(c => c == browser);
			Check(count == 1, $"{step} restored browser refs={count}");
			Check(Ui.CurrentWindow() == browser && browser.Parent == owner && owner.Children.Last() == browser,
				step + " restored owner and order");
			Check(prompt.Removals == 1 && !root.Children.Contains(prompt), step + " prompt detached");
			Check(Ui.KeyboardFocusWidget == null && Ui.MouseFocusWidget == null, step + " prompt focus released");
		}

		Check(field.TakeKeyboardFocus() && field.TakeMouseFocus(default), name + " refocus");
		Ui.CloseWindow();
		var remaining = owner.Children.Count(c => c == browser);
		Check(owner.Children.SequenceEqual([menu]), $"{name} Back browser refs={remaining}");
		Check(!nested || root.Children.SequenceEqual([owner]), name + " menu root preserved");
		Check(browser.Removals == 1 && field.Removals == 1 && menu.Removals == 0, name + " single disposal");
		Check(Ui.CurrentWindow() == null, name + " stack empty");
		Check(Ui.KeyboardFocusWidget == null && Ui.MouseFocusWidget == null, name + " Back focus released");
		Console.WriteLine($"{(failures == start ? "PASS" : "FAIL")} {name} failures={failures - start}");
	}

	public static int Run(string expected)
	{
		var actual = typeof(Ui).Assembly.Location;
		if (!string.Equals(expected, actual, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
			throw new InvalidOperationException("Unexpected engine assembly: " + actual);

		Console.WriteLine("OpenRA.Game.dll SHA256 " + Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(actual))));
		Configure();
		foreach (var nested in new[] { false, true })
			foreach (var repeats in new[] { 0, 1, 3 })
				Exercise(nested, repeats);

		Console.WriteLine($"checks={checks} failures={failures}");
		return failures == 0 ? 0 : 1;
	}
}
