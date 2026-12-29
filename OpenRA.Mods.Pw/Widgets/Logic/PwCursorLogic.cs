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

using System.Linq;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwCursorLogic : ChromeLogic
	{
		// Keep the existing controller in charge of hit testing, drag boxes and orders.
		// Its child only supplies a cursor, below the viewport scroll zones and the HUD.
		sealed class CursorWidget(World world) : Widget
		{
			readonly PwCursorAnimation animation = new();

			public override string GetCursor(int2 pos)
			{
				var cursor = Parent.GetCursor(pos);

				// Patrol shares the attackmove key. Only the Attack command uses the red sequence.
				if (cursor == "attackmove" && world.OrderGenerator is PwAttackMoveOrderGenerator)
					cursor = "attack";

				return animation.GetFrame(cursor, Game.RunTime);
			}
		}

		readonly CursorWidget cursor;

		[ObjectCreator.UseCtor]
		public PwCursorLogic(World world)
		{
			var controller = Ui.Root.Get("INTERACTION_CONTROLLER");
			cursor = new CursorWidget(world) { Bounds = controller.Bounds, IgnoreMouseOver = true };
			controller.AddChild(cursor);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				cursor.Parent.RemoveChild(cursor);

			base.Dispose(disposing);
		}
	}

	sealed class PwCursorAnimation
	{
		const int CycleMilliseconds = 1150;
		const int FrameCount = 8;
		static readonly string[] MoveFrames = Enumerable.Range(0, FrameCount).Select(i => $"pw-move-{i}").ToArray();
		static readonly string[] AttackFrames = Enumerable.Range(0, FrameCount).Select(i => $"pw-attack-{i}").ToArray();

		string previousCursor;
		long stateStartTime;

		public string GetFrame(string cursor, long now)
		{
			if (cursor != previousCursor)
			{
				previousCursor = cursor;
				stateStartTime = now;
			}

			// The gold highlight starts halfway through its sequence, the red one at the start.
			var phase = (int)((now - stateStartTime) % CycleMilliseconds * FrameCount / CycleMilliseconds);
			return cursor switch
			{
				"move" => MoveFrames[(phase + FrameCount / 2) % FrameCount],
				"attack" => AttackFrames[phase],
				_ => cursor
			};
		}
	}
}
