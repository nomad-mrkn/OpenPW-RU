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
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets
{
	public sealed class PwTrainingStrip
	{
		internal const int ExpandedSlots = 5, CompactSlots = 2;

		readonly Widget panel;
		readonly PwTrainingIconWidget[] icons = new PwTrainingIconWidget[ExpandedSlots];
		readonly LabelWidget[] numbers = new LabelWidget[ExpandedSlots];
		readonly ColorBlockWidget back, fill;
		float progress;
		bool expanded;

		public PwTrainingStrip(Widget panel, WorldRenderer renderer)
		{
			this.panel = panel;
			back = panel.Get<ColorBlockWidget>("PROGRESS_BACK");
			fill = panel.Get<ColorBlockWidget>("PROGRESS_FILL");
			icons[0] = panel.Get<PwTrainingIconWidget>("ICON");
			icons[1] = panel.Get<PwTrainingIconWidget>("NEXT_ICON");
			numbers[1] = panel.Get<LabelWidget>("NEXT_NUMBER");
			for (var i = 0; i < icons.Length; i++)
			{
				if (i > 1)
				{
					icons[i] = new PwTrainingIconWidget(renderer) { Id = $"ICON_{i + 1}" };
					panel.AddChild(icons[i]);
				}

				if (i != 1)
				{
					var label = numbers[1].Clone();
					var text = (i + 1).ToStringInvariant();
					label.Id = $"NUMBER_{text}";
					label.GetText = () => text;
					label.IsVisible = () => label.Visible;
					numbers[i] = label;
					panel.AddChild(label);
				}
			}

			panel.Visible = true;
			Bind(null, null);
		}

		static bool Supports(ProductionQueue queue) =>
			queue?.Actor.Info.Name is "primitive-sanctuary" or "primitive-powerhouse";

		internal static bool Expanded(ProductionQueue queue) =>
			Supports(queue) && queue.Actor.World.Selection.Actors.Count == 1 && queue.Actor.World.Selection.Contains(queue.Actor) &&
			queue.CurrentItem() is { } item && !queue.Actor.World.Map.Rules.Actors[item.Item].HasTraitInfo<PwUpgradeInfo>();

		public bool Refresh(World world, Widget selection, Rectangle left, float scale, Func<string, Sprite> spriteFor)
		{
			Bind(SelectedQueue(world), spriteFor);
			return Layout(selection, left, scale);
		}

		static ProductionQueue SelectedQueue(World world)
		{
			var player = world.LocalPlayer;
			if (player == null)
				return null;

			var selectedBuildings = world.Selection.Actors
				.Where(a => a.IsInWorld && !a.IsDead && a.Owner == player && a.Info.HasTraitInfo<BuildingInfo>());
			return selectedBuildings
				.SelectMany(a => a.TraitsImplementing<ProductionQueue>())
				.Where(q => q.Enabled)
				.FirstOrDefault(q =>
				{
					var i = q.CurrentItem();
					if (i == null)
						return false;

					var info = world.Map.Rules.Actors[i.Item];
					return info.HasTraitInfo<PwUpgradeInfo>()
						|| (info.HasTraitInfo<IHealthInfo>()
							&& !info.HasTraitInfo<BuildingInfo>()
							&& !info.HasTraitInfo<PwItemInfo>());
				});
		}

		public void Bind(ProductionQueue queue, Func<string, Sprite> spriteFor)
		{
			expanded = Expanded(queue);
			var items = queue?.AllQueued().Take(expanded ? ExpandedSlots : CompactSlots).ToArray() ?? [];
			for (var i = 0; i < icons.Length; i++)
			{
				var item = i < items.Length && (i == 0 || icons[0].Visible) ? items[i] : null;
				var icon = icons[i];
				if (icon.Item != item || icon.GetSprite == null)
				{
					var sprite = item == null ? null : spriteFor(item.Item);
					icon.GetSprite = () => sprite;
					icon.Visible = sprite != null;
					icon.Item = icon.Visible ? item : null;
				}

				numbers[i].Visible = icon.Visible && (expanded || i != 0);
			}

			back.Visible = fill.Visible = icons[0].Visible;
			var active = icons[0].Item;
			progress = active == null ? 0f : active.Done ? 1f : active.Started && active.TotalTime > 0
				? Math.Clamp((float)(active.TotalTime - active.RemainingTime) / active.TotalTime, 0f, 1f)
				: 0f;
		}

		public bool Layout(Widget selection, Rectangle left, float scale)
		{
			int Px(int n) => (int)MathF.Round(n * scale);
			var wide = expanded && icons[0].Visible;
			var primary = icons[0].Visible ? Math.Min(Px(56), left.Width) : 0;
			var width = wide ? left.Width : Math.Min(left.Width, primary + (icons[1].Visible ? Px(40) : 0));
			var gap = width > 0 ? Px(6) : 0;
			selection.Bounds = new WidgetBounds(left.X, left.Y, wide ? left.Width : Math.Max(0, left.Width - width - gap), left.Height);
			panel.Bounds = new WidgetBounds(left.Right - width, left.Y, width, left.Height);

			var size = Math.Min(Px(38), Math.Max(0, width - Px(4)));
			for (var i = 0; i < icons.Length; i++)
			{
				var x = wide ? Px(i == 0 ? 68 : 116 + (i - 1) * 43) : i == 0 ? (primary - size) / 2 : primary;
				var y = wide ? Px(i == 0 ? 28 : 40) : (left.Height - size) / 2 + Px(i == 0 ? -3 : 5);
				icons[i].Bounds = new WidgetBounds(x, y, size, size);
				icons[i].Scale = scale;
				numbers[i].Bounds = new WidgetBounds(x + size - 12, y + size - 12, 12, 12);
			}

			var track = wide ? Px(132) : Math.Min(Px(42), width);
			var height = wide ? Px(7) : Math.Max(3, Px(4));
			var trackX = wide ? Px(110) : (primary - track) / 2;
			var trackY = wide ? Px(26) : icons[0].Bounds.Bottom + Px(2);
			back.Bounds = new WidgetBounds(trackX, trackY, track, height);
			fill.Bounds = new WidgetBounds(trackX, trackY, (int)(track * progress), height);
			return wide;
		}
	}
}
