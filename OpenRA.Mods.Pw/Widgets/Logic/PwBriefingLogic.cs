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

using System.IO;
using System.Linq;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// Opens a campaign mission's briefing (PwBriefing, PwBriefingWidget) when the game starts, once, the game paused
	// (a game with no other human) until it closes. PwRaceMusic plays the narration over the faction score. Not in a
	// replay, a loaded game or a headless run.
	public class PwBriefingLogic : ChromeLogic
	{
		readonly World world;

		[ObjectCreator.UseCtor]
		public PwBriefingLogic(World world)
		{
			this.world = world;
		}

		public static bool WillShow(World world) =>
			!Game.IsHeadless && world.LocalPlayer != null && !world.IsReplay && !world.IsLoadingGameSave
			&& world.WorldActor.Info.TraitInfoOrDefault<PwBriefingInfo>()?.Pages.Count > 0;

		// Keep a single timed line above ordinary notifications. The chat display still owns their wall-clock expiry.
		sealed class Transmission(TextNotificationsDisplayWidget display) : ContainerWidget
		{
			public override int2 RenderOrigin
			{
				get
				{
					var offset = display.Children.Count == 0 ? 0 :
						display.Bounds.Bottom - display.BottomSpacing - display.Children[0].Bounds.Y + display.ItemSpacing;
					return display.RenderOrigin - new int2(0, offset);
				}
			}

			public override void DrawOuter()
			{
				if (!IsVisible())
					return;

				Game.Renderer.EnableScissor(RenderBounds);
				base.DrawOuter();
				Game.Renderer.DisableScissor();
			}
		}

		internal static (string Speaker, string Text) LocalizeTransmission(World world, string speaker, string text)
		{
			var map = world.Map;
			if (!PwCampaignProgress.IsCampaign(map) || map.Package == null)
				return (speaker, text);

			var mission = Path.GetFileName(map.Package.Name.TrimEnd('/', '\\'));
			var key = $"pw-briefing-{mission}";
			var mod = MapCache.UnknownMap;

			// The UID excludes map.ftl. Preserve edits to either half of the dialogue.
			if (!PwBriefingInfo.MatchesMap(key, map.Uid))
				return (speaker, text);

			for (var i = 1; ; i++)
			{
				var opening = $"{key}-opening-{i}";
				if (!mod.TryGetMessage(opening + ".source-text", out var sourceText))
					return (speaker, text);

				var hasSpeaker = mod.TryGetMessage(opening + ".source-speaker", out var sourceSpeaker);
				// Newer exports separate the first name from a multiline exchange.
				var split = !hasSpeaker && !string.IsNullOrEmpty(speaker);
				if (split && (string.IsNullOrWhiteSpace(speaker) || speaker.Any(char.IsControl)))
					continue;

				if ((hasSpeaker && sourceSpeaker != speaker) || sourceText != (split ? $"{speaker} -\n{text}" : text))
					continue;

				if (!mod.TryGetMessage(opening, out var line) || string.IsNullOrWhiteSpace(line))
					return (speaker, text);

				// Some exchanges carry every speaker in one multi-line message.
				var hasName = mod.TryGetMessage(opening + ".speaker", out var name);
				if (hasName != hasSpeaker || (hasName && (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(speaker))))
					return (speaker, text);

				return (hasName ? name : "", line);
			}
		}

		internal static void DisplayTransmission(World world, string speaker, string text, int duration)
		{
			var overlay = duration > 0 ? Ui.Root.GetOrNull("CHAT_OVERLAY") : null;
			var display = overlay?.GetOrNull<TextNotificationsDisplayWidget>("CHAT_DISPLAY");
			var previous = display?.Children.LastOrDefault();

			if (!Game.IsHeadless)
				(speaker, text) = LocalizeTransmission(world, speaker, text);

			// IngameChatLogic synchronously formats the line and records its history. Respect suppressed notifications.
			TextNotificationsManager.AddMissionLine(speaker, text, Color.White);
			if (display?.Children.LastOrDefault() is not { } line || line == previous)
				return;

			var deadline = (long)world.WorldTick + duration;
			var transmission = new Transmission(display)
			{
				Bounds = display.Bounds,
				IgnoreChildMouseOver = true,
				IsVisible = () => world.WorldTick < deadline,
			};

			transmission.AddChild(line.Clone());
			display.RemoveMostRecentNotification();
			overlay.RemoveChild(overlay.Children.OfType<Transmission>().FirstOrDefault());
			overlay.AddChild(transmission);
		}

		public override void Tick()
		{
			var briefing = world.WorldActor.TraitOrDefault<PwBriefing>();
			if (briefing == null || briefing.Shown)
				return;

			briefing.Shown = true;
			if (!WillShow(world))
				return;

			var alone = world.LobbyInfo.NonBotClients.Count() == 1;
			var wasPaused = world.Paused;
			if (alone)
				world.SetPauseState(true);

			// After this tick: the UI is iterating its widgets now.
			var widget = new PwBriefingWidget(world, world.WorldActor.Info.TraitInfo<PwBriefingInfo>(), () =>
			{
				if (alone)
					world.SetPauseState(wasPaused);

				briefing.Close();
				world.WorldActor.TraitOrDefault<PwRaceMusic>()?.EndBriefing();
			});
			void Show()
			{
				world.WorldActor.TraitOrDefault<PwRaceMusic>()?.BeginBriefing(world);
				Ui.Root.AddChild(widget);
			}

			Game.RunAfterTick(() =>
			{
				var folder = Path.GetFileName(world.Map.Package?.Name.TrimEnd('/', '\\'));
				if (!alone || !PwIntroWidget.TryPlayOpening(folder, Show))
					Show();
			});
		}
	}
}
