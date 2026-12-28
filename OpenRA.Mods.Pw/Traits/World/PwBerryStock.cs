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
using System.Globalization;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.World)]
	[Desc("Adds a lobby option to override the starting stock of every berry bush.")]
	public class PwBerryStockInfo : TraitInfo, ILobbyOptions
	{
		const string OptionId = "berrybushamount";
		const string MapDefault = "map";

		[FluentReference]
		const string Label = "dropdown-berry-bush-amount.label";

		[FluentReference]
		const string Description = "dropdown-berry-bush-amount.description";

		[FluentReference]
		const string MapDefaultLabel = "dropdown-berry-bush-amount.map-default";

		[Desc("The option's value until the lobby changes it: map (each bush its own stock) or one of the amounts.")]
		public readonly string Default = MapDefault;

		static readonly Dictionary<string, string> MissionChoices = BuildChoices("0");
		static readonly Dictionary<string, string> LobbyChoices = BuildChoices("1000");

		static Dictionary<string, string> BuildChoices(string minimum) => new()
		{
			{ MapDefault, MapDefaultLabel },
			{ minimum, minimum },
			{ "4000", "4000" },
			{ "8000", "8000" },
			{ "12000", "12000" },
			{ "16000", "16000" },
			{ "20000", "20000" },
		};

		static Dictionary<string, string> Choices(MapVisibility visibility) =>
			visibility.HasFlag(MapVisibility.MissionSelector) ? MissionChoices : LobbyChoices;

		IEnumerable<LobbyOption> ILobbyOptions.LobbyOptions(MapPreview map)
		{
			yield return new LobbyOption(map, OptionId, Label, Description, true, 0, Choices(map.Visibility), Default, false);
		}

		public override object Create(ActorInitializer init)
		{
			var world = init.Self.World;
			var choice = world.LobbyInfo.GlobalSettings.OptionOrDefault(OptionId, Default);
			// Older campaigns recorded the lobby minimum before missions offered zero.
			var legacy = choice == "1000" && (world.IsLoadingGameSave || world.IsReplay);
			var allowed = legacy || Choices(world.Map.Visibility).ContainsKey(choice);
			var amount = allowed && int.TryParse(choice, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
				? value : (int?)null;
			return new PwBerryStock(amount);
		}
	}

	public class PwBerryStock(int? amount)
	{
		public readonly int? Amount = amount;
	}
}
