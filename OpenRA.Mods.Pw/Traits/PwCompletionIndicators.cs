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
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.Player)]
	[Desc("Shows local construction and research completion cues.")]
	public sealed class PwCompletionIndicatorsInfo : TraitInfo<PwCompletionIndicators> { }

	public sealed class PwCompletionIndicators : ITick
	{
		[FluentReference("name")]
		const string ConstructionNotice = "notification-construction-completed";

		[FluentReference("name")]
		const string ResearchNotice = "notification-research-completed";

		// Construction cleared at reference tick 552 (pulse) and 543 (notice), after completion at 471.
		// The research endpoints were beyond the capture; reuse construction lifetimes as playable defaults.
		const int PulseLifetime = 81 * PwTime.TicksPerOriginal;
		const int NoticeLifetime = 72 * PwTime.TicksPerOriginal;
		const int PulseFrames = 8;

		internal enum Kind { Construction, Research }

		internal readonly record struct Cue(WPos Position, int StartTick, Kind Type, ActorInfo Completed)
		{
			internal Color PulseColor => Type == Kind.Construction ? Color.FromArgb(98, 232, 138) : Color.FromArgb(92, 176, 255);

			internal string NoticeText()
			{
				var tooltip = Completed.TraitInfos<TooltipInfo>().FirstOrDefault();
				var name = tooltip != null ? FluentProvider.GetMessage(tooltip.Name) : Completed.Name;
				return FluentProvider.GetMessage(Type == Kind.Construction ? ConstructionNotice : ResearchNotice, "name", name);
			}
		}

		readonly List<Cue> cues = [];
		internal IReadOnlyList<Cue> Cues => cues;

		internal static bool CanShow(Player local, Player recipient) => local != null && local == recipient && !local.Spectating;

		internal static void NotifyCompleted(Actor source, ActorInfo completed, Kind type)
		{
			var world = source.World;
			var owner = source.Owner;
			if (!CanShow(world.LocalPlayer, owner))
				return;

			owner.PlayerActor.TraitOrDefault<PwCompletionIndicators>()?.cues.Add(new Cue(source.CenterPosition, world.WorldTick, type, completed));
		}

		internal static int RadiusAt(int age) =>
			age >= 0 && age < PulseLifetime ? 12 - (age / PwTime.TicksPerOriginal % PulseFrames) : 0;

		internal static bool NoticeVisibleAt(int age) => age >= 0 && age < NoticeLifetime;

		void ITick.Tick(Actor self) => cues.RemoveAll(c => self.World.WorldTick - c.StartTick >= PulseLifetime);
	}
}
