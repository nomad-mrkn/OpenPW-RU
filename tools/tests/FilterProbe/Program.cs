using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;

if (args.Length != 3 || !Directory.Exists(args[2]) || Directory.GetFileSystemEntries(args[2]).Length != 0)
	throw new ArgumentException("Expected a Common DLL path, a dependency directory and an empty test directory.");

var bin = Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
	var path = Path.Combine(bin, name.Name + ".dll");
	return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
var common = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
Console.WriteLine("Common SHA256 " + Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(common.Location))));
var type = common.GetType("OpenRA.Mods.Common.Widgets.Logic.LoadGameBrowserLogic", true);
const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
var instance = RuntimeHelpers.GetUninitializedObject(type);
FieldInfo Field(string name) => type.GetField(name, flags) ?? throw new MissingFieldException(name);
object Read(string name) => Field(name).GetValue(instance);
void Set(string name, object value) => Field(name).SetValue(instance, value);
void Filter() => type.GetMethod("ApplyFilter", flags).Invoke(instance, null);
var panel = Field("gameList").FieldType;
var settings = panel.BaseType.Assembly.GetType("OpenRA.Game", true).GetField("Settings");
var config = RuntimeHelpers.GetUninitializedObject(settings.FieldType);
var game = config.GetType().GetField("Game");
game.SetValue(config, RuntimeHelpers.GetUninitializedObject(game.FieldType));
settings.SetValue(null, config);
object CreatePanel()
{
	var widget = RuntimeHelpers.GetUninitializedObject(panel);
	var children = panel.GetField("Children");
	children.SetValue(widget, Activator.CreateInstance(children.FieldType));
	var layout = common.GetType("OpenRA.Mods.Common.Widgets.ListLayout", true);
	panel.GetField("Layout").SetValue(widget, Activator.CreateInstance(layout, widget));
	return widget;
}
Set("gameList", CreatePanel());
Set("playerList", CreatePanel());
Set("baseSavePath", Path.GetFullPath(args[2]));
var saves = (IList)Activator.CreateInstance(Field("saves").FieldType);
Set("saves", saves);
var entryType = type.GetNestedType("SaveEntry", flags);
var criteria = Read("filter");
void Search(string value) => criteria.GetType().GetField("SaveName").SetValue(criteria, value);
var selected = RuntimeHelpers.GetUninitializedObject(Field("selectedSave").FieldType);
void Populate()
{
	foreach (var file in new[] { "one.orasav", "two.orasav" })
	{
		var row = Activator.CreateInstance(entryType);
		entryType.GetField("Path").SetValue(row, file);
		saves.Add(row);
	}

	Set("selectedPath", "two.orasav");
	Set("selectedSave", selected);
}

var failures = 0;
void Check(bool value, string text)
{
	Console.WriteLine((value ? "PASS " : "FAIL ") + text);
	if (!value)
		failures++;
}

Populate();
foreach (var name in new[] { "", "o", "TWO" })
{
	Search(name);
	Filter();
	Check((string)Read("selectedPath") == "two.orasav" && Read("selectedSave") == selected,
		"preserve visible second row for [" + name + "]");
}

Search("zz");
Filter();
Check(Read("selectedPath") == null && Read("selectedSave") == null, "clear both selection fields at zero results");
Search("");
for (var i = 1; i <= 4; i++)
{
	saves.Clear();
	Populate();
	type.GetMethod("LoadGames", flags).Invoke(instance, [null, null]);
	Check(saves.Count == 0, $"reload empty folder {i} stale entries={saves.Count}");
	Filter();
	Check(Read("selectedPath") == null && Read("selectedSave") == null, "clear missing path on rebuild " + i);
}

Check(Directory.GetFileSystemEntries(args[2]).Length == 0, "test directory still empty");
Console.WriteLine("failures=" + failures);
return failures == 0 ? 0 : 1;
