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
using OpenRA.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Effects;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Activities
{
	// The worker walks up to an unfinished building and goes inside it (leaves the world), unless configured to work
	// from range. Used for a just-placed site and to resume an abandoned one. Ported from OpenSYW.
	public class ConstructBuilding : Activity
	{
		const int MaxMoveAttempts = 3;

		Actor site;
		readonly Target destination;
		readonly UnderConstructionInfo placement;
		Approach walk;
		int castTicks;
		Func<World, Actor> place;
		readonly Builder builder;
		int moveAttempts;
		int workToken = Actor.InvalidConditionToken;
		ElfLightningBeam lightning;

		public Actor Site => site;
		public bool IsLightningActive => lightning?.IsActive ?? false;

		public ConstructBuilding(Actor site, Builder builder)
		{
			this.site = site;
			this.builder = builder;
		}

		public ConstructBuilding(Builder builder, Target destination, UnderConstructionInfo placement, Func<World, Actor> place)
		{
			this.builder = builder;
			this.destination = destination;
			this.placement = placement;
			this.place = place;
		}

		public bool Approaching => place != null && !IsCanceling;
		public bool Striding => Approaching && moveAttempts == 0 && walk?.Striding == true && castTicks == 0;

		public override bool Tick(Actor self)
		{
			if (Approaching)
			{
				if (!Reached(self))
				{
					if (placement.ApproachPixel.HasValue && moveAttempts == 0)
					{
						walk ??= new Approach(self, destination.CenterPosition);
						if (walk.Advance())
						{
							if (!Reached(self))
								return false;

							self.Trait<Mobile>().FinishedMoving(self);
						}
					}

					if (!Reached(self))
					{
						if (moveAttempts++ >= MaxMoveAttempts)
							return true;

						QueueChild(self.Trait<IMove>().MoveWithinRange(destination, placement.EnterRange));
						return false;
					}
				}

				if (castTicks < placement.PlacementDelay)
				{
					if (castTicks++ == 0)
						StartCasting(self, destination.CenterPosition);

					return false;
				}

				// Validate occupancy and funds at the same frame boundary as creation.
				self.World.AddFrameEndTask(w =>
				{
					if (!IsCanceling && Reached(self))
					{
						site = place(w);
						if (site != null && builder.Info.WorksFromRange)
						{
							lightning = new ElfLightningBeam(w, self, site, construction: true);
							w.Add(lightning);
						}
					}

					place = null;
				});
				return false;
			}

			if (IsCanceling || site == null || site.IsDead || site.Disposed || !site.IsInWorld)
			{
				StopWorking(self);
				return true;
			}

			var underConstruction = site.TraitOrDefault<UnderConstruction>();
			if (underConstruction == null || underConstruction.IsComplete)
			{
				StopWorking(self);
				return true;
			}

			if (underConstruction.HasBuilder)
			{
				if (underConstruction.Builder != self || !builder.Info.WorksFromRange)
					return true;

				if (underConstruction.Info.ApproachBeforePlacement)
					underConstruction.Advance(site);

				return underConstruction.IsComplete;
			}

			var target = Target.FromActor(site);
			var range = underConstruction.Info.EnterRange;
			if (placement == null && !target.IsInRange(self.CenterPosition, range))
			{
				if (moveAttempts++ >= MaxMoveAttempts)
					return true;

				QueueChild(self.Trait<IMove>().MoveWithinRange(target, range));
				return false;
			}

			if (!underConstruction.TryAssignBuilder(self, !builder.Info.WorksFromRange))
				return true;

			if (!builder.Info.WorksFromRange)
			{
				self.World.AddFrameEndTask(w => w.Remove(self));
				return true;
			}

			StartCasting(self, site.CenterPosition);
			if (!string.IsNullOrEmpty(builder.Info.ConstructionSound) && !self.World.FogObscures(self))
				Game.Sound.Play(SoundType.World, builder.Info.ConstructionSound, self.CenterPosition);

			if (lightning == null)
			{
				var beam = lightning = new ElfLightningBeam(self.World, self, site, construction: true);
				self.World.AddFrameEndTask(w => w.Add(beam));
			}

			return false;
		}

		bool Reached(Actor self) => placement.ApproachPixel.HasValue && moveAttempts == 0
			? PwWorkerSpacing.Distance(self.CenterPosition, destination.CenterPosition) * 32 < placement.EnterRange.Length
			: destination.IsInRange(self.CenterPosition, placement.EnterRange);

		void StartCasting(Actor self, WPos target)
		{
			if (workToken == Actor.InvalidConditionToken && !string.IsNullOrEmpty(builder.Info.WorkCondition))
				workToken = self.GrantCondition(builder.Info.WorkCondition);

			var facing = self.TraitOrDefault<IFacing>();
			if (facing != null)
				facing.Facing = (target - self.CenterPosition).Yaw;
		}

		void StopWorking(Actor self)
		{
			if (workToken != Actor.InvalidConditionToken)
				workToken = self.RevokeCondition(workToken);

			lightning?.Stop();
			lightning = null;
		}

		// Workers steer toward a pixel within the future site. Re-evaluate the
		// heading at cell boundaries, as in a ground order. Let native movement
		// replan on unknown terrain, a blocked step or a speed change.
		sealed class Approach(Actor worker, WPos destination)
		{
			const int Pixel = 32;
			readonly Mobile mobile = worker.Trait<Mobile>();
			int2 direction;
			WPos waypoint;
			int step;
			int delay;
			int remaining = PwWorkerSpacing.Distance(worker.CenterPosition, destination) + 64;

			public bool Striding => step > 0 && !mobile.IsTraitPaused;

			bool Ground(CPos c) => worker.World.Map.Contains(c) && worker.Owner.Shroud.IsExplored(c) &&
				mobile.CanExistInCell(c) && mobile.CanStayInCell(c) && mobile.Locomotor.MovementSpeedForCell(c) == 100;

			bool Building(CPos c)
			{
				foreach (var a in worker.World.ActorMap.GetActorsAt(c))
					if (a.OccupiesSpace is Building && a.CanBeViewedByPlayer(worker.Owner))
						return true;

				return false;
			}

			bool Route()
			{
				var goal = worker.World.Map.CellContaining(destination);
				if (!Ground(worker.Location) || !Ground(goal))
					return false;

				var corner = PwWorkerWaypoint.Find(worker.Location, goal, Ground, Building);
				waypoint = corner.HasValue ? worker.World.Map.CenterOfCell(corner.Value) : destination;
				direction = PwWorkerSpacing.Direction(worker.CenterPosition, waypoint);
				return direction != int2.Zero;
			}

			public bool Advance()
			{
				if (mobile.IsTraitPaused || delay-- > 0)
					return true;

				delay = PwTime.TicksPerOriginal - 1;

				if (mobile.FromCell != mobile.ToCell || mobile.IsTraitDisabled || mobile.IsImmovable ||
					worker.Location.Layer != 0 || worker.CenterPosition.Z != 0 || --remaining <= 0)
					return false;

				foreach (var modifier in worker.TraitsImplementing<ISpeedModifier>())
					if (modifier is not PwDiagonalSpeed && modifier.GetSpeedModifier() != 100)
						return false;

				if (direction == int2.Zero)
					return Route();

				var pos = worker.CenterPosition;
				// Round accumulated cardinal travel to whole pixels. This preserves
				// the Wizard's alternating 5/4 step and the other workers' 5/3 gait.
				var speed = mobile.Info.Speed * PwTime.TicksPerOriginal;
				var axis = ((step + 1) * speed + Pixel / 2) / Pixel - (step * speed + Pixel / 2) / Pixel;
				WVec Delta(int2 d)
				{
					var distance = (d.X == 0 || d.Y == 0 ? axis : 3) * Pixel;
					return new WVec(d.X * distance, d.Y * distance, 0);
				}

				var next = pos + Delta(direction);
				if (PwWorkerSpacing.Distance(pos, waypoint) < PwWorkerSpacing.Distance(next, waypoint))
					return waypoint != destination && Route();

				var map = worker.World.Map;
				if (map.CellContaining(next) != worker.Location)
				{
					direction = PwWorkerSpacing.Direction(pos, waypoint);
					next = pos + Delta(direction);
				}

				var cell = map.CellContaining(next);
				if (cell != worker.Location)
				{
					if (!Ground(cell))
						return false;

					var sub = mobile.GetAvailableSubCell(cell, mobile.ToSubCell);
					if (sub == SubCell.Invalid)
						return false;

					mobile.SetLocation(cell, sub, cell, sub);
				}

				step++;
				mobile.Facing = (next - pos).Yaw;
				mobile.SetCenterPosition(worker, next);
				return true;
			}
		}

		protected override void OnLastRun(Actor self)
		{
			StopWorking(self);
			if (site != null && !site.Disposed)
				site.TraitOrDefault<UnderConstruction>()?.UnassignBuilder(self);
		}
	}
}
