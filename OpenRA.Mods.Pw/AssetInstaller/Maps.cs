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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Mods.Pw.Traits;

namespace OpenRA.Mods.Pw.AssetInstaller
{
	// The skirmish maps (docs/formats/map.md), each into maps/<slug>/ of the content folder:
	// - map.bin: the movement terrain per cell (tileset templates 1 Clear, 2 Ramp, 3 Water, 4 Cliff) from MAP1's flags;
	// - terrain.bin: "PWT1", u16 width, u16 height, u16 origin x, u16 origin y, then per cell (row by row) the original
	//   u32 MAP1 and u32 MAP2 words, which PwTerrainRenderer draws;
	// - map.yaml: title, tileset, players, a spawn at each start position, the map objects, the wild creatures and the
	//   starting berries (P_PLAYE 0x144, as PlayerResources.DefaultCash).
	// The map gets a one-cell border, so original cell (x, y) is OpenRA cell (x + 1, y + 1).
	public static class Maps
	{
		public const int Border = 1;
		const int GridSize = 256;
		const int TileBytes = 0x800;
		const uint WalkableBit = 1u << 29;
		const uint WaterBit = 1u << 30;

		// The first tile of each ground material in a tileset (docs/formats/trt.md); 6 is the liquid.
		static readonly int[] MaterialBase = { 0, 200, 400, 600, 800, 1000, 1200 };

		// Balance: hostile creatures that start too close to a player's start, moved away on the converted map (and the
		// test maps built on it): map, creature types, fewest cells from every start position.
		static readonly Dictionary<string, (string[] Types, int Distance)> KeepAway = new()
		{
			// The velociraptors lay 19 to 29 cells from the bases and raided them early.
			["2-one-vs-one"] = (new[] { "wild-velociraptor" }, 30),
		};

		// A map's terrain and objects, read from its sections: a skirmish .jw2 file or a campaign scenario (Campaign.cs).
		public sealed class Source
		{
			public string Title;
			public int Tileset, Width, Height;
			public int StartingBerries;
			public byte[] Map1, Map2;
			public List<(string Actor, int X, int Y, int? BerryAmount)> Objects;
		}

		// A live slot of the OBC unit table: a placed unit, building or creature, at its OpenRA cell.
		// OBC +0x10 holds the cap. Damage and regeneration change +0x18 (current HP).
		public sealed record Placed(int Slot, int Type, int Owner, string Actor, int X, int Y, int Facing, int Hp = 0, int MaxHp = 0,
			int Attack = 0, int Armor = 0, (int X, int Y, int Counter)? Placement = null, int Meat = 0, int Level = 0);

		// Original maps that also get a fixed copy (FixedCopy): the original's folder, the copy's folder and title.
		static readonly Dictionary<string, (string Slug, string Title)> FixedCopies = new()
		{
			["6-dino-hunting"] = ("6-dino-hunting-fixed", "(6) Dino Hunting Fixed"),
		};

		// Left out of the fixed copies: they are placed on dry land, where they cannot move.
		static readonly string[] WaterCreatures = { "wild-plesiosaurs", "wild-peleneustes" };

		public static void Export(InstallContext c)
		{
			var image = ImageNames(c);
			var slugs = new HashSet<string>();
			foreach (var file in c.Game.MapFiles())
			{
				try
				{
					ExportMap(c, new TrcArchive(file), image, Path.GetFileNameWithoutExtension(file), slugs);
				}
				catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
				{
					c.Warnings.Add($"{Path.GetFileName(file)}: {e.Message}");
				}
			}

			if (c.TestMaps)
				TestMaps.Export(c);
		}

		// The actor (image) name of each unit type of JW2_09.TRC (Units.ImageName); null for the empty types.
		public static Func<int, string> ImageNames(InstallContext c)
		{
			var types = c.Game.Archive("Jw2_09.trc");
			var images = new Dictionary<int, string>();
			return type =>
			{
				if (!images.TryGetValue(type, out var image))
				{
					var data = type < types.Entries.Count ? types.Read(type) : Array.Empty<byte>();
					var chr = data.Length < ChrFile.RecordSize + 0x400 ? null : new ChrFile(data);
					images[type] = image = chr == null || chr.Frames.All(g => g.Count == 0) ? null : Units.ImageName(types.Entries[type], chr);
				}

				return image;
			};
		}

		public static Source Read(Func<string, byte[]> section)
		{
			var pMap = section("P_MAP");
			var tileset = BitConverter.ToInt32(pMap, 0x160);
			var width = BitConverter.ToInt32(pMap, 0x164);
			var height = BitConverter.ToInt32(pMap, 0x168);
			if (tileset < 0 || tileset >= Terrain.Tilesets.Length || width <= 0 || width > GridSize || height <= 0 || height > GridSize)
				throw new InvalidDataException($"unexpected map header (tileset {tileset}, {width}x{height})");

			var pPlaye = section("P_PLAYE");
			if (pPlaye.Length < 0x148)
				throw new InvalidDataException($"P_PLAYE is too short for the starting berries ({pPlaye.Length} bytes)");

			return new Source
			{
				Title = Encoding.GetEncoding(949).GetString(pMap, 0, Math.Max(0, Array.IndexOf(pMap, (byte)0, 0, 0x20))),
				Tileset = tileset,
				Width = width,
				Height = height,
				StartingBerries = BitConverter.ToInt32(pPlaye, 0x144),
				Map1 = section("MAP1"),
				Map2 = section("MAP2"),
				Objects = MapObjects(section("MAP3"), Terrain.Tilesets[tileset].Name, width, height),
			};
		}

		static string Slug(string title) => Regex.Replace(title.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

		static void ExportMap(InstallContext c, TrcArchive jw2, Func<int, string> image, string fileName, HashSet<string> slugs)
		{
			var map = Read(jw2.Read);

			// Two maps with one title (the 2003 Korean release's Rank folder has "(4)_Four_Ways_v2.0", titled "(4) Four
			// Ways" as the original is): the second takes its title from its file name, so neither replaces the other.
			if (!slugs.Add(Slug(map.Title)))
			{
				map.Title = fileName.Replace('_', ' ');
				slugs.Add(Slug(map.Title));
			}

			var players = jw2.Read("P_SCENA")[4];
			var starts = StartPositions(jw2.Read("P_PLAYE"));

			// Only wild creatures (owner 8) are placed on the skirmish maps; they become Creeps actors.
			var creatures = PlacedUnits(jw2.Read("OBC"), jw2.Read("JW2"), image).Where(u => u.Owner == 8)
				.Select(u => (u.Actor, u.X, u.Y, u.Facing)).ToList();

			var slug = Slug(map.Title);
			if (KeepAway.TryGetValue(slug, out var keepAway))
				creatures = MoveAway(creatures, keepAway.Types, keepAway.Distance, starts, map.Objects, map.Map1, map.Width, map.Height);

			var folder = $"maps/{slug}";
			WriteTerrain(c, folder, map);
			c.WriteText($"{folder}/map.yaml", MapYaml(map, players, starts, creatures));

			if (FixedCopies.TryGetValue(slug, out var copy))
			{
				var fixedMap = FixedCopy(map, copy.Title);
				var landCreatures = creatures.Where(cr => !WaterCreatures.Contains(cr.Actor)).ToList();
				WriteTerrain(c, $"maps/{copy.Slug}", fixedMap);
				c.WriteText($"maps/{copy.Slug}/map.yaml", MapYaml(fixedMap, players, starts, landCreatures));
			}
		}

		// A copy of an original map with its bugs fixed, next to the original (converted as it is, bugs and all; the
		// original game has them too): the plateaus closed, no liquid where the map has no water, no sea creatures.
		static Source FixedCopy(Source map, string title)
		{
			var map1 = (byte[])map.Map1.Clone();
			SealPlateaus(map.Map1, map1, map.Width, map.Height);
			DrainLiquid(map.Map1, map1, map.Width, map.Height);
			return new Source
			{
				Title = title,
				Tileset = map.Tileset,
				Width = map.Width,
				Height = map.Height,
				StartingBerries = map.StartingBerries,
				Map1 = map1,
				Map2 = map.Map2,
				Objects = map.Objects,
			};
		}

		// The original's movement checks only MAP1's walkable bit (FUN_0045cf94), so a plateau whose cliff has a walkable
		// cell, or two walkable cells meeting at a corner, can be climbed. Walkable plateau cells (height 1 and up) that
		// touch walkable lowland (height 0) become unwalkable: no plateau can be entered on foot.
		static void SealPlateaus(byte[] source, byte[] target, int width, int height)
		{
			uint Cell(int x, int y) => BitConverter.ToUInt32(source, 4 * (y * GridSize + x));
			bool Walkable(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && (Cell(x, y) & WalkableBit) != 0;
			int Height(int x, int y) => (int)(Cell(x, y) >> 26) & 7;

			for (var y = 0; y < height; y++)
			{
				for (var x = 0; x < width; x++)
				{
					if (!Walkable(x, y) || Height(x, y) == 0)
						continue;

					var touchesLowland = false;
					for (var dy = -1; dy <= 1; dy++)
						for (var dx = -1; dx <= 1; dx++)
							touchesLowland |= (dx != 0 || dy != 0) && Walkable(x + dx, y + dy) && Height(x + dx, y + dy) == 0;

					if (touchesLowland)
						BitConverter.TryWriteBytes(target.AsSpan(4 * (y * GridSize + x)), Cell(x, y) & ~WalkableBit);
				}
			}
		}

		// The liquid material (6) in cells without the water bit: under the cliffs it shows as water at their foot. Each
		// such field takes the cell's most common other material, or else its neighbours'.
		static void DrainLiquid(byte[] source, byte[] target, int width, int height)
		{
			const int Liquid = 6;
			uint Cell(int x, int y) => BitConverter.ToUInt32(source, 4 * (y * GridSize + x));
			IEnumerable<int> Fields(uint cell) => Enumerable.Range(0, 6).Select(i => (int)(cell >> (3 * i)) & 7);
			int? MostCommon(IEnumerable<int> materials) =>
				materials.Where(m => m != Liquid).GroupBy(m => m).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
					.Select(g => (int?)g.Key).FirstOrDefault();

			for (var y = 0; y < height; y++)
			{
				for (var x = 0; x < width; x++)
				{
					var cell = BitConverter.ToUInt32(target, 4 * (y * GridSize + x));
					if ((cell & WaterBit) != 0 || !Fields(cell).Contains(Liquid))
						continue;

					var neighbours = Enumerable.Range(-1, 3).SelectMany(dy => Enumerable.Range(-1, 3).Select(dx => (X: x + dx, Y: y + dy)))
						.Where(p => p.X >= 0 && p.Y >= 0 && p.X < width && p.Y < height).SelectMany(p => Fields(Cell(p.X, p.Y)));
					var material = (uint)(MostCommon(Fields(cell)) ?? MostCommon(neighbours) ?? 0);
					for (var i = 0; i < 6; i++)
						if (((cell >> (3 * i)) & 7) == Liquid)
							cell = (cell & ~(7u << (3 * i))) | (material << (3 * i));

					BitConverter.TryWriteBytes(target.AsSpan(4 * (y * GridSize + x)), cell);
				}
			}
		}

		// map.bin (movement terrain) and terrain.bin (the original cells PwTerrainRenderer draws).
		public static void WriteTerrain(InstallContext c, string folder, Source map)
		{
			var (width, height) = (map.Width, map.Height);
			var mapWidth = width + 2 * Border;
			var mapHeight = height + 2 * Border;

			static uint Cell(byte[] layer, int x, int y) => BitConverter.ToUInt32(layer, 4 * (y * GridSize + x));

			// map.bin, format 2: tiles column by column (u16 template, u8 index), then the empty resource layer.
			using (var stream = new MemoryStream())
			using (var writer = new BinaryWriter(stream))
			{
				writer.Write((byte)2);
				writer.Write((ushort)mapWidth);
				writer.Write((ushort)mapHeight);
				writer.Write(17u);
				writer.Write(0u);
				writer.Write((uint)(3 * mapWidth * mapHeight + 17));
				for (var x = 0; x < mapWidth; x++)
				{
					for (var y = 0; y < mapHeight; y++)
					{
						var inside = x >= Border && y >= Border && x < width + Border && y < height + Border;
						writer.Write(inside ? MovementTemplate(Cell(map.Map1, x - Border, y - Border)) : (ushort)4);
						writer.Write((byte)0);
					}
				}

				writer.Write(new byte[2 * mapWidth * mapHeight]);
				writer.Flush();
				c.WriteFile($"{folder}/map.bin", stream.ToArray());
			}

			using (var stream = new MemoryStream())
			using (var writer = new BinaryWriter(stream))
			{
				writer.Write(Encoding.ASCII.GetBytes("PWT1"));
				writer.Write((ushort)width);
				writer.Write((ushort)height);
				writer.Write((ushort)Border);
				writer.Write((ushort)Border);
				for (var y = 0; y < height; y++)
				{
					for (var x = 0; x < width; x++)
					{
						writer.Write(Cell(map.Map1, x, y));
						writer.Write(Cell(map.Map2, x, y));
					}
				}

				writer.Flush();
				c.WriteFile($"{folder}/terrain.bin", stream.ToArray());
			}

			c.WriteFile($"{folder}/map.png", Preview(c, map));
		}

		// map.png is the unshrouded terrain raster used by the preview and in-game minimap.
		static byte[] Preview(InstallContext c, Source map)
		{
			var colors = PreviewTileColors(c.Game.Archive("Jw2_03.trc").Read(map.Tileset * 15));
			var rgba = new byte[4 * map.Width * map.Height];

			// Match the retained P01 grain with the stock CRT default seed and 256-cell row stride.
			var state = 1u;
			for (var y = 0; y < map.Height; y++)
			{
				for (var x = 0; x < GridSize; x++)
				{
					state = unchecked(state * 214013u + 2531011u);
					if (x >= map.Width)
						continue;

					var offset = 4 * (y * GridSize + x);
					var ground = BitConverter.ToUInt32(map.Map1, offset);
					var position = y % 10 * 20 + x % 20;
					var (r, g, b) = (0, 0, 0);
					for (var i = 0; i < 6; i++)
					{
						var material = Math.Min((int)(ground >> (3 * i)) & 7, 6);
						var color = colors[MaterialBase[material] + position];
						(r, g, b) = (r + color.R, g + color.G, b + color.B);
					}

					var overlay = map.Map2[offset];
					var piece = overlay & 0x3f;
					if (piece == 0)
						(r, g, b) = (r >> 3, g >> 3, b >> 3);
					else
					{
						var variant = overlay >> 6;

						// Stock's minimap lookup for large ramps reads tiles 2443 through 2446.
						var tile = piece == 63 ? 2443 + variant : PwTerrainRenderer.OverlayTileIndex(piece, variant) ?? MaterialBase[5] + position;
						var color = colors[tile];
						(r, g, b) = ((r + color.R * 8) >> 4, (g + color.G * 8) >> 4, (b + color.B * 8) >> 4);
					}

					var height = (int)(ground >> 26) & 7;
					var bright = height == 0 ? 0 : height * 2 + 2;
					var grain = (int)((state >> 16) & 0x7fff) % 3 + 6;
					var at = 4 * (y * map.Width + x);
					var (red, green, blue) = (Math.Min(31, (r + bright) * grain >> 3), Math.Min(63, (g + bright * 2) * grain >> 3), Math.Min(31, (b + bright) * grain >> 3));
					rgba[at] = (byte)(red << 3 | red >> 2);
					rgba[at + 1] = (byte)(green << 2 | green >> 4);
					rgba[at + 2] = (byte)(blue << 3 | blue >> 2);
					rgba[at + 3] = 255;
				}
			}

			return new Png(rgba, SpriteFrameType.Rgba32, map.Width, map.Height).Save();
		}

		// Stock averages every sixteenth RGB565 pixel of a tile, skipping its two color keys.
		static (int R, int G, int B)[] PreviewTileColors(byte[] tiles)
		{
			var colors = new (int R, int G, int B)[tiles.Length / TileBytes];
			for (var tile = 0; tile < colors.Length; tile++)
			{
				var (r, g, b, count) = (0, 0, 0, 0);
				for (var offset = tile * TileBytes; offset < (tile + 1) * TileBytes; offset += 32)
				{
					var word = BitConverter.ToUInt16(tiles, offset);
					if (word is 0x07e0 or 0xf81f)
						continue;

					(r, g, b) = (r + (word >> 11), g + ((word >> 5) & 63), b + (word & 31));
					count++;
				}

				if (count != 0)
					colors[tile] = (r / count, g / count, b / count);
			}

			return colors;
		}

		// The map.yaml fields before Players.
		public static string Header(Source map, string title, string author, string visibility, string categories)
		{
			return $"MapFormat: 12\n\nRequiresMod: pw\n\nTitle: {title}\n\nAuthor: {author}\n\nTileset: {Terrain.Tilesets[map.Tileset].Id}\n\n" +
				$"MapSize: {map.Width + 2 * Border},{map.Height + 2 * Border}\n\nBounds: {Border},{Border},{map.Width},{map.Height}\n\n" +
				$"Visibility: {visibility}\n\nCategories: {categories}\n\n";
		}

		// The map objects as Neutral actors, Object<n>.
		public static void AppendObjects(StringBuilder s, Source map)
		{
			for (var i = 0; i < map.Objects.Count; i++)
			{
				var (actor, x, y, berryAmount) = map.Objects[i];
				s.Append(CultureInfo.InvariantCulture, $"\tObject{i}: {actor}\n\t\tOwner: Neutral\n\t\tLocation: {x},{y}\n");
				if (berryAmount.HasValue)
					s.Append(CultureInfo.InvariantCulture, $"\t\tPwBerryAmount: {berryAmount.Value}\n");
			}
		}

		// MAP1 bits 29-31: walkable, water, buildable (docs/formats/map.md).
		static ushort MovementTemplate(uint map1)
		{
			var flags = map1 >> 29;
			if ((flags & 2) != 0)
				return 3;

			if ((flags & 1) != 0)
				return (ushort)((flags & 4) != 0 ? 1 : 2);

			return 4;
		}

		// MAP3 objects (docs/formats/map.md): kind 3 doodads (code bits 0-7: doodad code >> 2, variant code & 3) and kind 1
		// berry bushes (variant bits 2-3, stock bits 12-27; the second cell, bit 11, belongs to the same bush).
		static List<(string Actor, int X, int Y, int? BerryAmount)> MapObjects(byte[] map3, string tileset, int width, int height)
		{
			var objects = new List<(string Actor, int X, int Y, int? BerryAmount)>();
			for (var y = 0; y < height; y++)
			{
				for (var x = 0; x < width; x++)
				{
					var value = BitConverter.ToUInt32(map3, 4 * (y * GridSize + x));
					var kind = (value >> 8) & 7;
					if (kind == 3 && (value & 0xff) >> 2 < Objects.Doodads)
						objects.Add((Objects.DoodadActor(tileset, (int)(value & 0xff) >> 2, (int)value & 3), x + Border, y + Border, null));
					else if (kind == 1 && (value & 0x800) == 0)
						objects.Add((Objects.BushActor((int)(value >> 2) & 3), x + Border, y + Border, (int)(value >> 12) & 0xffff));
				}
			}

			return objects;
		}

		// OBC (docs/formats/map.md): the game's unit array as the editor saved it, 0x1d0-byte slots; the campaign's teams
		// refer to units by slot. The units on the map are the live list: from the slot at JW2 +0x143c (a byte offset into
		// OBC), each slot's +0x1cc is the next one's (0 ends it). The other slots are units deleted in the editor (the
		// free list, from JW2 +0x1440), which still hold their type and place: P01 has 91 live units and 90 deleted ones.
		// Positions are pixels (a building's is its footprint's top-left corner, which is how its sprites are placed,
		// Units.cs), so every kind lands on cell position / 32. Facing 1-8 runs clockwise from north. Types without art
		// (the "Null" entries) are left out.
		public static List<Placed> PlacedUnits(byte[] obc, byte[] jw2, Func<int, string> image)
		{
			const int SlotSize = 0x1d0;
			var units = new List<Placed>();
			var seen = new HashSet<int>();
			for (var at = BitConverter.ToInt32(jw2, 0x143c); at > 0 && at % SlotSize == 0 && at + SlotSize <= obc.Length && seen.Add(at);
				at = BitConverter.ToInt32(obc, at + 0x1cc))
			{
				var slot = at / SlotSize;
				var o = at;

				var type = BitConverter.ToInt32(obc, o);
				var actor = type >= 0 && type < 170 ? image(type) : null;
				if (actor == null)
					continue;

				var facing = Math.Clamp(BitConverter.ToInt32(obc, o + 0xa8), 1, 8);
				var level = BitConverter.ToInt32(obc, o + 0x54);
				var x = BitConverter.ToInt32(obc, o + 0xb8);
				var y = BitConverter.ToInt32(obc, o + 0xbc);
				units.Add(new Placed(slot, type, BitConverter.ToInt32(obc, o + 4), actor,
					x / 32 + Border, y / 32 + Border,
					(1024 - (facing - 1) * 128) % 1024,
					BitConverter.ToInt32(obc, o + 0x18), BitConverter.ToInt32(obc, o + 0x10),
					BitConverter.ToInt32(obc, o + 0x1c), BitConverter.ToInt32(obc, o + 0x20),
					type < 96 || type >= 160 ? (x % 32, y % 32, BitConverter.ToInt32(obc, o + 0x64)) : null,
					type < 64 ? BitConverter.ToInt32(obc, o + 0x2c) : 0,
					type < 64 && level is > 0 and <= 9 ? level : 0));
			}

			return units;
		}

		// Each creature of the given types closer than distance cells to a start goes to the nearest walkable free cell
		// that is at least that far from every start (and 3 cells from the other moved ones), or stays if there is none.
		static List<(string Actor, int X, int Y, int Facing)> MoveAway(List<(string Actor, int X, int Y, int Facing)> creatures,
			string[] types, int distance, List<(int X, int Y)> starts, List<(string Actor, int X, int Y, int? BerryAmount)> objects, byte[] map1,
			int width, int height)
		{
			static int Squared(int x, int y, (int X, int Y) p) => (x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y);
			bool FarFromStarts(int x, int y) => starts.All(st => Squared(x, y, st) >= distance * distance);

			var taken = objects.Select(o => (o.X, o.Y)).Concat(objects.Select(o => (o.X + 1, o.Y)))
				.Concat(creatures.Select(c => (c.X, c.Y))).ToHashSet();
			var moved = new List<(int X, int Y)>();
			var result = new List<(string Actor, int X, int Y, int Facing)>();
			foreach (var c in creatures)
			{
				if (!types.Contains(c.Actor) || FarFromStarts(c.X, c.Y))
				{
					result.Add(c);
					continue;
				}

				var cell = Enumerable.Range(Border, width).SelectMany(x => Enumerable.Range(Border, height).Select(y => (X: x, Y: y)))
					.Where(p => FarFromStarts(p.X, p.Y) && !taken.Contains(p) && moved.All(m => Squared(p.X, p.Y, m) >= 9)
						&& MovementTemplate(BitConverter.ToUInt32(map1, 4 * ((p.Y - Border) * GridSize + p.X - Border))) is 1 or 2)
					.OrderBy(p => Squared(p.X, p.Y, (c.X, c.Y)))
					.Select(p => ((int X, int Y)?)p).FirstOrDefault();

				if (cell == null)
				{
					result.Add(c);
					continue;
				}

				moved.Add(cell.Value);
				taken.Add(cell.Value);
				result.Add((c.Actor, cell.Value.X, cell.Value.Y, c.Facing));
			}

			return result;
		}

		// P_PLAYE 0x2d4: (x, y) pixel pairs, ended by -1.
		static List<(int X, int Y)> StartPositions(byte[] pPlaye)
		{
			var starts = new List<(int X, int Y)>();
			for (var o = 0x2d4; o + 8 <= pPlaye.Length; o += 8)
			{
				var x = BitConverter.ToInt32(pPlaye, o);
				if (x == -1)
					break;

				starts.Add((x / 32 + Border, BitConverter.ToInt32(pPlaye, o + 4) / 32 + Border));
			}

			return starts;
		}

		static string MapYaml(Source map, int players, List<(int X, int Y)> starts, List<(string Actor, int X, int Y, int Facing)> creatures)
		{
			var multi = Enumerable.Range(0, players).Select(i => $"Multi{i}").ToList();
			var s = new StringBuilder(Header(map, map.Title, "Wizard Soft", "Lobby", "Conquest"));
			s.Append("Players:\n");
			s.Append("\tPlayerReference@Neutral:\n\t\tName: Neutral\n\t\tOwnsWorld: True\n\t\tNonCombatant: True\n\t\tFaction: Random\n");
			s.Append("\tPlayerReference@Creeps:\n\t\tName: Creeps\n\t\tNonCombatant: True\n\t\tFaction: Random\n");
			s.Append(CultureInfo.InvariantCulture, $"\t\tEnemies: {string.Join(", ", multi)}\n");
			foreach (var m in multi)
				s.Append(CultureInfo.InvariantCulture, $"\tPlayerReference@{m}:\n\t\tName: {m}\n\t\tPlayable: True\n\t\tFaction: Random\n\t\tEnemies: Creeps\n");

			s.Append("\nActors:\n");
			for (var i = 0; i < starts.Count; i++)
				s.Append(CultureInfo.InvariantCulture, $"\tActor{i}: mpspawn\n\t\tOwner: Neutral\n\t\tLocation: {starts[i].X},{starts[i].Y}\n");

			AppendObjects(s, map);
			for (var i = 0; i < creatures.Count; i++)
			{
				var (actor, x, y, facing) = creatures[i];
				s.Append(CultureInfo.InvariantCulture, $"\tCreature{i}: {actor}\n\t\tOwner: Creeps\n\t\tLocation: {x},{y}\n\t\tFacing: {facing}\n");
			}

			// P_PLAYE 0x144: the original skirmish maps mostly give 400, but (4) Jurassic War gives 1000.
			s.Append("\nRules:\n\tplayer:\n\t\tPlayerResources:\n");
			s.Append(CultureInfo.InvariantCulture, $"\t\t\tDefaultCash: {map.StartingBerries}\n");

			return s.ToString();
		}
	}
}
