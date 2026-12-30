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
using OpenRA.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Effects;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Activities
{
	// The gathering loop: to the bush, gather (the worker's gather animation), to the main building, deliver, back.
	// Workers gather and deliver from any cell around the bush or building (its sides and corners), the nearest free one,
	// so several workers spread around it instead of queueing for one spot. A worker holds the bush while it gathers
	// (BerryBush.MaxGatherers, one at a time as in the original); finding it held, it goes to the nearest bush with
	// room within OtherBushCells, or waits beside it (Pw.exe 0x45b832, 0x45ba99).
	public class GatherBerries : Activity
	{
		const int MaxMoveAttempts = 3;

		// How far a worker looks for another bush when its own is held: the original searches 5 cells around it.
		const int OtherBushCells = 5;

		// Ticks between looks for room while waiting at a held bush.
		const int WaitTicks = 8 * PwTime.TicksPerOriginal;

		readonly BerryGatherer gatherer;
		readonly IMove move;
		readonly Mobile mobile;
		PwWorkerSpacing.BerryApproach approach;
		Actor bush;
		WPos lastBushPosition;
		int gatherTicks;
		int moveAttempts;
		int waitTicks;
		Actor reserved;
		int gatheringToken = Actor.InvalidConditionToken;
		int flightToken = Actor.InvalidConditionToken;
		BerryFlight berryFlight;
		ElfLightningBeam lightning;

		public bool Striding => approach?.Striding == true;
		public bool IsBerryFlightActive => berryFlight != null && !berryFlight.IsComplete;
		public bool IsLightningActive => lightning?.IsActive ?? false;
		public string BerryFlightSequence => berryFlight?.Sequence;
		public int BerryFlightFrame => berryFlight?.Frame ?? -1;
		public int BerryFlightFrameCount => berryFlight?.FrameCount ?? -1;

		public GatherBerries(Actor self, Actor bush)
		{
			gatherer = self.Trait<BerryGatherer>();
			move = self.Trait<IMove>();
			mobile = self.TraitOrDefault<Mobile>();
			if (!gatherer.Info.FliesBerries && self.Info.Name == "primitive-buildman" && self.TraitOrDefault<PwWorkerSpacing>() is { } worker)
				approach = new PwWorkerSpacing.BerryApproach(worker, self.Info.TraitInfo<PwGroundStrideInfo>());

			this.bush = bush;
			lastBushPosition = bush.CenterPosition;
		}

		public override bool Tick(Actor self)
		{
			if (IsCanceling)
				return true;

			if (berryFlight != null)
			{
				if (berryFlight.IsComplete)
				{
					berryFlight = null;
					StopBerryFlight(self);
					StopGathering(self);
					return false;
				}

				var facing = self.TraitOrDefault<IFacing>();
				if (facing != null)
					facing.Facing = (berryFlight.Position - self.CenterPosition).Yaw;

				return false;
			}

			// Loaded: take the berries home.
			if (gatherer.Carried > 0)
			{
				var dropOff = gatherer.NearestDropOff(self);
				if (dropOff == null)
					return true;

				if (!AtTarget(self, dropOff, true, out var finished))
					return finished;

				if (approach?.WaitForTransition() == true)
					return false;

				var berries = gatherer.Unload(self);
				self.Owner.PlayerActor.Trait<PlayerResources>().GiveCash(berries);
				self.Owner.PlayerActor.TraitOrDefault<PwMatchStatistics>()?.Harvest(berries);
				moveAttempts = 0;
				return false;
			}

			// The bush is gone: the nearest other one, or stop.
			if (bush == null || bush.IsDead || bush.Disposed || !bush.IsInWorld)
			{
				StopGathering(self);
				bush = gatherer.NearestBush(self, lastBushPosition);
				if (bush == null)
					return true;
			}

			// An empty bush stays empty. Stop if no other bush has berries in range.
			if (gatheringToken == Actor.InvalidConditionToken && bush.Trait<BerryBush>().IsEmpty)
			{
				Release(self);
				var other = gatherer.NearestBush(self, lastBushPosition);
				if (other == null)
					return true;

				bush = other;
				moveAttempts = 0;
			}

			lastBushPosition = bush.CenterPosition;
			if (gatheringToken == Actor.InvalidConditionToken)
			{
				if (!AtTarget(self, bush, false, out var finished))
					return finished;

				moveAttempts = 0;

				// Held by another worker: another bush with room nearby, or wait here.
				if (reserved != bush && !bush.Trait<BerryBush>().Reserve(self))
				{
					if (waitTicks-- > 0)
						return false;

					waitTicks = approach == null ? WaitTicks : WaitTicks / PwTime.TicksPerOriginal;
					var other = OtherBush(self);
					if (other != null)
						bush = other;

					return false;
				}

				reserved = bush;
				waitTicks = 0;
				if (approach?.WaitForTransition() == true)
					return false;

				gatherTicks = gatherer.Info.GatherTicks;
				if (!string.IsNullOrEmpty(gatherer.Info.GatheringCondition))
					gatheringToken = self.GrantCondition(gatherer.Info.GatheringCondition);

				var facing = self.TraitOrDefault<IFacing>();
				if (facing != null)
					facing.Facing = (bush.CenterPosition - self.CenterPosition).Yaw;

				if (gatherer.Info.FliesBerries)
				{
					lightning = new ElfLightningBeam(self.World, self, bush);
					self.World.AddFrameEndTask(w => w.Add(lightning));
				}
			}

			// The first active work frame is step 1. Load on entering step 48.
			var cue = gatherer.Info.WorkSoundStep;
			if (cue > 0 && gatherer.Info.GatherTicks - gatherTicks == PwTime.Ticks(cue - 1))
				PwVoiced.PlayLocal(self, "Work");

			if (--gatherTicks > (approach == null ? 0 : PwTime.TicksPerOriginal - 1))
				return false;

			var taken = bush.Trait<BerryBush>().Take(gatherer.TripAmount(self));
			Release(self);

			// The Wizard keeps casting and follows the berries until they reach the main building.
			if (gatherer.Info.FliesBerries)
			{
				StopLightning();
				var dropOff = gatherer.NearestDropOff(self);
				var info = gatherer.Info;
				if (dropOff != null && taken > 0)
				{
					berryFlight = new BerryFlight(self.World, bush.CenterPosition, dropOff, self.Owner, taken,
						info.FlightImage, info.FlightSequence, info.FlightPalette, info.FlightSpeed);
					if (!string.IsNullOrEmpty(info.FlightCondition))
						flightToken = self.GrantCondition(info.FlightCondition);

					var flight = berryFlight;
					self.World.AddFrameEndTask(w => w.Add(flight));
					return false;
				}

				StopGathering(self);
				return false;
			}

			StopGathering(self);
			gatherer.Load(self, taken);
			return false;
		}

		// The nearest bush with berries and room for this worker in the original's 11 x 11 cell block around it.
		Actor OtherBush(Actor self)
		{
			var center = self.World.Map.CenterOfCell(self.Location);
			var reach = WDist.FromCells(OtherBushCells).Length;
			var box = new WVec(reach, reach, 0);
			return self.World.ActorMap.ActorsInBox(center - box, center + box)
				.Where(a => a != bush && !a.IsDead && a.IsInWorld && a.TraitOrDefault<BerryBush>() is BerryBush b && !b.IsEmpty
					&& b.HasRoom(self))
				.OrderBy(a => (a.CenterPosition - self.CenterPosition).LengthSquared)
				.FirstOrDefault();
		}

		void Release(Actor self)
		{
			if (reserved != null && !reserved.Disposed)
				reserved.TraitOrDefault<BerryBush>()?.Release(self);

			reserved = null;
		}

		bool AtTarget(Actor self, Actor goal, bool loaded, out bool finished)
		{
			finished = false;
			if (approach != null)
			{
				var reached = approach.Advance(self, goal, loaded);
				if (reached.HasValue)
					return reached.Value;

				approach = null;
			}

			if (IsBeside(self, goal))
				return true;

			finished = MoveBeside(self, goal);
			return false;
		}

		// To the nearest free cell around the actor; when all are taken, as near to the nearest one as possible.
		bool MoveBeside(Actor self, Actor actor)
		{
			if (moveAttempts++ >= MaxMoveAttempts)
				return true;

			var cells = Around(actor)
				.Where(self.World.Map.Contains)
				.OrderBy(c => (self.World.Map.CenterOfCell(c) - self.CenterPosition).LengthSquared)
				.ToList();

			if (cells.Count == 0)
				return true;

			var free = cells.Where(c => mobile == null || mobile.CanEnterCell(c, self)).Select(c => (CPos?)c).FirstOrDefault();
			QueueChild(free.HasValue ? move.MoveTo(free.Value) : move.MoveTo(cells[0], 0, null, true));
			return false;
		}

		static bool IsBeside(Actor self, Actor actor)
		{
			return Around(actor).Contains(self.Location);
		}

		// The cells next to the actor's footprint, corners included.
		static IEnumerable<CPos> Around(Actor actor)
		{
			var building = actor.Info.TraitInfoOrDefault<BuildingInfo>();
			var footprint = building != null ? building.Tiles(actor.Location).ToHashSet() : [actor.Location];
			return footprint
				.SelectMany(c => CVec.Directions.Select(d => c + d))
				.Where(c => !footprint.Contains(c))
				.Distinct();
		}

		void StopGathering(Actor self)
		{
			Release(self);
			StopLightning();
			if (gatheringToken != Actor.InvalidConditionToken)
				gatheringToken = self.RevokeCondition(gatheringToken);
		}

		void StopLightning()
		{
			lightning?.Stop();
			lightning = null;
		}

		void StopBerryFlight(Actor self)
		{
			if (flightToken != Actor.InvalidConditionToken)
				flightToken = self.RevokeCondition(flightToken);
		}

		protected override void OnLastRun(Actor self)
		{
			StopBerryFlight(self);
			StopGathering(self);
		}
	}
}
