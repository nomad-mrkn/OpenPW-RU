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

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenRA.FileSystem;

namespace OpenRA.Mods.Pw
{
	// Keep the common dialogs and their logic. WidgetLoader evaluates these expressions
	// before it initializes the list templates, filter toggle and map preview.
	sealed class PwDialogLayouts(IReadOnlyFileSystem files, string uiLocale) : IReadOnlyPackage
	{
		static readonly Dictionary<string, string> Dialogs = new()
		{
			{ "gamesave-browser.yaml", "Background@GAMESAVE_BROWSER_PANEL" },
			{ "load-game-browser.yaml", "Background@LOAD_GAME_BROWSER_PANEL" },
			{ "map-chooser.yaml", "Background@MAPCHOOSER_PANEL" }
		};

		public string Name => "pw-dialogs";
		public IEnumerable<string> Contents => Dialogs.Keys;
		public bool Contains(string filename) => Dialogs.ContainsKey(filename);

		public Stream GetStream(string filename)
		{
			if (!Dialogs.TryGetValue(filename, out var key))
				return null;

			var path = "common|chrome/" + filename;
			using var source = files.Open(path);
			var layouts = MiniYaml.FromStream(source, path).Select(n => new MiniYamlNodeBuilder(n)).ToArray();
			var dialog = layouts.Single(n => n.Key == key).Value;
			dialog.Nodes.Single(n => n.Key == "Width").Value.Value = "900 - (900 - WINDOW_WIDTH) * (WINDOW_WIDTH < 900)";

			static MiniYamlBuilder Child(MiniYamlBuilder root, string child)
			{
				var children = root.Nodes.Single(n => n.Key == "Children").Value;
				return children.Nodes.Single(n => n.Key == child).Value;
			}

			static void SetWidth(MiniYamlBuilder root, string child, string width) =>
				Child(root, child).Nodes.Single(n => n.Key == "Width").Value.Value = width;

			if (filename == "load-game-browser.yaml")
				SetWidth(dialog, "Container@SAVE_LIST_CONTAINER", "PARENT_WIDTH - 501");

			if (filename == "map-chooser.yaml")
			{
				var generator = layouts.Single(n => n.Key == "Container@MAPCHOOSER_GENERATE_PANEL");
				SetWidth(generator.Value, "ScrollPanel@OPTIONS_PANEL", "PARENT_WIDTH - 375");

				if (uiLocale == "ru")
				{
					// The Russian caption measures 58 px. Keep the full search box and the right-aligned sort controls.
					var filters = Child(dialog, "Container@FILTER_ORDER_CONTROLS");
					SetWidth(filters, "Label@FILTER_DESC", "60");
					foreach (var id in new[] { "TextField@MAPFILTER_INPUT", "Label@FILTER_DESC_JOINER", "DropDownButton@GAMEMODE_FILTER" })
					{
						var x = Child(filters, id).Nodes.Single(n => n.Key == "X").Value;
						x.Value = $"({x.Value}) + 20";
					}
				}
			}
			else
				SetWidth(dialog, "Button@RENAME_BUTTON", "130");

			return new MemoryStream(Encoding.UTF8.GetBytes(layouts.WriteToString()), writable: false);
		}

		public IReadOnlyPackage OpenPackage(string filename, OpenRA.FileSystem.FileSystem context) => null;
		public void Dispose() { }
	}
}
