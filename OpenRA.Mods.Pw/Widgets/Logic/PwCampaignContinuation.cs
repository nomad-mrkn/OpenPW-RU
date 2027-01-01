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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Pw.ServerTraits;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Network;
using OpenRA.Traits;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	internal static class PwCampaignContinuation
	{
		// A UI reset can remove a movie without invoking its continuation.
		static WeakReference<World> pending;

		static bool Pending(World world) => pending != null && pending.TryGetTarget(out var target) && target == world;

		internal static void ShowIngameMenu(World world)
		{
			if (Ui.Root.GetOrNull("MENU_ROOT")?.Children.Count == 0 &&
				Ui.Root.GetOrNull<MenuButtonWidget>("OPTIONS_BUTTON")?.OnClick is { } openMenu)
				Sync.RunUnsynced(world, openMenu);
		}

		// A cached preview can outlive the installed content. Check the same mount as the campaign installer.
		static bool Available(MapPreview map)
		{
			if (map.Status != MapStatus.Available || map.Path == null || map.Visibility != MapVisibility.MissionSelector ||
				map.Categories is not ["Campaign"] || Game.ModData.MapCache.GetUpdatedMap(map.Uid) != map.Uid)
				return false;

			var folder = Path.GetFileName(map.Path.TrimEnd('/', '\\'));
			var root = $"content|maps/{folder}/";
			var files = Game.ModData.DefaultFileSystem;
			return files.Exists(root + "map.yaml") && files.Exists(root + "map.bin") && files.Exists(root + "map.ftl") &&
				files.Exists(root + "terrain.bin") && files.Exists(root + "mission.lua");
		}

		// Stock increments the zero-based active selector on victory only, then looks up a movie
		// on both outcomes. A loss in VII therefore plays the VI movie before the retry.
		static (string Destination, string Movie) Route(World world, string race, int number)
		{
			var active = world.WorldActor.Info.TraitInfoOrDefault<PwBriefingInfo>()?.ActiveStage ?? 0;
			var stage = active is >= 1 and <= 12 ? active : number;
			var selector = world.LocalPlayer.WinState == WinState.Won ? stage : stage - 1;
			return (selector == 12 ? null : PwCampaignProgress.Folder(race, selector + 1),
				selector is 6 or 12 ? PwCampaignProgress.Folder(race, selector) : null);
		}

		static void OpenSinglePlayer()
		{
			// Direct launches can reach the finale before first-run setup. Each prompt closes
			// itself and opens the next prompt or resets the menu to Main in its click handler.
			if (Ui.CurrentWindow() is { Id: "MAINMENU_INTRODUCTION_PROMPT" or "MAINMENU_SYSTEM_INFO_PROMPT" } prompt)
				prompt.Get<ButtonWidget>("CONTINUE_BUTTON").OnClick += OpenSinglePlayer;
			else
				Ui.Root.GetOrNull<ButtonWidget>("SINGLEPLAYER_BUTTON")?.OnClick();
		}

		internal static bool TryContinue(World world)
		{
			if (world == null || Pending(world) || world.Type != WorldType.Regular || !world.IsGameOver ||
				world.IsReplay || world.IsLoadingGameSave || !PwPrivateCheatSession.IsPrivateGame(world) ||
				world.LobbyInfo.NonBotClients.Count() != 1 || world.LocalPlayer is not { IsBot: false, NonCombatant: false } player ||
				player.WinState is not (WinState.Won or WinState.Lost) || !PwCampaignProgress.IsCampaign(world.Map))
				return false;

			var maps = Game.ModData.MapCache;
			var current = maps[world.Map.Uid];
			if (!Available(current) || world.Map.Package?.Name != current.Path)
				return false;

			var path = current.Path.TrimEnd('/', '\\');
			var folder = Path.GetFileName(path);
			var parts = folder.Split('-');
			if (parts.Length != 2 || parts[0] is not ("primitive" or "elf" or "tyrano" or "demon") ||
				!Exts.TryParseInt32Invariant(parts[1], out var number) || number is < 1 or > 12 ||
				folder != PwCampaignProgress.Folder(parts[0], number))
				return false;

			var retry = player.WinState == WinState.Lost;
			if (!retry && !PwCampaignProgress.HasWon(folder))
				return false;

			var (destination, movie) = Route(world, parts[0], number);
			var restart = destination == folder;
			MapPreview next = null;
			var orders = new List<Order>();
			if (!restart && destination != null)
			{
				var target = path[..^folder.Length] + destination;
				next = maps.FirstOrDefault(m => m.Status == MapStatus.Available && m.Path?.TrimEnd('/', '\\') == target);
				if (next == null || !Available(next) || next.PlayerActorInfo == null || next.WorldActorInfo == null)
					return false;

				// Carry only choices that the destination mission exposes and accepts.
				var options = next.PlayerActorInfo.TraitInfos<ILobbyOptions>().Concat(next.WorldActorInfo.TraitInfos<ILobbyOptions>());
				foreach (var option in options.SelectMany(t => t.LobbyOptions(next)))
					if (option.IsVisible && !option.IsLocked && world.LobbyInfo.GlobalSettings.LobbyOptions.TryGetValue(option.Id, out var old)
						&& old.Value != null && option.Values.ContainsKey(old.Value))
						orders.Add(Order.Command($"option {option.Id} {old.Value}"));

				orders.Add(Order.Command($"state {Session.ClientState.Ready}"));
			}

			bool CanLeave()
			{
				if (!Pending(world) || world.Disposing || !PwPrivateCheatSession.IsPrivateGame(world))
					return false;

				if (world.IsGameOver && player.WinState == (retry ? WinState.Lost : WinState.Won)
					&& Available(current) && (next == null || Available(next)))
					return true;

				pending = null;
				ShowIngameMenu(world);
				return false;
			}

			void Leave()
			{
				pending = null;
				if (restart)
				{
					Game.RestartGame();
					return;
				}

				Game.Disconnect();
				Ui.ResetAll();
				if (next == null)
				{
					Game.LoadShellMap();
					OpenSinglePlayer();
				}
				else
					Game.CreateAndStartLocalServer(next.Uid, orders);
			}

			void AfterMovie()
			{
				// A finale can run for over two minutes. Check the world and both maps again.
				if (CanLeave())
					Leave();
			}

			pending = new WeakReference<World>(world);
			Game.RunAfterTick(() =>
			{
				if (!CanLeave())
					return;

				// Stop() alone restarts the background track during the loading screen.
				var playlist = world.WorldActor.Trait<MusicPlaylist>();
				playlist.SetBackgroundMusic(null);
				playlist.Stop();
				Game.Sound.StopAudio();
				if (movie == null || !PwIntroWidget.TryPlayCampaign(movie, AfterMovie))
					Leave();
			});

			return true;
		}
	}
}
