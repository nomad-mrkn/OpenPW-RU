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
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// Keep the player's minimap and interface behind the campaign outcome prompt.
	public class PwEndScreenLogic : ChromeLogic
	{
		readonly World world;
		readonly Action restorePlayerUi;
		bool shown;

		[ObjectCreator.UseCtor]
		public PwEndScreenLogic(Widget widget, World world)
		{
			this.world = world;
			if (world.IsReplay || world.LocalPlayer == null || !PwCampaignProgress.IsCampaign(world.Map))
				return;

			// LoadIngamePlayerOrObserverUILogic ticks the sidebar before this logic and
			// invokes the options button on GameOver. Defer both until the pages close.
			var ticker = widget.Get("SIDEBAR_TICKER");
			var options = widget.Get<MenuButtonWidget>("OPTIONS_BUTTON");
			var visible = ticker.IsVisible;
			var openMenu = options.OnClick;
			ticker.IsVisible = () => world.LocalPlayer.WinState == WinState.Undefined && visible();
			options.OnClick = () =>
			{
				if (world.LocalPlayer.WinState == WinState.Undefined)
					openMenu();
				else if (world.IsGameOver && !shown)
				{
					// GameOver removes an already open menu without its onExit callback.
					// Restore the player tree so this logic can tick and show the result.
					Ui.Root.Get("WORLD_ROOT").IsVisible = () => true;
				}
			};

			restorePlayerUi = () =>
			{
				ticker.IsVisible = visible;
				options.OnClick = openMenu;
			};
		}

		public override void Tick()
		{
			var player = world.LocalPlayer;
			if (shown || player == null || player.WinState == WinState.Undefined)
				return;

			// Campaign Continue needs a finished world. WinState precedes EndGame by the objective delay.
			if (restorePlayerUi != null && !world.IsGameOver)
				return;

			shown = true;
			var won = player.WinState == WinState.Won;
			var race = player.Faction.InternalName;
			var collection = won && ChromeProvider.Collections.ContainsKey($"end-{race}") ? $"end-{race}" : "end-defeat";
			if (won && collection == "end-defeat")
			{
				restorePlayerUi?.Invoke();
				return;
			}

			var elapsed = world.WorldTick;
			var delay = restorePlayerUi != null ? 0 :
				player.PlayerActor.Info.TraitInfoOrDefault<MissionObjectivesInfo>()?.GameOverDelay ?? 0;
			Game.RunAfterDelay(delay, () =>
			{
				if (!Game.IsCurrentWorld(world))
					return;

				var widget = new PwEndScreenWidget(world, collection, elapsed) { RestorePlayerUi = restorePlayerUi };
				widget.ShowCampaignOutcome();
				Ui.Root.AddChild(widget);
				widget.TakeKeyboardFocus();
			});
		}
	}
}
