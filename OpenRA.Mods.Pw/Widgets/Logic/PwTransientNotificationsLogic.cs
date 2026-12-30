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

using OpenRA.Mods.Pw.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	public sealed class PwTransientNotificationsLogic : ChromeLogic, INotificationHandler<TextNotification>
	{
		readonly PwTransientNotificationsWidget display;
		readonly Ruleset modRules;
		readonly string transientLineSound;
		readonly string attackText;

		TextNotification lastLine;
		Widget lastRow;
		int repetitions;

		[ObjectCreator.UseCtor]
		public PwTransientNotificationsLogic(Widget widget, ModData modData)
		{
			display = widget.Get<PwTransientNotificationsWidget>("TRANSIENTS_DISPLAY");
			modRules = modData.DefaultRules;
			ChromeMetrics.TryGet("TransientLineSound", out transientLineSound);
			attackText = FluentProvider.GetMessage(PwAttackAnnouncement.AttackNotice);
		}

		void INotificationHandler<TextNotification>.Handle(TextNotification notification)
		{
			if (notification.Pool is not (TextNotificationPool.Transients or TextNotificationPool.Feedback))
				return;

			var attack = notification.Pool == TextNotificationPool.Feedback && notification.Text == attackText;
			var replace = display.Children.Count > 0 && display.Children[^1] == lastRow &&
				notification.CanIncrementOnDuplicate() && notification == lastLine;
			repetitions = replace ? repetitions + 1 : 1;
			var line = replace ? new TextNotification(notification.Pool, notification.ClientId, notification.Prefix,
				$"{notification.Text} ({repetitions})", notification.PrefixColor, notification.TextColor) : notification;
			display.AddLine(line, attack ? PwAttackAnnouncement.PresentationDurationMs : null, replace);
			lastLine = notification;
			lastRow = display.Children.Count > 0 ? display.Children[^1] : null;

			if (!string.IsNullOrEmpty(transientLineSound))
				Game.Sound.PlayNotification(modRules, null, "Sounds", transientLineSound, null);
		}
	}
}
