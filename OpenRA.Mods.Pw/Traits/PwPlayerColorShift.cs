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

using System.Collections.Generic;
using System.Linq;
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
	}
}
