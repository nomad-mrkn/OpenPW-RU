#region Copyright & License Information
/*
 * Copyright (c) OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3
 * License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using OpenRA.FileSystem;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public sealed class PwPlayerColorShiftInfo : PlayerColorShiftInfo
	{
		public override object Create(ActorInitializer init) => new PwPlayerColorShift(this);
	}

	sealed class PwPlayerColorShift(PwPlayerColorShiftInfo info) : ILoadsPlayerPalettes
	{
		readonly PlayerColorShift shift = new(info);

		public void LoadPlayerPalettes(WorldRenderer wr, string playerName, Color color, bool replaceExisting)
		{
			if (wr.World.Map.Categories.Contains("Campaign"))
			{
				var owner = wr.World.Players.FirstOrDefault(p => p.InternalName == playerName);
				if (owner is { NonCombatant: false } && color == Player.GetColor(owner)
					&& PwTeamColors.CampaignInk.TryGetValue(owner.PlayerReference.Color, out var ink))
					color = Color.FromArgb(PwTeamColors.Expand565(ink.Mobile));
			}

			shift.LoadPlayerPalettes(wr, playerName, color, replaceExisting);
		}
	}

	static class PwTeamColors
	{
		internal const int FirstShade = 245;
		internal const int ShadeCount = 10;
		internal const string ProfileFile = "team-colors.json";

		// The converted campaign color identifies the original owner slot. Radar uses shades 0 and 3.
		internal static readonly Dictionary<Color, (ushort Mobile, ushort Building)> CampaignInk = new()
		{
			{ Color.FromArgb(0xffe02020), (0xf585, 0xfca1) },
			{ Color.FromArgb(0xff2050e0), (0x6b5d, 0x31b8) },
			{ Color.FromArgb(0xff20c020), (0xea85, 0xe9c4) },
			{ Color.FromArgb(0xffe0c020), (0xa296, 0x8173) },
			{ Color.FromArgb(0xff20c0c0), (0x9a23, 0x7961) },
			{ Color.FromArgb(0xffc020c0), (0xe6e3, 0xd5e2) },
			{ Color.FromArgb(0xffe08020), (0xedf4, 0xccb0) },
			{ Color.FromArgb(0xffa0a0a0), (0x35f2, 0x1d2e) },
		};

		internal static uint Expand565(uint word)
		{
			var r = (word >> 11) & 31;
			var g = (word >> 5) & 63;
			var b = word & 31;
			return 0xff000000 | ((r << 3 | r >> 2) << 16) | ((g << 2 | g >> 4) << 8) | (b << 3 | b >> 2);
		}

		internal static uint RadarInk(bool isViewer, bool nonCombatant, bool campaign, bool opponent,
			string owner, Color mapColor, Color playerColor, Color engineColor, bool building, Profile profile)
		{
			if (isViewer)
				return Expand565(building ? 0x05e2u : 0x07c2u);
			if (nonCombatant)
				return Expand565(building ? 0x6b6du : 0x8430u);
			if (campaign && CampaignInk.TryGetValue(mapColor, out var ink))
				return Expand565(building ? ink.Building : ink.Mobile);
			if (!campaign && opponent && engineColor == playerColor && profile.Skirmish.TryGetValue(owner, out var markers))
				return Expand565(markers[building ? 1 : 0]);

			return engineColor.ToArgb();
		}

		internal sealed class Profile
		{
			internal static readonly Profile Empty = new();
			public Dictionary<string, ushort[]> Campaign { get; init; } = new(StringComparer.Ordinal);
			public Dictionary<string, ushort[]> Skirmish { get; init; } = new(StringComparer.Ordinal);

			internal static Profile Read(Stream stream)
			{
				var profile = JsonSerializer.Deserialize<Profile>(stream);
				if (profile?.Campaign == null || profile.Skirmish == null ||
					profile.Campaign.Any(pair => pair.Key.Length != 8 ||
						pair.Key.Any(c => !char.IsAsciiHexDigitLower(c)) || pair.Value?.Length != ShadeCount) ||
					profile.Skirmish.Any(pair => pair.Value?.Length != 2 || pair.Value[0] == pair.Value[1]))
					throw new InvalidDataException($"Invalid {ProfileFile} team colors.");

				return profile;
			}

			internal static Profile Load(IReadOnlyFileSystem files)
			{
				if (!files.TryOpen("content|" + ProfileFile, out var stream))
					return Empty;

				using (stream)
					return Read(stream);
			}

			// Include the ramp in the generated path so a changed profile cannot select a stale variant.
			internal static string VariantPath(string filename, ushort[] ramp) =>
				$"team-colors/{string.Concat(ramp.Select(word => $"{word:x4}"))}/{filename}";
		}
	}
}
