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
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenRA.Mods.Pw
{
	// A selection of entries from a validated expansion package, keyed by the base asset path.
	internal sealed class PwPackMount<T>(string root, IReadOnlyDictionary<string, T> entries)
	{
		public IReadOnlyDictionary<string, T> Entries => entries;

		public PwPackMount<T> Select(Func<T, bool> include) =>
			new(root, entries.Where(e => include(e.Value)).ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal));

		public bool TryResolve(string path, out string file, out T entry)
		{
			var found = entries.TryGetValue(path, out entry);
			file = found ? Path.Combine(root, path) : null;
			return found;
		}
	}
}
