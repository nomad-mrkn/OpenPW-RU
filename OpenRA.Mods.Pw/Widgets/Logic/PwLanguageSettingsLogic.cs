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

using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwLanguageSettingsLogic : ChromeLogic
	{
		[FluentReference]
		const string Russian = "options-pw-settings-language.ru";

		[FluentReference]
		const string English = "options-pw-settings-language.en";

		static readonly string[] Locales = ["ru", "en"];

		[ObjectCreator.UseCtor]
		public PwLanguageSettingsLogic(ModData modData, ISettingsLogic settingsLogic, string panelID, string label)
		{
			var settings = PwUiSettings.Current;
			var initialValue = settings.Locale;
			var activeLocale = ((PwFileSystemLoader)modData.FileSystemLoader).UiLocale;
			settingsLogic.RegisterSettingsPanel(panelID, label, panel =>
			{
				var dropdown = panel.Get<DropDownButtonWidget>("PW_UI_LOCALE");
				string SelectedLocale() => settings.SavedLocale ?? PwUiSettings.ResolveLocale();
				dropdown.GetText = () => LanguageName(SelectedLocale());
				dropdown.OnMouseDown = _ => dropdown.ShowDropDown("LABEL_DROPDOWN_TEMPLATE", 100, Locales, (locale, template) =>
				{
					var item = ScrollItemWidget.Setup(template,
						() => SelectedLocale() == locale, () => settings.Locale = locale);
					item.Get<LabelWidget>("LABEL").GetText = () => LanguageName(locale);
					return item;
				});
				panel.Get<LabelWidget>("PW_UI_LOCALE_OVERRIDE").IsVisible = () => PwUiSettings.LauncherOverride != null;

				return () => settings.Locale != initialValue && PwUiSettings.ResolveLocale() != activeLocale;
			}, _ => () => settings.Locale = "");
		}

		static string LanguageName(string locale) => FluentProvider.GetMessage(locale == "ru" ? Russian : English);
	}
}
