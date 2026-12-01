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
using OpenRA.Scripting;

namespace OpenRA.Mods.Pw.Scripting
{
	[ScriptGlobal("PwCampaign")]
	public class PwCampaignGlobal : ScriptGlobal
	{
		public PwCampaignGlobal(ScriptContext context)
			: base(context) { }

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
