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
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwSpeedMenuLogic : ChromeLogic
	{
		internal static string StepLabel(int step) => $"{step + 1} / {PwLocalSpeedLogic.StepCount}";

		[ObjectCreator.UseCtor]
		public PwSpeedMenuLogic(Widget widget, World world, ModData modData, Dictionary<string, MiniYaml> logicArgs)
		{
			var speed = Ui.Root.GetOrNull("PLAYER_WIDGETS")?.LogicObjects.OfType<PwLocalSpeedLogic>().FirstOrDefault();
			if (speed == null || !speed.CanChange)
				return;

			var info = world.WorldActor.Info.TraitInfoOrDefault<MapOptionsInfo>();
			if (info == null || !info.GameSpeedDropdownVisible || info.GameSpeedDropdownLocked)
				return;

			// IngameMenuLogic has already arranged the applicable actions. Insert speed after Resume.
			var buttons = widget.Get("MENU_BUTTONS");
			var speedButton = buttons.Get<ButtonWidget>("PW_SPEED_BUTTON");
			var stride = FieldLoader.GetValue<int2>("ButtonStride", logicArgs["ButtonStride"].Value).Y;
			speedButton.Bounds.Y = buttons.Get("RESUME").Bounds.Y + stride;
			foreach (var other in buttons.Children.OfType<ButtonWidget>())
				if (other != speedButton && other.Bounds.Y >= speedButton.Bounds.Y)
					other.Bounds.Y += stride;

			buttons.Bounds.Y -= stride / 2;
			buttons.Bounds.Height += stride;
			speedButton.IsVisible = () => true;
			speedButton.IsDisabled = () => !speed.CanChange;
			speedButton.OnClick = () => PwPlayerHotkeysLogic.OpenSpeedPanel(world, speed, true);

			// Keep the options tab in sync even if the menu opened on a different tab.
			var options = widget.GetOrNull("LOBBY_OPTIONS");
			if (options == null)
				return;

			var caption = modData.MapCache[world.Map.Uid].GetMessage(info.GameSpeedDropdownLabel) + ":";
			var button = options.Children.SelectMany(row => row.Children).OfType<DropDownButtonWidget>()
				.FirstOrDefault(b => b.IsVisible() && b.Parent.GetOrNull<LabelWidget>(b.Id + "_DESC")?.GetText() == caption);
			if (button == null)
				return;

			var choices = Enumerable.Range(0, PwLocalSpeedLogic.StepCount).ToArray();
			button.IsDisabled = () => !speed.CanChange;
			button.GetText = () => StepLabel(speed.CurrentStep);
			button.OnMouseDown = _ => button.ShowDropDown("LABEL_DROPDOWN_TEMPLATE", 180, choices, (choice, template) =>
			{
				var item = ScrollItemWidget.Setup(template, () => speed.CurrentStep == choice, () => speed.Select(choice));
				item.Get<LabelWidget>("LABEL").GetText = () => StepLabel(choice);
				return item;
			});
		}
	}
}
