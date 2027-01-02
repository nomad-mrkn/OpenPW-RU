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
using System.Linq;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Network;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// The local server still sends timing corrections. Keep the requested interval on
	// this world's player HUD, without changing the recorded timestep or order latency.
	public sealed class PwLocalSpeedLogic : ChromeLogic
	{
		// Options run from slow to fast. These are milliseconds per original tick (docs/game/rules.md).
		// Lobby speeds are network presets and must remain independent of these local stops.
		static readonly int[] Intervals = [142, 125, 111, 100, 90, 83, 76, 71, 66, 62, 58, 55, 52, 50, 47, 45];
		readonly OrderManager orders;
		readonly World world;
		int selectedAt;
		bool recheckPending;
		bool disposed;

		public static int StepCount => Intervals.Length;
		public int? SelectedStep { get; private set; }
		public int CurrentStep => SelectedStep ?? Enumerable.Range(0, StepCount)
			.MinBy(i => Math.Abs(PwTime.PerTick(Intervals[i]) - world.Timestep));

		[ObjectCreator.UseCtor]
		public PwLocalSpeedLogic(World world, OrderManager orderManager)
		{
			this.world = world;
			if (world.Type == WorldType.Regular && world.LocalPlayer != null && !world.IsReplay
				&& world.LobbyInfo.NonBotClients.Count() == 1 && PwPrivateCheatSession.IsPrivateGame(world))
				orders = orderManager;
		}

		public bool CanChange => !disposed && orders != null && orders.World == world && !world.IsLoadingGameSave && !world.IsGameOver
			&& world.LobbyInfo.NonBotClients.Count() == 1 && PwPrivateCheatSession.IsPrivateGame(world);

		public void Select(int step)
		{
			if (!CanChange || step < 0 || step >= StepCount)
				return;

			if (Ui.Root.GetOrNull("INTERACTION_CONTROLLER") is PwWorldInteractionControllerWidget controller)
				controller.SetCursorInterval(world, Intervals[step]);

			if (SelectedStep != step)
				selectedAt = world.WorldTick;

			SelectedStep = step;
			Tick();
		}

		public override void Tick()
		{
			if (SelectedStep is not int step || !CanChange)
				return;

			ApplyInterval(step);
			if (!recheckPending)
			{
				recheckPending = true;
				world.AddFrameEndTask(AfterOrders);
			}
		}

		void AfterOrders(World w)
		{
			recheckPending = false;
			if (SelectedStep is not int step || !CanChange)
				return;

			// TickImmediate receives corrections after Ui.Tick. Repair them before the
			// next scheduling decision, even when suspended. World.Tick drains the
			// entire frame-end queue, so rearm only at the next logic tick.
			ApplyInterval(step);
			Game.RunAfterTick(Tick);
		}

		void ApplyInterval(int step)
		{
			var interval = PwTime.PerTick(Intervals[step]);
			// Split odd stock intervals (Pw.exe 0x563ac4) across two world ticks.
			// UI refreshes and timing corrections must not advance the phase.
			if ((world.WorldTick - selectedAt) % PwTime.TicksPerOriginal != 0)
				interval = Intervals[step] - interval;

			// SuggestedTimestep truncates the scaled interval to whole milliseconds.
			if (orders.SuggestedTimestep != interval)
				orders.ReceiveTickScale((interval + 0.5f) / world.Timestep);
		}

		protected override void Dispose(bool disposing)
		{
			disposed = true;
			base.Dispose(disposing);
		}
	}
}
