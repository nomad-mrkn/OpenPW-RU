#region Copyright & License Information
/*
 * Copyright (c) OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3
 * of the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Linq;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwHdSettingsLogic : ChromeLogic
	{
		[ObjectCreator.UseCtor]
		public PwHdSettingsLogic(ModData modData, SettingsLogic settingsLogic, string panelID, string label)
		{
			var loader = modData.SpriteLoaders.OfType<PwPngSheetLoader>().Single();
			var settings = PwHdSettings.Current(Game.Settings);
			var graphics = Game.Settings.Graphics;
			settingsLogic.RegisterSettingsPanel(panelID, label, panel => BindPanel(panel, loader, settings, graphics),
				_ => () => Reset(loader, settings, graphics));
		}

		internal static Func<bool> BindPanel(Widget panel, PwPngSheetLoader loader, PwHdSettings settings, GraphicSettings graphics)
		{
			var categories = loader.AvailableCategories;
			var available = categories != PwHdCategory.None;
			var global = panel.Get<CheckboxWidget>("HD_ENABLED");
			global.IsDisabled = () => !available;
			global.IsChecked = () => available && settings.IsEnabled(loader.LegacyOptIn);
			global.OnClick = () =>
			{
				var enable = !settings.IsEnabled(loader.LegacyOptIn);
				settings.Mode = enable ? PwHdMode.Enabled : PwHdMode.Disabled;
				graphics.HighResolutionWorldRendering = enable;
			};

			BindCategory("HD_UNITS", PwHdCategory.Units, () => settings.Units, () => settings.Units = !settings.Units);
			BindCategory("HD_BUILDINGS", PwHdCategory.Buildings, () => settings.Buildings, () => settings.Buildings = !settings.Buildings);
			BindCategory("HD_DOODADS", PwHdCategory.Doodads, () => settings.Doodads, () => settings.Doodads = !settings.Doodads);
			BindCategory("HD_PORTRAITS", PwHdCategory.Portraits, () => settings.Portraits, () => settings.Portraits = !settings.Portraits);
			panel.Get("HD_PACK_UNAVAILABLE").IsVisible = () => !available;
			panel.Get("HD_PACK_RESTART").IsVisible = () => available;
			return () => (settings.Select(loader.LegacyOptIn) & categories) != (loader.StartupCategories & categories) ||
				graphics.HighResolutionWorldRendering != loader.StartupCompositorEnabled;

			void BindCategory(string id, PwHdCategory category, Func<bool> isChecked, Action toggle)
			{
				var checkbox = panel.Get<CheckboxWidget>(id);
				var present = (categories & category) != 0;
				checkbox.IsDisabled = () => !present || !global.IsChecked();
				checkbox.IsChecked = () => present && isChecked();
				checkbox.OnClick = toggle;
			}
		}

		internal static void Reset(PwPngSheetLoader loader, PwHdSettings settings, GraphicSettings graphics)
		{
			if (loader.AvailableCategories == PwHdCategory.None)
				return;

			var wasEnabled = settings.IsEnabled(loader.LegacyOptIn);
			settings.Reset();
			if (wasEnabled != settings.IsEnabled(loader.LegacyOptIn))
				graphics.HighResolutionWorldRendering = !wasEnabled;
		}
	}
}
