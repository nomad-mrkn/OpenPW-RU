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

using System.Collections.Concurrent;
using System.Linq;
using OpenRA.Network;
using OpenRA.Server;

namespace OpenRA.Mods.Pw.ServerTraits
{
	public sealed class PwPrivateCheatSession : ServerTrait, INotifyServerStart, INotifyServerShutdown, INotifySyncLobbyInfo
	{
		const string PrivateSessionOption = "pw-private-cheat-session";

		// Local campaigns and skirmishes use the same network connection type as multiplayer.
		// Register only endpoints owned by this process's private servers.
		static readonly ConcurrentDictionary<string, byte> PrivateEndpoints = new();
		string endpoint;

		void INotifyServerStart.ServerStarted(Server.Server server)
		{
			if (server.IsMultiplayer)
				return;

			endpoint = server.GetEndpointForLocalConnection().ToString();
			PrivateEndpoints.TryAdd(endpoint, 0);
		}

		void INotifyServerShutdown.ServerShutdown(Server.Server server)
		{
			if (endpoint != null)
				PrivateEndpoints.TryRemove(endpoint, out _);
		}

		void INotifySyncLobbyInfo.LobbyInfoSynced(Server.Server server)
		{
			if (server.IsMultiplayer)
				return;

			// Save loading replaces the lobby settings. Keep the existing cutoff for a private save,
			// or enable cheats only after the recorded orders of an older or multiplayer save.
			server.LobbyInfo.GlobalSettings.LobbyOptions.TryAdd(PrivateSessionOption, new Session.LobbyOptionState
			{
				Value = (server.GameSave?.LastOrdersFrame ?? 0).ToStringInvariant(),
				IsLocked = true,
			});
		}

		internal static bool IsPrivateGame(World world) =>
			Game.IsCurrentWorld(world) && CurrentServerSettings.Target is { } target
				&& PrivateEndpoints.ContainsKey(target.ToString());

		internal static bool AllowsCheats(World world)
		{
			var cutoff = world.LobbyInfo.GlobalSettings.OptionOrDefault(PrivateSessionOption, null);
			return world.Type == WorldType.Regular && world.LobbyInfo.NonBotClients.Count() == 1
				&& Exts.TryParseInt32Invariant(cutoff, out var lastIneligibleFrame) && Game.NetFrameNumber > lastIneligibleFrame
				&& (world.IsReplay || IsPrivateGame(world));
		}
	}
}
