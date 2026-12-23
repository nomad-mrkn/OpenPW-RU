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
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// Keep the normal Enter, command, cheat and notification paths. Only the private player HUD
	// replaces the multiplayer history and sender name with the original one-line message prompt.
	public sealed class PwPrivateMessageLogic : ChromeLogic, INotificationHandler<TextNotification>
	{
		[FluentReference]
		const string Prompt = "pw-message-prompt";

		readonly TextNotificationsDisplayWidget overlay, messages;
		readonly string prompt;

		[ObjectCreator.UseCtor]
		public PwPrivateMessageLogic(Widget widget, World world, ModData modData)
		{
			if (world.IsReplay || world.LobbyInfo.NonBotClients.Count() != 1 || !PwPrivateCheatSession.IsPrivateGame(world))
				return;

			overlay = widget.Get<TextNotificationsDisplayWidget>("CHAT_DISPLAY");
			widget.Get("CHAT_OVERLAY").IsVisible = () => true;
			messages = widget.Get<TextNotificationsDisplayWidget>("PW_MESSAGE_DISPLAY");
			prompt = FluentProvider.GetMessage(Prompt);
			var chrome = widget.Get("CHAT_CHROME");
			chrome.Get("CHAT_SCROLLPANEL").IsVisible = () => false;
			chrome.Get("CHAT_CLOSE").IsVisible = () => false;
			chrome.Get("CHAT_MODE").IsVisible = () => false;
			chrome.Bounds.X = widget.Get("PW_MESSAGES").RenderOrigin.X - chrome.Parent.ChildOrigin.X;
			var entry = chrome.Get<TextFieldWidget>("CHAT_TEXTFIELD");
			entry.Background = "";
			entry.Font = "Regular";
			entry.LeftMargin = 0;
			var width = Game.Renderer.Fonts[entry.Font].Measure(prompt).X;
			entry.Bounds.X = width;
			chrome.AddChild(new LabelWidget(modData)
			{
				Id = "PW_MESSAGE_PROMPT",
				Font = entry.Font,
				Contrast = true,
				GetText = () => prompt,
				Bounds = new WidgetBounds(0, entry.Bounds.Y, width, entry.Bounds.Height),
			});
		}

		void INotificationHandler<TextNotification>.Handle(TextNotification notification)
		{
			if (messages == null || notification.Pool != TextNotificationPool.Chat ||
				(notification.ClientId != TextNotificationsManager.SystemClientId && TextNotificationsManager.MutedPlayers[notification.ClientId]))
				return;

			// IngameChatLogic already delivered this line to the history and the campaign overlay.
			overlay.RemoveMostRecentNotification();
			messages.AddNotification(new TextNotification(TextNotificationPool.Chat, notification.ClientId, "",
				prompt + " " + notification.Text, null, notification.TextColor));
			messages.Children[^1].Get("TEXT").Bounds.X = 0;
		}
	}
}
