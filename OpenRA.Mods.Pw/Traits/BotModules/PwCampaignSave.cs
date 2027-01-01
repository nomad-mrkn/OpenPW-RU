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

using System.Collections.Generic;
using System.Linq;
using OpenRA.Mods.Common.Traits.BotModules.Squads;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public partial class PwCampaignBotModule : IGameSaveTraitData
	{
		// Playback restores issued orders but skips the bot ticks that chose them.
		List<MiniYamlNode> IGameSaveTraitData.IssueTraitData(Actor self)
		{
			if (IsTraitDisabled || !player.IsBot)
				return null;

			static string Members(IEnumerable<Actor> actors) => FieldSaver.FormatValue(actors.Select(a => a.ActorID).ToArray());

			var data = new List<MiniYamlNode>
			{
				new("PwCampaign", Name),
				new("Attacks", FieldSaver.FormatValue(attacks)),
				new("LastInterval", FieldSaver.FormatValue(lastInterval)),
				new("WantsGathering", FieldSaver.FormatValue(wantsGathering)),
				new("WantsMorphosis", FieldSaver.FormatValue(wantsMorphosis)),
				new("Assigned", Members(assigned)),
				new("Attacking", Members(attacking))
			};

			// Campaign bots do not run the skirmish squad manager.
			foreach (ISquadBotSaveData gatherer in self.TraitsImplementing<PwGathererBotModule>())
				if (gatherer.SaveSquadData() is { } assignments)
					data.Add(new MiniYamlNode(gatherer.SaveKey, "", assignments));

			if (pendingHunters.Count != 0)
				data.Add(new MiniYamlNode("PendingHunters", Members(pendingHunters)));

			if (self.Trait<PwAssaultBotModule>().CurrentOpponent is Player opponent)
				data.Add(new MiniYamlNode("Opponent", opponent.InternalName));

			if (added.Count != 0)
				data.Add(new MiniYamlNode("Added", "", added.Select(kv => new MiniYamlNode(kv.Key, FieldSaver.FormatValue(kv.Value))).ToList()));

			if (squad != null)
			{
				data.Add(new MiniYamlNode("Squad", Members(squad)));
				data.Add(new MiniYamlNode("GatherAt", FieldSaver.FormatValue(gatherAt)));
				data.Add(new MiniYamlNode("TargetCell", FieldSaver.FormatValue(targetCell)));
				data.Add(new MiniYamlNode("AssemblyUpdates", FieldSaver.FormatValue(assemblyUpdates)));
			}

			for (var i = 0; i < alarms.Length; i++)
				if (alarms[i] is Alarm alarm)
					data.Add(new MiniYamlNode($"Alarm{i}", FieldSaver.FormatValue(alarm.Position),
						new List<MiniYamlNode> { new("Guards", Members(alarm.Guards)) }));

			return data;
		}

		void IGameSaveTraitData.ResolveTraitData(Actor self, MiniYaml data)
		{
			var nodes = data.ToDictionary();
			if (IsTraitDisabled || !nodes.TryGetValue("PwCampaign", out var owner) || owner.Value != Name)
				return;

			T Read<T>(string key) => FieldLoader.GetValue<T>(key, nodes[key].Value);
			IEnumerable<Actor> Members(MiniYaml node) => FieldLoader.GetValue<uint[]>("Members", node.Value)
				.Select(world.GetActorById).Where(a => a != null && !LostMember(a));

			attacks = Read<int>("Attacks");
			lastInterval = Read<int>("LastInterval");
			wantsGathering = Read<bool>("WantsGathering");
			wantsMorphosis = Read<bool>("WantsMorphosis");
			assigned.Clear();
			assigned.UnionWith(Members(nodes["Assigned"]));
			pendingHunters.Clear();
			if (nodes.TryGetValue("PendingHunters", out var pending))
				pendingHunters.AddRange(Members(pending).Where(assigned.Contains));
			resumeHunters = pendingHunters.Count != 0;
			attacking.Clear();
			attacking.UnionWith(Members(nodes["Attacking"]));
			foreach (ISquadBotSaveData gatherer in self.TraitsImplementing<PwGathererBotModule>())
				if (nodes.TryGetValue(gatherer.SaveKey, out var assignments))
					gatherer.LoadSquadData(assignments);

			if (nodes.TryGetValue("Opponent", out var enemy))
				self.Trait<PwAssaultBotModule>().CurrentOpponent = world.Players.FirstOrDefault(p => p.InternalName == enemy.Value);

			added.Clear();
			if (nodes.TryGetValue("Added", out var settings))
				foreach (var node in settings.Nodes)
					added[node.Key] = FieldLoader.GetValue<int>(node.Key, node.Value.Value);

			if (nodes.TryGetValue("Squad", out var party))
			{
				squad = Members(party).ToList();
				gatherAt = Read<CPos>("GatherAt");
				targetCell = Read<CPos>("TargetCell");
				assemblyUpdates = nodes.ContainsKey("AssemblyUpdates") ? Read<int>("AssemblyUpdates") : 0;
			}

			for (var i = 0; i < alarms.Length; i++)
			{
				var key = $"Alarm{i}";
				alarms[i] = null;
				if (!nodes.TryGetValue(key, out var node))
					continue;

				alarms[i] = new Alarm { Position = Read<WPos>(key) };
				alarms[i].Guards.AddRange(Members(node.ToDictionary()["Guards"]));
			}
		}
	}
}
