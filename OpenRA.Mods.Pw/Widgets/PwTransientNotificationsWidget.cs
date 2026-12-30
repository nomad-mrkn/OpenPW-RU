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
using OpenRA.Mods.Common.Widgets;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	// Keep the common display's drawing and bounds, but allow a newer line to expire first.
	public sealed class PwTransientNotificationsWidget : TextNotificationsDisplayWidget
	{
		readonly List<long> expirations = [];

		internal void AddLine(TextNotification notification, int? durationMs = null, bool replace = false)
		{
			var template = notification.Pool == TextNotificationPool.Feedback ? FeedbackTemplate : TransientsTemplate;
			var row = Ui.LoadWidget(template, null, []);
			WidgetUtils.SetupTextNotification(row, notification, Bounds.Width, false);

			if (replace)
				RemoveLine(Children.Count - 1);

			foreach (var line in Children)
				line.Bounds.Y -= row.Bounds.Height + ItemSpacing;

			row.Bounds.Y = Bounds.Bottom - BottomSpacing - row.Bounds.Height;
			AddChild(row);
			expirations.Add(Game.RunTime + (durationMs ?? DisplayDurationMs));
			if (Children.Count > LogLength)
				RemoveLine(0);
		}

		void RemoveLine(int index)
		{
			var row = Children[index];
			RemoveChild(row);
			expirations.RemoveAt(index);
			for (var i = 0; i < index; i++)
				Children[i].Bounds.Y += row.Bounds.Height + ItemSpacing;
		}

		public override void Tick()
		{
			var now = Game.RunTime;
			for (var i = expirations.Count - 1; i >= 0; i--)
				if (now >= expirations[i])
					RemoveLine(i);
		}
	}
}
