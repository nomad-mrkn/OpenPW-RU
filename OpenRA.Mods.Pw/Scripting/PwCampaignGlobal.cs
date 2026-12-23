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
using System.Linq;
using OpenRA.Effects;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Primitives;
using OpenRA.Scripting;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Scripting
{
	[ScriptGlobal("PwCampaign")]
	public class PwCampaignGlobal : ScriptGlobal
	{
		public PwCampaignGlobal(ScriptContext context)
			: base(context) { }

		[Desc("The campaign map's folder name.")]
		public string MissionId => Path.GetFileName(Context.World.Map.Package?.Name.TrimEnd('/', '\\'));

		[Desc("Start the notification lifetime when the player can see the transmission.")]
		public void DisplayTransmission(string text, string speaker)
		{
			if (string.IsNullOrEmpty(text))
				return;

			var world = Context.World;
			var briefing = world.WorldActor.TraitOrDefault<PwBriefing>();
			if (briefing is { Closed: false } && PwBriefingLogic.WillShow(world))
				briefing.QueueTransmission(speaker, text);
			else
				TextNotificationsManager.AddMissionLine(speaker, text, Color.White);
		}

		[Desc("Reveal the area around an actor to one player for the given number of world ticks.")]
		public void RevealSight(Player player, Actor source, int duration)
		{
			var map = Context.World.Map;
			var sight = source.Info.TraitInfo<RevealsShroudInfo>();
			var cells = Shroud.ProjectedCellsInRange(map, source.Location, sight.Range, sight.MaxHeightDelta).ToArray();
			var key = new object();
			player.Shroud.AddSource(key, Shroud.SourceType.Visibility, cells);
			Context.World.AddFrameEndTask(w => w.Add(new DelayedAction(duration, () => player.Shroud.RemoveSource(key))));
		}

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

			PwCampaignProgress.MarkWon(MissionId);
		}
	}
}
