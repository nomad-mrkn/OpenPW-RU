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

using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	public class PwWorkerPlacementInit : CompositeActorInit, ISingleInstanceInit
	{
		[FieldLoader.Require]
		[Desc("Pixel within the starting cell, measured from the top left.")]
		public readonly int2 Pixel;

		[FieldLoader.Require]
		[Desc("Unmodified starting animation counter from OBC +0x64.")]
		public readonly int Counter;

		public PwWorkerPlacementInit() { }

		public PwWorkerPlacementInit(int2 pixel, int counter)
		{
			Pixel = pixel;
			Counter = counter;
		}
	}

	[Desc("Preserve the starting pixel of a placed or trained worker without moving it to the cell center.")]
	public class PwWorkerPlacementInfo : TraitInfo, Requires<MobileInfo>
	{
		public override object Create(ActorInitializer init) => new PwWorkerPlacement(init.GetOrDefault<PwWorkerPlacementInit>());
	}

	public class PwWorkerPlacement : INotifyCreated, IOverrideAutoTarget
	{
		readonly PwWorkerPlacementInit placement;
		int firstScan;

		public int? InitialCounter => placement?.Counter;

		public PwWorkerPlacement(PwWorkerPlacementInit placement)
		{
			this.placement = placement;
		}

		bool IOverrideAutoTarget.TryGetAutoTargetOverride(Actor self, out Target target)
		{
			target = Target.Invalid;
			return self.World.WorldTick < firstScan && self.IsIdle && self.GetDamageState() == DamageState.Undamaged;
		}

		void INotifyCreated.Created(Actor self)
		{
			if (placement == null)
				return;

			// Placed workers acquire on the original tick after their first stand wrap.
			// Out-of-range counters wrap on the first tick, before the normal scan.
			if (self.World.WorldTick == 0 && self.World.WorldActor.Info.HasTraitInfo<PwBriefingInfo>()
				&& self.Info.TraitInfoOrDefault<PwGroundStrideInfo>() is { } gait && placement.Counter < gait.IdleFrames)
				firstScan = PwTime.Ticks(gait.IdleFrames - placement.Counter + 1);

			var pixel = placement.Pixel;
			if (pixel.X is < 0 or >= 32 || pixel.Y is < 0 or >= 32)
				throw new YamlException($"Worker pixel {pixel} lies outside its starting cell.");

			// CenterPositionInit would queue a move to the cell center. Keep Mobile's cell and subcell.
			var center = self.World.Map.CenterOfCell(self.Location);
			var offset = new WVec((pixel.X - 16) * 32, (pixel.Y - 16) * 32, 0);
			self.Trait<Mobile>().SetCenterPosition(self, center + offset);
		}
	}
}
