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

using System.Collections.Immutable;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.World)]
	[Desc("Line up starting workers along the south edge of their base where terrain permits.")]
	public class PwStartingFormationInfo : TraitInfo, NotBefore<SpawnStartingUnitsInfo>
	{
		[ActorReference(typeof(BuildingInfo))]
		[FieldLoader.Require]
		public readonly string BaseActor = null;

		[ActorReference(typeof(MobileInfo))]
		[FieldLoader.Require]
		public readonly string Worker = null;

		[Desc("Starting worker centers in original pixels from the top-left corner of the base.")]
		public readonly ImmutableArray<int2> WorkerOffsets = [];

		[Desc("Idle counters at tick zero for workers placed at their settled offsets.")]
		public readonly ImmutableArray<int> WorkerCounters = [];

		public override object Create(ActorInitializer init) => new PwStartingFormation(this);
	}

	public class PwStartingFormation(PwStartingFormationInfo info) : IWorldLoaded
	{
		void IWorldLoaded.WorldLoaded(World world, WorldRenderer wr)
		{
			// Missions remove the skirmish spawner and supply their own placement data.
			if (world.WorldActor.TraitOrDefault<SpawnStartingUnits>() == null)
				return;

			// A custom skirmish can place additional workers in its map data.
			var placed = world.WorldActor.TraitOrDefault<SpawnMapActors>()?.Actors;
			var starting = world.Actors.Where(a => (a.Info.Name == info.BaseActor || a.Info.Name == info.Worker)
				&& placed?.ContainsValue(a) != true).ToLookup(a => a.Owner);
			foreach (var player in world.Players.Where(p => p.Playable))
			{
				var home = starting[player].FirstOrDefault(a => a.Info.Name == info.BaseActor && a.Location == player.HomeLocation);
				if (home == null)
					continue;

				var size = home.Info.TraitInfo<BuildingInfo>().Dimensions;
				var workers = starting[player].Where(a => a.Info.Name == info.Worker).OrderBy(a => a.ActorID);
				var x = size.X;
				var index = 0;
				var origin = world.Map.CenterOfCell(home.Location) - new WVec(512, 512, 0);
				foreach (var worker in workers)
				{
					var mobile = worker.Trait<Mobile>();
					if (index < info.WorkerOffsets.Length)
					{
						var offset = info.WorkerOffsets[index++];
						var position = origin + new WVec(offset.X * 32, offset.Y * 32, 0);
						var cell = world.Map.CellContaining(position);
						if (world.Map.Contains(cell) && mobile.CanExistInCell(cell) && mobile.CanStayInCell(cell)
							&& !world.ActorMap.GetActorsAt(cell).Any(a => a.Owner != player || a.Info.Name != info.Worker))
						{
							var sub = mobile.GetAvailableSubCell(cell, ignoreActor: worker);
							if (sub != SubCell.Invalid)
							{
								mobile.SetPosition(worker, cell, sub);
								if (index <= info.WorkerCounters.Length)
									worker.Trait<PwWorkerSpacing>().StartIdle(info.WorkerCounters[index - 1]);

								mobile.SetCenterPosition(worker, position - new WVec(0, 0, world.Map.DistanceAboveTerrain(position).Length));
								continue;
							}
						}
					}

					// Keep the engine's reachable spawn if the south edge runs out of clear cells.
					while (x > 0)
					{
						var cell = home.Location + new CVec(--x, size.Y);
						if (!world.Map.Contains(cell) || !mobile.CanStayInCell(cell) || !mobile.CanEnterCell(cell)
							|| world.ActorMap.GetActorsAt(cell).Any(a => a != worker))
							continue;

						mobile.SetPosition(worker, cell, SubCell.First);
						break;
					}
				}
			}
		}
	}
}
