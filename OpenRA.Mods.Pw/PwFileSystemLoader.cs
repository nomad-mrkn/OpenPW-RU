#region Copyright & License Information
/*
 * Copyright (c) The OpenRA Developers and Contributors
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using OpenRA.FileSystem;
using OpenRA.Mods.Common.FileSystem;

namespace OpenRA.Mods.Pw
{
	public sealed class PwFileSystemLoader : IFileSystemLoader, IFileSystemExternalContent
	{
		[FieldLoader.LoadUsing(nameof(LoadContentInstaller))]
		readonly ContentInstallerFileSystemLoader contentInstaller = null;

		static object LoadContentInstaller(MiniYaml yaml)
		{
			return FieldLoader.Load<ContentInstallerFileSystemLoader>(yaml);
		}

		void IFileSystemLoader.Mount(Manifest manifest, OpenRA.FileSystem.FileSystem fileSystem, ObjectCreator objectCreator)
		{
			contentInstaller.Mount(manifest, fileSystem, objectCreator);
			var requestedLocale = Environment.GetEnvironmentVariable("OPENPW_UI_LOCALE");
			var locale = string.Equals(requestedLocale, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";
			fileSystem.Mount($"pw|fluent/{locale}", "pw-ui");
		}

		bool IFileSystemExternalContent.InstallContentIfRequired(ModData modData)
		{
			return ((IFileSystemExternalContent)contentInstaller).InstallContentIfRequired(modData);
		}

		void IFileSystemExternalContent.ManageContent(ModData modData)
		{
			((IFileSystemExternalContent)contentInstaller).ManageContent(modData);
		}
	}
}
