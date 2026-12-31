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
using System.IO;
using System.Linq;
using System.Numerics;
using OpenRA.Effects;
using OpenRA.GameRules;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Widgets;
using OpenRA.Scripting;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Scripting
{
	[ScriptGlobal("PwCampaign")]
	public class PwCampaignGlobal : ScriptGlobal
	{
		readonly Dictionary<Player, List<object>> revealSightKeys = new();
		readonly HashSet<Actor> hidden = new();
		readonly Dictionary<Actor, bool> pendingHides = new();

		public PwCampaignGlobal(ScriptContext context)
			: base(context) { }

		[Desc("The campaign map's folder name.")]
		public string MissionId => Path.GetFileName(Context.World.Map.Package?.Name.TrimEnd('/', '\\'));

		[Desc("Hide or return a living team member for a scripted scene. Only restore actors removed by this script.")]
		public void SetHidden(Actor actor, bool hide)
		{
			if (actor.IsDead || (!actor.IsInWorld && !hidden.Contains(actor)))
				return;

			// Later triggers see the requested state immediately. Commit only the final
			// request at frame end, after any boarding or death earlier in the frame.
			if (!pendingHides.ContainsKey(actor))
				Context.World.AddFrameEndTask(w => ApplyVisibility(w, actor));

			pendingHides[actor] = hide;
		}

		void ApplyVisibility(World world, Actor actor)
		{
			pendingHides.Remove(actor, out var hide);
			if (actor.IsDead || actor.WillDispose || actor.TraitOrDefault<Passenger>()?.Transport != null)
			{
				hidden.Remove(actor);
				return;
			}

			if (hide)
			{
				if (actor.IsInWorld && hidden.Add(actor))
					world.Remove(actor);
			}
			else if (hidden.Remove(actor) && !actor.IsInWorld)
				world.Add(actor);
		}

		[Desc("Whether a team member is on the map, optionally including actors staged for a scene.")]
		public bool TeamMemberPresent(Actor actor, bool includeHidden)
		{
			if (pendingHides.TryGetValue(actor, out var hide))
				return includeHidden || !hide;

			return actor.IsInWorld || (includeHidden && hidden.Contains(actor));
		}

		[Desc("Whether a player still has a living required actor hidden by a scene.")]
		public bool HasHiddenRequiredUnits(Player player) =>
			hidden.Any(a => a.Owner == player && !a.IsDead && a.Info.HasTraitInfo<MustBeDestroyedInfo>());

		[Desc("Whether a projectile is still in flight, including shots from actors that have died.")]
		public bool HasProjectiles() => Context.World.Effects.Any(effect => effect is IProjectile);

		[Desc("Center a scripted shot in the visible play area above the interface bar.")]
		public void CenterView(WPos point)
		{
			var viewport = Context.WorldRenderer.Viewport;
			viewport.Center(point);
			if (Ui.Root.GetOrNull<InterfaceBarWidget>("INTERFACE_BAR") is { } bar)
				viewport.Scroll(new Vector2(0, bar.RaisedBounds.Height * Game.Settings.Graphics.UIScale / 2f), false);
		}

		[Desc("Show a transmission for the given world ticks after briefing. Zero uses the standard chat timeout.")]
		public void DisplayTransmission(string text, string speaker, int duration = 0)
		{
			if (string.IsNullOrEmpty(text))
				return;

			var world = Context.World;
			var briefing = world.WorldActor.TraitOrDefault<PwBriefing>();
			if (briefing is { Closed: false } && PwBriefingLogic.WillShow(world))
				briefing.QueueTransmission(speaker, text, duration);
			else
				PwBriefingLogic.DisplayTransmission(world, speaker, text, duration);
		}

		[Desc("Reveal the area around an actor to one player. A positive duration is in world ticks; zero keeps the",
			"reveal until EndRevealSight.")]
		public void RevealSight(Player player, Actor source, int duration)
		{
			var map = Context.World.Map;
			var sight = source.Info.TraitInfo<RevealsShroudInfo>();
			var cells = Shroud.ProjectedCellsInRange(map, source.Location, sight.Range, sight.MaxHeightDelta).ToArray();
			var key = new object();
			player.Shroud.AddSource(key, Shroud.SourceType.Visibility, cells);
			if (duration > 0)
			{
				Context.World.AddFrameEndTask(w => w.Add(new DelayedAction(duration, () => player.Shroud.RemoveSource(key))));
				return;
			}

			if (!revealSightKeys.TryGetValue(player, out var keys))
				revealSightKeys[player] = keys = [];
			keys.Add(key);
		}

		[Desc("Remove the scripted reveals without a duration.")]
		public void EndRevealSight(Player player)
		{
			if (player == null || !revealSightKeys.TryGetValue(player, out var keys))
				return;

			foreach (var key in keys)
				player.Shroud.RemoveSource(key);
			keys.Clear();
		}

		[Desc("Return the starting berries selected for the human player, or the scenario's starting amount.")]
		public int StartingBerries(int scenarioAmount)
		{
			var world = Context.World;
			var defaultCash = world.Map.Rules.Actors[SystemActors.Player].TraitInfo<PlayerResourcesInfo>().DefaultCash;
			var selected = world.LobbyInfo.GlobalSettings.OptionOrDefault("startingcash", defaultCash.ToStringInvariant());
			return int.TryParse(selected, out var cash) && cash != defaultCash ? cash : scenarioAmount;
		}

		[Desc("Arm the winner's objective before the victory cue so earlier replay orders can resolve.")]
		public void ArmOutro(Player player, int objective) =>
			player.PlayerActor.Trait<PwCampaignOutro>().Arm(player, objective);

		[Desc("Play the ending narration and use its recorded completion order to finish this objective.")]
		public void BeginOutro(Player player, int objective) =>
			player.PlayerActor.Trait<PwCampaignOutro>().Begin(player, objective);

		[Desc("Submit the local winner's pending outro completion as a recorded order.")]
		public void OutroFinished(Player player) =>
			player.PlayerActor.Trait<PwCampaignOutro>().Notify(player);

		[Desc("Record this campaign mission as won (PwCampaignProgress), which opens the next one in the campaign menu.",
			"Not in a replay.")]
		public void Won()
		{
			var world = Context.World;
			world.WorldActor.TraitOrDefault<PwRaceMusic>()?.EndBattle();
			if (world.IsReplay || world.Map.Package == null)
				return;

			PwCampaignProgress.MarkWon(MissionId);
		}
	}
}
