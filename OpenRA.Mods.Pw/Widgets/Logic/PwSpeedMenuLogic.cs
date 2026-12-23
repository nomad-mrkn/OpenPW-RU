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
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwSpeedMenuLogic : ChromeLogic
	{
		[ObjectCreator.UseCtor]
		public PwSpeedMenuLogic(Widget widget, World world, ModData modData)
		{
			var speed = Ui.Root.GetOrNull("PLAYER_WIDGETS")?.LogicObjects.OfType<PwLocalSpeedLogic>().FirstOrDefault();
			if (speed == null || !speed.CanChange)
				return;

			// LobbyOptionsLogic creates identical A/B controls for each pair of options.
			// Match the map's translated speed caption, leaving all other controls locked.
			var options = widget.GetOrNull("LOBBY_OPTIONS");
			var info = world.WorldActor.Info.TraitInfoOrDefault<MapOptionsInfo>();
			if (options == null || info == null || !info.GameSpeedDropdownVisible || info.GameSpeedDropdownLocked)
				return;

			var caption = modData.MapCache[world.Map.Uid].GetMessage(info.GameSpeedDropdownLabel) + ":";
			var button = options.Children.SelectMany(row => row.Children).OfType<DropDownButtonWidget>()
				.FirstOrDefault(b => b.IsVisible() && b.Parent.GetOrNull<LabelWidget>(b.Id + "_DESC")?.GetText() == caption);
			if (button == null)
				return;

			var choices = modData.GetOrCreate<GameSpeeds>().Speeds.Where(s => s.Key != "test").Select(s => s.Value).ToArray();
			GameSpeed Current() => speed.Selected ?? world.GameSpeed;
			button.IsDisabled = () => !speed.CanChange;
			button.GetText = () => FluentProvider.GetMessage(Current().Name);
			button.OnMouseDown = _ => button.ShowDropDown("LABEL_DROPDOWN_TEMPLATE", choices.Length * 30, choices, (choice, template) =>
			{
				var item = ScrollItemWidget.Setup(template, () => Current() == choice, () => speed.Select(choice));
				item.Get<LabelWidget>("LABEL").GetText = () => FluentProvider.GetMessage(choice.Name);
				return item;
			});
		}
	}
}
