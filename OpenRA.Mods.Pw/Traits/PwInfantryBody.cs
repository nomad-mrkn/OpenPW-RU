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

using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Mods.Pw.Activities;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[Desc("Play the CHR stand, stride and attack steps on the original animation clock.")]
	public class PwInfantryBodyInfo : WithInfantryBodyInfo
	{
		public override object Create(ActorInitializer init) => new PwInfantryBody(init, this);
	}

	public class PwInfantryBody(ActorInitializer init, PwInfantryBodyInfo info) : WithInfantryBody(init, info)
	{
		readonly IMove move = init.Self.Trait<IMove>();
		readonly int born = init.World.WorldTick;
		IPwStride stride;
		IFacing facing;
		MersenneTwister turns;
		Actor opponent;
		int lastContact;
		int attackStart;
		int phase;
		string playing;

		protected override void Created(Actor self)
		{
			base.Created(self);
			stride = self.TraitOrDefault<IPwStride>();
			phase = self.TraitOrDefault<PwWorkerPlacement>()?.InitialCounter ?? 0;
			facing = self.TraitOrDefault<IFacing>();
			// Idle turns must agree between clients without consuming combat rolls.
			turns = new MersenneTwister(self.World.LobbyInfo.GlobalSettings.RandomSeed ^ (int)self.ActorID);
		}

		protected override bool AllowIdleAnimation(Actor self) => false;
		protected virtual bool Moving => stride?.Striding == true || move.CurrentMovementTypes.HasMovementType(MovementType.Horizontal);

		protected override void Attacking(Actor self, Armament a, Barrel barrel)
		{
			if (IsTraitDisabled)
				return;

			base.Attacking(self, a, barrel);
			if (state != AnimationState.Attacking)
				return;

			opponent = (self.CurrentActivity as IMeleeEngagement)?.Engaged;
			lastContact = attackStart = self.World.WorldTick;
			phase = 0;
			playing = null;
			Display(DefaultAnimation.CurrentSequence.Name);
		}

		void Display(string sequence)
		{
			if (playing != sequence)
			{
				playing = sequence;
				DefaultAnimation.PlayFetchIndex(sequence, () => phase);
			}
			else
				DefaultAnimation.Tick(0);
		}

		protected override void Tick(Actor self)
		{
			if (IsTraitDisabled)
				return;

			var now = self.World.WorldTick;
			var approaching = self.CurrentActivity is Activities.MeleeAttack { Pursuing: true };
			var moving = now > born + 1 && (Moving || approaching ||
				self.CurrentActivity is ConstructBuilding { Striding: true } or GatherBerries { Striding: true });
			var advance = (now - born) % PwTime.TicksPerOriginal == 0;
			if (state == AnimationState.Attacking)
			{
				if (!moving || !approaching && opponent != null && move is Mobile m && m.FromCell == m.ToCell && stride?.Striding != true)
				{
					if (opponent != null && !opponent.IsDead && opponent.IsInWorld &&
						(self.CurrentActivity as IMeleeEngagement)?.Engaged == opponent)
						lastContact = now;

					var step = (now - attackStart) / PwTime.TicksPerOriginal;
					var length = DefaultAnimation.CurrentSequence.Length;
					if (step <= length || now - lastContact < PwTime.TicksPerOriginal)
					{
						phase = step < length ? step : 0;
						Display(playing);
						return;
					}
				}

				opponent = null;
				phase = 0;
				advance = false;
			}

			var body = GetDisplayInfo();
			var name = NormalizeInfantrySequence(self, moving ? body.MoveSequence : body.StandSequences[0]);
			var count = playing == name ? DefaultAnimation.CurrentSequence.Length : DefaultAnimation.GetSequence(name).Length;
			var wasMoving = state == AnimationState.Moving;
			state = moving ? AnimationState.Moving : AnimationState.Waiting;

			// f25 carries across the state change. Only an out-of-range step resets.
			if (stride?.Striding == true)
				phase = stride.Frame;
			else if (advance)
				phase++;

			if (phase >= count)
			{
				phase = 0;
				if (!moving && !wasMoving && (self.IsIdle || self.CurrentActivity is FlyIdle { NextActivity: null }) && facing != null && count > 1)
				{
					// Pw.exe 0x45d785: two five-value intervals out of 250 at wrap.
					var roll = turns.Next(250);
					if (roll < 10)
						facing.Facing += new WAngle(roll < 5 ? 128 : -128);
				}
			}

			Display(name);
		}
	}
}
