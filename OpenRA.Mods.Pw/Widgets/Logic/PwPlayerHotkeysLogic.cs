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
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwPlayerHotkeysLogic : ChromeLogic
	{
		[ObjectCreator.UseCtor]
		public PwPlayerHotkeysLogic(Widget widget, World world, WorldRenderer worldRenderer, ModData modData)
		{
			var lastEvent = modData.Hotkeys["ToLastEvent"];
			var nextGroup = modData.Hotkeys["PwNextGroup"];
			var gameMenu = modData.Hotkeys["PwGameMenu"];
			var speedOptions = modData.Hotkeys["PwSpeedOptions"];
			var menu = widget.Get<MenuButtonWidget>("OPTIONS_BUTTON");
			widget.Get<LogicKeyListenerWidget>("PLAYER_KEYHANDLER").AddHandler(e =>
			{
				if (e.Event != KeyInputEvent.Down || e.IsRepeat || world.LocalPlayer == null || Ui.KeyboardFocusWidget != null)
					return false;

				if (lastEvent.IsActivatedBy(e))
				{
					// PW draws its attack rings independently of the engine's RadarPings.
					var markers = world.LocalPlayer.PlayerActor.TraitOrDefault<PwAttackAnnouncement>()?.Markers;
					if (markers is not { Count: > 0 })
						return false;

					worldRenderer.Viewport.Center(markers[^1].Position);
					return true;
				}

				// SDL reports the Russian key above Tab as Cyrillic Yo on a Russian layout.
				if (e.Key is (Keycode)'\u0451' or (Keycode)'\u0401')
					e.Key = Keycode.BACKQUOTE;

				if (nextGroup.IsActivatedBy(e))
				{
					var groups = world.ControlGroups;
					var primary = ((PwPrimarySelection)world.Selection).Primary;
					var current = primary == null ? -1 : groups.GetControlGroupForActor(primary) ?? -1;
					for (var step = 1; step <= groups.Groups.Length; step++)
					{
						var index = (current + step) % groups.Groups.Length;
						if (!groups.GetActorsInControlGroup(index).Any())
							continue;

						groups.SelectControlGroup(index);
						break;
					}

					return true;
				}

				if (menu.IsDisabled())
					return false;

				if (gameMenu.IsActivatedBy(e))
				{
					menu.OnClick();
					return true;
				}

				if (!speedOptions.IsActivatedBy(e))
					return false;

				var speed = widget.LogicObjects.OfType<PwLocalSpeedLogic>().FirstOrDefault();
				var info = world.WorldActor.Info.TraitInfoOrDefault<MapOptionsInfo>();
				if (speed == null || !speed.CanChange || info == null || !info.GameSpeedDropdownVisible || info.GameSpeedDropdownLocked)
					return false;

				OpenSpeedPanel(world, modData, speed);
				return true;
			});
		}

		static void OpenSpeedPanel(World world, ModData modData, PwLocalSpeedLogic speed)
		{
			var choices = modData.GetOrCreate<GameSpeeds>().Speeds.Where(s => s.Key != "test")
				.Select(s => s.Value).OrderByDescending(s => s.Timestep).ToArray();
			var worldRoot = Ui.Root.Get("WORLD_ROOT");
			var menuRoot = Ui.Root.Get("MENU_ROOT");
			var wasVisible = worldRoot.IsVisible;
			var paused = world.PredictedPaused;
			world.SetPauseState(true);
			worldRoot.IsVisible = () => false;
			var panel = Game.LoadWidget(world, "PW_SPEED_PANEL", menuRoot, []);
			var slider = panel.Get<SliderWidget>("GAME_SPEED");
			slider.Ticks = choices.Length;
			slider.MaximumValue = choices.Length - 1;
			slider.Value = Math.Max(0, Array.IndexOf(choices, speed.Selected ?? world.GameSpeed));
			slider.OnChange += value => slider.Value = MathF.Round(value);
			panel.Get<LabelWidget>("SPEED_NAME").GetText = () => FluentProvider.GetMessage(choices[(int)slider.Value].Name);
			panel.Get<ButtonWidget>("SLOWER").OnClick = () => slider.UpdateValue(slider.Value - 1);
			panel.Get<ButtonWidget>("FASTER").OnClick = () => slider.UpdateValue(slider.Value + 1);

			void Close()
			{
				menuRoot.RemoveChild(panel);
				worldRoot.IsVisible = wasVisible;
				world.SetPauseState(paused);
			}

			panel.Get<ButtonWidget>("CANCEL").OnClick = Close;
			panel.Get<ButtonWidget>("ACCEPT").OnClick = () =>
			{
				speed.Select(choices[(int)slider.Value]);
				Close();
			};
		}
	}
}
