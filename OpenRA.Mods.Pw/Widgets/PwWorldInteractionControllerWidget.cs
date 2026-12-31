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
using OpenRA.Graphics;
using OpenRA.Mods.Common.Orders;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Orders;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	// Child widgets keep their own scrolling. Consume bare wheel events before the
	// engine's viewport controller can zoom the match underneath them.
	public sealed class PwPlayerContainerWidget : ContainerWidget
	{
		public override bool HandleMouseInput(MouseInput mi) =>
			mi.Event == MouseInputEvent.Scroll && mi.Modifiers == Modifiers.None;
	}

	public sealed class PwWorldInteractionControllerWidget : WorldInteractionControllerWidget
	{
		// Eight highlights per cycle. The stock ground hover starts halfway through
		// the gold sequence and the A command starts at the first red highlight.
		// Stock P01 samples the highlight on original ticks. The 100 ms threshold
		// gives one tick at 125 ms, two at 71 ms, and three at 45 ms.
		static string[] Frames(string name, int count = 8) =>
			Enumerable.Range(0, count).Select(i => $"pw-{name}-{i}").ToArray();

		static readonly string[] MoveFrames = Frames("move");
		static readonly string[] AttackFrames = Frames("attack");
		static readonly string[] PatrolFrames = Frames("attackmove");
		static readonly string[] AbilityFrames = Frames("ability");
		static readonly string[] CaptureFrames = Frames("capture", 4);
		static readonly string[] EnterFrames = Frames("enter", 4);
		static readonly string[] DeployFrames = Frames("deploy", 4);
		string previousCursor;
		int cursorTick;
		int originalInterval;
		int highlightElapsed;
		int phase;

		readonly WorldRenderer worldRenderer;
		int2 down;

		[ObjectCreator.UseCtor]
		public PwWorldInteractionControllerWidget(World world, WorldRenderer worldRenderer) : base(world, worldRenderer)
		{
			this.worldRenderer = worldRenderer;
			originalInterval = world.Timestep * PwTime.TicksPerOriginal;
		}

		public override void Initialize(WidgetArgs args)
		{
			// Use the original world input slot so the viewport and HUD keep their input priority.
			var playerWidgets = Parent;
			var stock = playerWidgets.Parent.Parent.Get("INTERACTION_CONTROLLER");
			var worldWidgets = stock.Parent;
			playerWidgets.RemoveChild(this);
			stock.Removed();
			worldWidgets.Children[worldWidgets.Children.IndexOf(stock)] = this;
			Parent = worldWidgets;
			Id = stock.Id;
			base.Initialize(args);
			Bounds = stock.Bounds;
		}

		internal void SetCursorInterval(World world, int milliseconds)
		{
			if (World != world)
				return;

			// Account for unobserved ticks at the old speed before changing the interval.
			AdvanceCursor();
			originalInterval = milliseconds;
		}

		void AdvanceCursor()
		{
			var threshold = previousCursor is "attackmove" or "capture" or "enter" or "deploy" ? 110 : 100;
			while (World.WorldTick - cursorTick >= PwTime.TicksPerOriginal)
			{
				cursorTick += PwTime.TicksPerOriginal;
				highlightElapsed += originalInterval;
				if (highlightElapsed >= threshold)
				{
					highlightElapsed = 0;
					phase = (phase + 1) % MoveFrames.Length;
				}
			}
		}

		public override string GetCursor(int2 screenPos)
		{
			var cursor = base.GetCursor(screenPos);
			if (cursor == "select" && World.OrderGenerator is PwUnitOrderGenerator &&
				World.Selection.Actors.Any(a => a.Owner == World.LocalPlayer && a.Info.HasTraitInfo<MobileInfo>()))
				cursor = "move";

			if (cursor != previousCursor)
			{
				// Anchor to the exact world tick, including switches halfway through a pair.
				previousCursor = cursor;
				cursorTick = World.WorldTick;
				highlightElapsed = 0;
				phase = 0;
			}
			else
				AdvanceCursor();

			return cursor switch
			{
				"default" when World.OrderGenerator is PwUnitOrderGenerator && World.Selection.Actors.Count == 0 => "pw-idle",
				"move" => MoveFrames[(phase + 4) % 8],
				"attack" or "attackoutsiderange" => AttackFrames[phase],
				"attackmove" => PatrolFrames[phase],
				"ability" or "heal" => AbilityFrames[phase],
				"capture" => CaptureFrames[phase % CaptureFrames.Length],
				"enter" => EnterFrames[phase % EnterFrames.Length],
				"deploy" => DeployFrames[phase % DeployFrames.Length],
				_ => cursor
			};
		}

		public override bool HandleMouseInput(MouseInput mi)
		{
			if (mi.Button != MouseButton.Left)
				return base.HandleMouseInput(mi);

			var pixel = worldRenderer.Viewport.ViewToWorldPx(mi.Location);
			if (mi.Event == MouseInputEvent.Down)
				down = pixel;

			if (mi.Event != MouseInputEvent.Up || !HasMouseFocus)
				return base.HandleMouseInput(mi);

			var selection = (PwPrimarySelection)World.Selection;
			var isClick = (down - pixel).Length <= Game.Settings.Game.SelectionDeadzone;
			var clicked = isClick ? SelectionUtils.SelectHighestPriorityActorAtPoint(World, pixel, mi.Modifiers).FirstOrDefault() : null;
			selection.FromMouse = true;
			selection.Clicked = clicked;
			if (isClick && clicked == null && World.OrderGenerator is UnitOrderGenerator && selection.Actors.Count != 0)
			{
				var visible = World.ScreenMap.ActorsAtMouse(pixel).Where(x => !World.FogObscures(x.Actor));
				var singleBuilding = selection.Actors.Count == 1 && selection.Actors.First().Info.HasTraitInfo<BuildingInfo>();
				selection.KeepSelection = singleBuilding
					? visible.Any(x => x.Actor.Info.HasTraitInfo<BerryBushInfo>())
					: mi.Modifiers == Modifiers.None && !visible.Any();
			}

			if (mi.Modifiers == Modifiers.Ctrl && clicked != null && clicked.Owner == World.LocalPlayer
				&& World.OrderGenerator is UnitOrderGenerator)
			{
				selection.SameType = SelectionUtils.SelectActorsOnScreen(World, worldRenderer, null, [clicked.Owner])
					.Where(a => a.Info == clicked.Info).Append(clicked).Distinct();
				// Use the engine's same-type branch, including its classic-mouse order bypass.
				mi = mi with { MultiTapCount = 2 };
			}

			var attack = World.OrderGenerator as PwAttackMoveOrderGenerator;
			if (attack != null)
				attack.FromWorldViewport = true;

			try
			{
				return base.HandleMouseInput(mi);
			}
			finally
			{
				if (attack != null)
					attack.FromWorldViewport = false;

				selection.FromMouse = false;
				selection.KeepSelection = false;
				selection.Clicked = null;
				selection.SameType = null;
			}
		}
	}
}
