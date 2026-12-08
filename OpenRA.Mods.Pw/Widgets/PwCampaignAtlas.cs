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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenRA.FileFormats;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw.Widgets
{
	internal sealed class PwCampaignAtlas
	{
		readonly Dictionary<string, Sprite> images;

		public PwCampaignAtlas(IReadOnlyFileSystem files, string collection)
		{
			var definition = ChromeProvider.Collections[collection];
			using var stream = files.Open(definition.Image);
			var atlas = new Png(stream);
			var sheet = ChromeProvider.GetImage(collection, "background").Sheet;
			images = ReadRegions(atlas, definition.Regions).ToDictionary(r => r.Key,
				r => new Sprite(sheet, r.Value, TextureChannel.RGBA));
		}

		public Sprite GetImage(string name) => images[name];

		internal static Dictionary<string, Rectangle> ReadRegions(Png atlas, IReadOnlyDictionary<string, Rectangle> layout)
		{
			// Chrome.ExportTribeSelect packs opaque frames in shelves, with a transparent pixel between
			// frames and shelves. Localized buttons have different widths, which also move subsequent frames.
			bool Opaque(int x, int y) => x < atlas.Width && y < atlas.Height &&
				atlas.Data[(y * atlas.Width + x) * atlas.PixelStride + 3] != 0;

			var names = layout.Where(r => !r.Key.StartsWith("area-", StringComparison.Ordinal))
				.OrderBy(r => r.Value.Y).ThenBy(r => r.Value.X).Select(r => r.Key);
			var regions = new Dictionary<string, Rectangle>();
			var x = 0;
			var y = 0;
			var shelfHeight = 0;
			foreach (var name in names)
			{
				if (!Opaque(x, y))
				{
					x = 0;
					y += shelfHeight + 1;
					shelfHeight = 0;
				}

				if (!Opaque(x, y))
					throw new InvalidDataException($"Missing campaign atlas frame {name}.");

				var right = x + 1;
				while (Opaque(right, y))
					right++;
				var bottom = y + 1;
				while (Opaque(x, bottom))
					bottom++;

				regions.Add(name, new Rectangle(x, y, right - x, bottom - y));
				x = right + 1;
				shelfHeight = Math.Max(shelfHeight, bottom - y);
			}

			return regions;
		}
	}
}
