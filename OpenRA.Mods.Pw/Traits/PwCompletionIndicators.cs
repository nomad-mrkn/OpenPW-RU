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
	[Desc("The local player's completion cues: a pulse on the minimap where construction, research or training finished",
		"(ExposureRadarWidget draws it), with timed notices for construction and research. The original marks these events",
		"(Pw.exe 0x40dd20: type 1 research, 2 a trained unit) and names the upgrade in a message.")]
	public sealed class PwCompletionIndicatorsInfo : TraitInfo<PwCompletionIndicators> { }

	public sealed class PwCompletionIndicators : ITick
	{
		[FluentReference("name")]
		const string ConstructionNotice = "notification-construction-completed";

		[FluentReference("name")]
		const string ResearchNotice = "notification-research-completed";

		// Construction completed at reference tick 471, with notice and pulse clearing at 543 and 552.
		// Research uses the construction lifetimes as playable defaults.
		const int PulseLifetime = 81 * PwTime.TicksPerOriginal;
		const int NoticeLifetime = 72 * PwTime.TicksPerOriginal;
		const int TrainingPulseLifetime = 24 * PwTime.TicksPerOriginal;
		const int PulseFrames = 8;

		internal enum Kind { Construction, Research, Training }

		internal readonly record struct Cue(WPos Position, int StartTick, Kind Type, ActorInfo Completed)
		{
			internal int Lifetime => Type == Kind.Training ? TrainingPulseLifetime : PulseLifetime;

			internal Color PulseColor => Type switch
			{
				Kind.Construction => Color.FromArgb(98, 232, 138),
				Kind.Research => Color.FromArgb(92, 176, 255),
				_ => Color.FromArgb(255, 215, 0),
			};

			internal float PulseRadiusAt(int age) => age < Lifetime
				? RadiusAt(age) * (Type == Kind.Training ? 0.5f : 1f)
				: 0f;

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
			if (type == Kind.Training)
				owner.PlayerActor.TraitOrDefault<PwMatchStatistics>()?.Trained(completed);

			if (!CanShow(world.LocalPlayer, owner))
				return;

			owner.PlayerActor.TraitOrDefault<PwCompletionIndicators>()?.cues.Add(new Cue(source.CenterPosition, world.WorldTick, type, completed));
		}

		internal static int RadiusAt(int age) =>
			age >= 0 && age < PulseLifetime ? 12 - age / PwTime.TicksPerOriginal % PulseFrames : 0;

		internal static bool NoticeVisibleAt(int age) => age >= 0 && age < NoticeLifetime;

		void ITick.Tick(Actor self) => cues.RemoveAll(c => self.World.WorldTick - c.StartTick >= c.Lifetime);
	}
}
