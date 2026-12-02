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

using System.IO;
using OpenRA.Mods.Common.Traits;
using OpenRA.Scripting;

namespace OpenRA.Mods.Pw.Scripting
{
	[ScriptGlobal("PwCampaign")]
	public class PwCampaignGlobal : ScriptGlobal
	{
		public PwCampaignGlobal(ScriptContext context)
			: base(context) { }

		[Desc("Return the starting berries selected for the human player, or the scenario's starting amount.")]
		public int StartingBerries(int scenarioAmount)
		{
			var world = Context.World;
			var defaultCash = world.Map.Rules.Actors[SystemActors.Player].TraitInfo<PlayerResourcesInfo>().DefaultCash;
			var selected = world.LobbyInfo.GlobalSettings.OptionOrDefault("startingcash", defaultCash.ToStringInvariant());
			return int.TryParse(selected, out var cash) && cash != defaultCash ? cash : scenarioAmount;
		}

		[Desc("Record this campaign mission as won (PwCampaignProgress), which opens the next one in the campaign menu.",
			"Not in a replay.")]
		public void Won()
		{
			var world = Context.World;
			if (world.IsReplay || world.Map.Package == null)
				return;

			PwCampaignProgress.MarkWon(Path.GetFileName(world.Map.Package.Name.TrimEnd('/', '\\')));
		}
	}
}
