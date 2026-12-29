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
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Network;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwLocalSpeedLogic : ChromeLogic
	{
		// Original milliseconds per tick in slider order (docs/game/rules.md).
		static readonly int[] Intervals = [142, 125, 111, 100, 90, 83, 76, 71, 66, 62, 58, 55, 52, 50, 47, 45];
		readonly World world;
		readonly OrderManager orders;
		int? selectedStep;

		// Local missions use TCP too. Check the private server endpoint, including the save replay cutoff.
		bool CanChange => orders.World == world && world.LocalPlayer != null && !world.IsReplay
			&& !world.IsLoadingGameSave && !world.IsGameOver && PwPrivateCheatSession.AllowsCheats(world);

		[ObjectCreator.UseCtor]
		public PwLocalSpeedLogic(Widget widget, World world, OrderManager orderManager)
		{
			this.world = world;
			orders = orderManager;
			var options = widget.Get<MenuButtonWidget>("OPTIONS_BUTTON");
			options.OnClick += AddSpeedControl;
			widget.Get<LogicKeyListenerWidget>("PLAYER_KEYHANDLER").AddHandler(e =>
			{
				if (e.Event != KeyInputEvent.Down || e.Key != Keycode.F10 || e.Modifiers != Modifiers.None
					|| e.IsRepeat || Ui.MouseFocusWidget != null || options.IsDisabled() || !CanChange)
					return false;

				options.OnClick();
				return true;
			});
		}

		void AddSpeedControl()
		{
			if (!CanChange)
				return;

			var buttons = Ui.Root.Get("MENU_ROOT").Get("MENU_BUTTONS");
			var resume = buttons.Get("RESUME");
			var row = Game.LoadWidget(world, "PW_SPEED_ROW", buttons, []);
			row.Bounds.Y = resume.Bounds.Bottom;
			foreach (var button in buttons.Children.OfType<ButtonWidget>())
				if (button.Bounds.Y >= row.Bounds.Y)
					button.Bounds.Y += row.Bounds.Height;

			buttons.Bounds.Y -= row.Bounds.Height / 2;
			buttons.Bounds.Height += row.Bounds.Height;

			var slider = row.Get<SliderWidget>("PW_GAME_SPEED");
			slider.Ticks = Intervals.Length;
			slider.MaximumValue = Intervals.Length - 1;
			slider.Value = selectedStep ?? Enumerable.Range(0, Intervals.Length)
				.MinBy(i => Math.Abs(PwTime.PerTick(Intervals[i]) - world.Timestep));
			slider.IsDisabled = () => !CanChange;
			slider.OnChange += value =>
			{
				slider.Value = MathF.Round(value);
				if (!CanChange)
					return;

				selectedStep = (int)slider.Value;
				Tick();
			};

			row.Get<LabelWidget>("PW_SPEED_STEP").GetText = () => $"{(int)slider.Value + 1} / {Intervals.Length}";
		}

		public override void Tick()
		{
			if (selectedStep is not int step || !CanChange)
				return;

			// Only pace this client. SuggestedTimestep truncates the product to integer milliseconds.
			var interval = PwTime.PerTick(Intervals[step]);
			if (orders.SuggestedTimestep != interval)
				orders.ReceiveTickScale((interval + 0.5f) / world.Timestep);
		}
	}
}
