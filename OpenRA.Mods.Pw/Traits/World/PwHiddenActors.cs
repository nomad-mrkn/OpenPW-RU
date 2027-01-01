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
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.World)]
	[Desc("Tracks living actors removed from the map by campaign scenes.")]
	public sealed class PwHiddenActorsInfo : TraitInfo<PwHiddenActors> { }

	public sealed class PwHiddenActors
	{
		readonly HashSet<Actor> hidden = [];
		readonly Dictionary<Actor, bool> pendingHides = [];

		// An invalid target may also be a passenger, a captured actor or a corpse.
		// Target equality checks the generation recorded when the shot was prepared.
		internal static bool IsHidden(in Target target) =>
			target.Actor is { IsInWorld: false, IsDead: false, WillDispose: false } actor &&
			target == Target.FromActor(actor) && actor.World.WorldActor.Trait<PwHiddenActors>().hidden.Contains(actor) &&
			actor.TraitOrDefault<Passenger>()?.Transport == null;

		internal void SetHidden(Actor actor, bool hide)
		{
			if (actor.IsDead || (!actor.IsInWorld && !hidden.Contains(actor)))
				return;

			// Later triggers see the requested state immediately. Commit only the final
			// request at frame end, after any boarding or death earlier in the frame.
			if (!pendingHides.ContainsKey(actor))
				actor.World.AddFrameEndTask(w => ApplyVisibility(w, actor));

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
			{
				world.Add(actor);
				actor.TraitOrDefault<PwContactPush>()?.OnReturn(actor);
			}
		}

		internal bool TeamMemberPresent(Actor actor, bool includeHidden)
		{
			if (actor.IsDead || actor.WillDispose)
				return false;

			if (pendingHides.TryGetValue(actor, out var hide))
				return includeHidden || !hide;

			return actor.IsInWorld || (includeHidden && hidden.Contains(actor));
		}

		internal bool HasHiddenRequiredUnits(Player player)
		{
			hidden.RemoveWhere(a => a.IsDead || a.WillDispose);
			return hidden.Any(a => a.Owner == player && a.Info.HasTraitInfo<MustBeDestroyedInfo>());
		}

		internal bool HasPendingStrike(Player player) => hidden.Any(a => a.Owner == player &&
			!a.IsDead && !a.WillDispose && a.TraitOrDefault<PwStandToStrike>()?.StrikePending == true);
	}
}
