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
using OpenRA.Mods.Common.Widgets;
using OpenRA.Network;
using OpenRA.Widgets;

namespace OpenRA.Mods.Pw.Widgets.Logic
{
	// Presets use the regular lobby orders, so the server still enforces map locks.
	public sealed class PwGameTypeLogic : ChromeLogic
	{
		static readonly string[] Modes = { "melee", "rank", "map", "observe", "sides" };
		readonly OrderManager orders;
		string selected = "melee";
		string mapId;
		readonly Widget playerList;
		readonly Func<bool> showObservers;

		[ObjectCreator.UseCtor]
		public PwGameTypeLogic(Widget widget, OrderManager orderManager, bool skirmishMode)
		{
			if (!skirmishMode)
				return;

			orders = orderManager;
			playerList = widget.Get("LOBBY_PLAYERS");
			showObservers = () => selected == "observe";
			var button = widget.Get<DropDownButtonWidget>("GAME_TYPE");
			button.IsVisible = widget.Get("GAME_TYPE_LABEL").IsVisible = () => true;
			button.IsDisabled = () => orders.LocalClient?.IsAdmin != true || orders.LobbyInfo.Slots.Count == 0;
			button.GetText = () => FluentProvider.GetMessage("pw-type-" + selected);
			button.OnMouseDown = _ => button.ShowDropDown("LABEL_DROPDOWN_TEMPLATE", 180, Modes, Setup);

			// Offline Rank is selectable. The original reports the missing server on Create Game.
			var start = widget.Get<ButtonWidget>("START_GAME_BUTTON");
			var normalStart = start.OnClick;
			var disabled = start.IsDisabled;
			start.IsDisabled = () => selected == "rank" ? button.IsDisabled() : disabled();
			start.OnClick = () =>
			{
				if (selected == "rank")
					ConfirmationDialogs.ButtonPrompt(Game.ModData, "pw-type-rank", "pw-type-no-rank",
						onConfirm: () => { }, confirmText: "button-container-ok");
				else
					normalStart();
			};
		}

		public override void Tick()
		{
			if (orders?.LocalClient?.IsAdmin != true)
				return;

			if (mapId != orders.LobbyInfo.GlobalSettings.Map)
			{
				mapId = orders.LobbyInfo.GlobalSettings.Map;
				selected = orders.LocalClient.IsObserver ? "observe" : "melee";
				orders.IssueOrder(Order.Command($"allow_spectators {showObservers()}"));
			}

			// LobbyLogic recreates this row when the set of players changes.
			var row = playerList.GetOrNull("TEMPLATE_NEW_SPECTATOR");
			if (row != null)
				row.IsVisible = showObservers;
		}

		ScrollItemWidget Setup(string mode, ScrollItemWidget template)
		{
			var item = ScrollItemWidget.Setup(template, () => selected == mode, () => Apply(mode));
			item.Get<LabelWidget>("LABEL").GetText = () => FluentProvider.GetMessage("pw-type-" + mode);
			return item;
		}

		void Apply(string mode)
		{
			var lobby = orders.LobbyInfo;
			var local = orders.LocalClient;
			var map = Game.ModData.MapCache[lobby.GlobalSettings.Map];
			if (local == null || !local.IsAdmin || map.Status != MapStatus.Available)
				return;

			if (mode == "rank")
			{
				selected = mode;
				return;
			}

			void Issue(string text) => orders.IssueOrder(Order.Command(text));

			var players = lobby.Slots.Keys.Select(k => (Slot: k, Client: lobby.ClientInSlot(k)))
				.Where(p => p.Client != null).ToArray();
			var spawns = Enumerable.Range(1, map.SpawnPoints.Length)
				.Where(i => !lobby.DisabledSpawnPoints.Contains(i)).OrderBy(i => map.SpawnPoints[i - 1].Y)
				.ThenBy(i => map.SpawnPoints[i - 1].X).ToArray();
			if (mode == "sides" && (players.Length > spawns.Length || players.Any(p => lobby.Slots[p.Slot].LockSpawn || lobby.Slots[p.Slot].LockTeam)))
				return;

			// Melee Observer opens spectator slots while retaining both contestants.
			Issue($"allow_spectators {mode == "observe"}");
			if (mode == "map")
				Issue("reset_options");

			foreach (var (key, client) in players)
				if (!lobby.Slots[key].LockSpawn)
					Issue($"spawn {client.Index} 0");

			var split = (players.Length + 1) / 2;
			for (var i = 0; i < players.Length; i++)
			{
				var (key, client) = players[i];
				var original = map.Players.Players[key];
				var team = mode == "sides" ? (i < split ? 1 : 2) : mode == "map" ? original.Team : 0;
				var spawn = mode == "sides" ? spawns[i < split ? i : spawns.Length - players.Length + i] : mode == "map" ? original.Spawn : 0;
				if (!lobby.Slots[key].LockTeam)
					Issue($"team {client.Index} {team}");
				if (spawn != 0 && !lobby.Slots[key].LockSpawn)
					Issue($"spawn {client.Index} {spawn}");
			}

			selected = mode;
		}
	}
}
