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
using System.IO;

namespace OpenRA.Mods.Pw
{
	[Flags]
	internal enum PwHdCategory { None = 0, Units = 1, Buildings = 2, Doodads = 4, Portraits = 8, Effects = 16 }

	internal enum PwHdMode { Legacy, Enabled, Disabled }

	[SettingsModule.YamlNode("HdPack")]
	internal sealed class PwHdSettings : SettingsModule
	{
		public PwHdMode Mode = PwHdMode.Legacy;
		public bool Units = true;
		public bool Buildings = true;
		public bool Doodads = true;
		public bool Portraits = true;

		public static string PackOverride => Environment.GetEnvironmentVariable("OPENPW_HD_PACK");
		public static PwHdSettings Current(Settings settings) => settings.GetOrCreate<PwHdSettings>(null, "pw");

		public static string PackRoot(string supportDir, string packOverride) =>
			string.IsNullOrWhiteSpace(packOverride) ? Path.Combine(supportDir, "Content", "pw-hd") : packOverride;

		public bool IsEnabled(bool legacyOptIn) => Mode == PwHdMode.Enabled || (Mode == PwHdMode.Legacy && legacyOptIn);

		public PwHdCategory Select(bool legacyOptIn) => !IsEnabled(legacyOptIn) ? PwHdCategory.None : PwHdCategory.Effects
			| (Units ? PwHdCategory.Units : PwHdCategory.None)
			| (Buildings ? PwHdCategory.Buildings : PwHdCategory.None)
			| (Doodads ? PwHdCategory.Doodads : PwHdCategory.None)
			| (Portraits ? PwHdCategory.Portraits : PwHdCategory.None);

		public void Reset()
		{
			Mode = PwHdMode.Legacy;
			Units = Buildings = Doodads = Portraits = true;
		}
	}
}
