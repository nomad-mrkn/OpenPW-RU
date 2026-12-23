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

using System;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Leave occupied exits alone while another exit is open.")]
	public class PwProductionInfo : ProductionInfo
	{
		[Desc("Preferred direct worker spawn measured in cells from the producer's top left. A rally point overrides this.")]
		public readonly CVec? WorkerExit;

		public override object Create(ActorInitializer init) => new PwProduction(init, this);
	}

	public class PwProduction(ActorInitializer init, PwProductionInfo info) : Production(init, info)
	{
		bool UseWorkerExit(Actor self, ActorInfo producee) =>
			info.WorkerExit.HasValue && producee.HasTraitInfo<PwWorkerSpacingInfo>() &&
			self.TraitOrDefault<RallyPoint>()?.Path.Count is not > 0;

		public override void DoProduction(Actor self, ActorInfo producee, ExitInfo exitinfo, string productionType, TypeDictionary inits)
		{
			if (exitinfo == null || !UseWorkerExit(self, producee) || exitinfo.ExitCell != info.WorkerExit.Value)
			{
				base.DoProduction(self, producee, exitinfo, productionType, inits);
				return;
			}

			// Supplying CenterPositionInit or RallyPointInit queues LeaveProductionActivity
			// even for an idle worker. Begin at the exit pixel on a real free subcell.
			var exit = self.Location + exitinfo.ExitCell;
			// Pw.exe 0x461560 and 0x4615a8 draw one of eight facings, then a
			// six-bit idle counter. Keep these draws out of combat's shared stream.
			var seed = self.World.LobbyInfo.GlobalSettings.RandomSeed ^ (int)self.ActorID ^ self.World.WorldTick;
			var random = new MersenneTwister(seed);
			var td = new TypeDictionary(inits)
			{
				new LocationInit(exit),
				new SubCellInit(self.World.ActorMap.FreeSubCell(exit)),
				new FacingInit(new WAngle(-128 * random.Next(8))),
				new PwWorkerPlacementInit(int2.Zero, random.Next(64))
			};

			self.World.AddFrameEndTask(w =>
			{
				var unit = w.CreateActor(producee.Name, td);
				unit.Trait<Mobile>().UpdateMovement();
				unit.Trait<PwWorkerSpacing>().AtExit(unit);

				if (!self.IsDead)
					foreach (var listener in self.TraitsImplementing<INotifyProduction>())
						listener.UnitProduced(self, unit, exit);

				foreach (var listener in w.ActorsWithTrait<INotifyOtherProduction>())
					listener.Trait.UnitProducedByOther(listener.Actor, self, unit, productionType, td);
			});
		}

		protected override Exit SelectExit(Actor self, ActorInfo producee, string productionType, Func<Exit, bool> canUse)
		{
			var mobile = producee.TraitInfoOrDefault<MobileInfo>();
			if (mobile == null)
				return base.SelectExit(self, producee, productionType, canUse);

			if (UseWorkerExit(self, producee))
			{
				var offset = info.WorkerExit.Value;
				var target = self.Location + offset;
				var preferred = self.Exits(productionType).FirstOrDefault(e => e.Info.ExitCell == offset);
				if (preferred != null && self.World.ActorMap.HasFreeSubCell(target) &&
					mobile.CanEnterCell(self.World, self, target, ignoreActor: self))
					return preferred;
			}

			// The engine predicate nudges blockers even on rejected exits. Probe
			// passability first, retaining the engine's priority, shuffle and rally order.
			List<CPos> blocked = null;
			bool Check(Exit exit)
			{
				var cell = self.Location + exit.Info.ExitCell;
				if (mobile.CanEnterCell(self.World, self, cell, ignoreActor: self))
					return canUse(exit);

				(blocked ??= []).Add(cell);
				return false;
			}

			var selected = base.SelectExit(self, producee, productionType, Check);
			if (selected == null && blocked != null)
				self.NotifyBlocker(blocked);

			return selected;
		}
	}

	public partial class PwWorkerSpacing
	{
		// A second idle worker at the same exit starts a separation group.
		// The ordinary idle frame check controls the first step, not the queue.
		internal void AtExit(Actor self)
		{
			foreach (var other in self.World.ActorMap.GetActorsAt(self.Location))
			{
				if (other == self || other.Owner != self.Owner || !other.IsIdle || other.CenterPosition != self.CenterPosition ||
					other.TraitOrDefault<PwWorkerSpacing>() is not { } peer || !peer.CanSettle(other))
					continue;

				groupTick = peer.groupTick = self.World.WorldTick;
				groupId = peer.groupId = (int)self.ActorID;
				state = peer.state = 1;
			}
		}
	}
}
