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
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits.Render
{
	[Desc("Draws the original damage animation at each completed building's damage anchors.")]
	public class PwBuildingDamageInfo : TraitInfo, Requires<BuildingInfo>, Requires<HealthInfo>, Requires<RenderSpritesInfo>, Requires<UnderConstructionInfo>
	{
		[FieldLoader.Require]
		[Desc("Footprint-relative pixel X, Y and damage family, keyed by the original anchor ordinal.")]
		public readonly FrozenDictionary<int, WVec> Anchors = FrozenDictionary<int, WVec>.Empty;

		[Desc("Use the original darkening blitter (mode 6). The default is mode 4.")]
		public readonly bool Darken;

		public override object Create(ActorInitializer init) { return new PwBuildingDamage(this); }
	}

	public class PwBuildingDamage : INotifyCreated, ITick, IRender
	{
		readonly bool darken;
		readonly WVec[] anchors;
		PwBuildingDamageFrames frames;
		Health health;
		UnderConstruction construction;
		int phaseTicks;

		public PwBuildingDamage(PwBuildingDamageInfo info)
		{
			darken = info.Darken;
			anchors = info.Anchors.OrderBy(a => a.Key).Select(a => a.Value).ToArray();
		}

		void INotifyCreated.Created(Actor self)
		{
			health = self.Trait<Health>();
			construction = self.Trait<UnderConstruction>();
			frames = self.World.WorldActor.Trait<PwBuildingDamageFrames>();
		}

		void ITick.Tick(Actor self)
		{
			phaseTicks = (phaseTicks + 1) % PwTime.Ticks(PwBuildingDamageFrames.Phases);
		}

		IEnumerable<IRenderable> IRender.Render(Actor self, WorldRenderer wr)
		{
			var band = DamageBand(health);
			if (band == 0 || !construction.IsComplete || !frames.Available)
				yield break;

			var map = self.World.Map;
			var tile = map.Rules.TerrainInfo.TileSize;
			var origin = map.CenterOfCell(self.Location) - new WVec(512, 512, 0);
			var phase = phaseTicks / PwTime.TicksPerOriginal;
			foreach (var anchor in anchors)
			{
				var pos = origin + new WVec(1024 * anchor.X / tile.Width, 1024 * anchor.Y / tile.Height, 0);
				var z = RenderUtils.ZOffsetFromCenter(self, pos, 1);
				var frame = frames.GetFrame(anchor.Z, band, phase);
				yield return new PwDamageRenderable(frames.Blitter, frame, pos, z, darken);
			}
		}

		// The body provides the building's screen bounds.
		IEnumerable<Rectangle> IRender.ScreenBounds(Actor self, WorldRenderer wr) { yield break; }

		internal static int DamageBand(IHealth health)
		{
			if (health.IsDead)
				return 0;

			// Stock subtracts the integer quarter repeatedly, keeping equality in the milder band.
			var quarter = health.MaxHP / 4;
			return health.HP >= health.MaxHP - quarter ? 0 :
				health.HP >= health.MaxHP - 2 * quarter ? 1 :
				health.HP >= health.MaxHP - 3 * quarter ? 2 : 3;
		}
	}
}
