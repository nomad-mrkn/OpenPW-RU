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

namespace OpenRA.Mods.Pw
{
	[SettingsModule.YamlNode("PwUi")]
	public sealed class PwUiSettings : SettingsModule
	{
		public string Locale = "";

		public static PwUiSettings Current => Game.Settings?.GetOrCreate<PwUiSettings>(null);

		public static string LauncherOverride
		{
			get
			{
				var locale = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE");
				var launcherDefault = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE_DEFAULT");
				return locale == "ru" && launcherDefault == "ru" ? null : locale;
			}
		}

		static string Normalize(string locale)
		{
			if (string.Equals(locale, "ru", StringComparison.OrdinalIgnoreCase))
				return "ru";

			return string.Equals(locale, "en", StringComparison.OrdinalIgnoreCase) ? "en" : null;
		}

		public string SavedLocale => Normalize(Locale);

		public static string ResolveLocale()
		{
			var overridden = LauncherOverride;
			if (overridden != null)
				return Normalize(overridden) ?? "en";

			return Current?.SavedLocale ?? Normalize(Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE")) ?? "en";
		}
	}
}
