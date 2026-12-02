#region Copyright & License Information
/*
 * Copyright (c) The OpenRA Developers and Contributors
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwReleaseCheatChatLogic : ChromeLogic
	{
		[ObjectCreator.UseCtor]
		public PwReleaseCheatChatLogic(Widget widget, World world)
		{
			var entry = widget.Get<TextFieldWidget>("CHAT_TEXTFIELD");
			var submitChat = entry.OnEnterKey;
			entry.OnEnterKey = input =>
			{
				if (PwReleaseCheats.TrySubmit(world, entry.Text))
					entry.Text = "";

				return submitChat(input);
			};
		}
	}
}
