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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OpenRA.FileFormats;
using OpenRA.Graphics;

namespace OpenRA.Mods.Pw.AssetInstaller
{
	// The campaign scenarios of JW2_06.TRC (docs/formats/campaign.md), each into maps/<folder>/ of the content folder: the
	// map as Maps.cs converts it, every placed unit and building with its owner, the players, the briefing, the
	// narration MP3s, and mission.lua with the scenario script (players, teams, locations, triggers), which
	// mods/pw/scripts/campaign.lua runs. The missions are listed in missions/pw.yaml of the content folder: the
	// mission browser shows that group header in the source edition's own words.
	public static class Campaign
	{
		const int Players = 8;
		const int Wildlife = 8;

		// P_SCRIP is loaded to 0x8ec420 (docs/formats/campaign.md); the code addresses its parts absolutely.
		const int ScriptBase = 0x8ec420;
		const int TriggerSize = 0x1c4a;
		const int Teams = 32;
		const int TeamsAt = 0x924d68 - ScriptBase;
		const int TeamSize = 0x9c;
		const int Locations = 100;
		const int LocationsAt = 0x928a58 - ScriptBase;
		const int LocationSize = 0x50;
		const int MoreTriggersAt = 0x92a99c - ScriptBase;

		// Action 1, a transmission: shown for (text length / 2 + 80) ticks (FUN_00405170 case 1).
		const int TransmissionAction = 1;
		const int ObjectivesAction = 13;
		const int ChangeTypeAction = 19;

		// P_PLAYE +0xa4: each player's race (0 Primitive, 1 Elf, 2 Tyrano, 3 Demon).
		static readonly string[] RaceNames = { "primitive", "elf", "tyrano", "demon" };

		// The scenarios converted so far: prefix (race letter and number, as the archive names them) and map folder.
		static readonly (string Prefix, string Folder)[] Missions =
		{
			("P01", "primitive-01"),
			("P02", "primitive-02"),
			("P03", "primitive-03"),
			("P04", "primitive-04"),
			("P05", "primitive-05"),
			("P06", "primitive-06"),
			("P07", "primitive-07"),
			("P08", "primitive-08"),
			("P09", "primitive-09"),
			("P10", "primitive-10"),
			("P11", "primitive-11"),
			("P12", "primitive-12"),
			("E01", "elf-01"),
			("E02", "elf-02"),
			("E03", "elf-03"),
			("E04", "elf-04"),
			("E05", "elf-05"),
			("E06", "elf-06"),
			("E07", "elf-07"),
			("E08", "elf-08"),
			("E09", "elf-09"),
			("E10", "elf-10"),
			("E11", "elf-11"),
			("E12", "elf-12"),
			("D01", "demon-01"),
			("D02", "demon-02"),
			("D03", "demon-03"),
			("D04", "demon-04"),
			("D05", "demon-05"),
			("D06", "demon-06"),
			("D07", "demon-07"),
			("D08", "demon-08"),
			("D09", "demon-09"),
			("D10", "demon-10"),
			("D11", "demon-11"),
			("D12", "demon-12"),
			("T01", "tyrano-01"),
			("T02", "tyrano-02"),
			("T03", "tyrano-03"),
			("T04", "tyrano-04"),
			("T05", "tyrano-05"),
			("T06", "tyrano-06"),
			("T07", "tyrano-07"),
			("T08", "tyrano-08"),
			("T09", "tyrano-09"),
			("T10", "tyrano-10"),
			("T11", "tyrano-11"),
			("T12", "tyrano-12"),
		};

		// Unit types the mod has no actor for yet: Alien4 (.chr 164, which no scenario places).
		static readonly HashSet<int> Unsupported = [164];

		// The races as the Russian edition's scenario headings name them (JW2_06.TRC: «Первобытные Этап 1» P01,
		// «Эльфы Этап 1» E01, «Тиранос Этап 1» T01, «Демоны Этап 1» D01). The English edition's headings have no race
		// name of their own; those conversions keep titling the race with its id.
		static readonly Dictionary<string, string> RaceTitles = new()
		{
			{ "primitive", "Первобытные" },
			{ "elf", "Эльфы" },
			{ "tyrano", "Тиранос" },
			{ "demon", "Демоны" },
		};

		static readonly string[] Colors = { "E02020", "2050E0", "20C020", "E0C020", "20C0C0", "C020C0", "E08020", "A0A0A0" };

		internal static int OwnerSlot(string mapColor) => Array.IndexOf(Colors, mapColor);

		public static void Export(InstallContext c)
		{
			var archive = c.Game.Archive("Jw2_06.trc");
			var image = Maps.ImageNames(c);
			var scenarios = Scenarios(archive);
			Encoding textEncoding = null;
			Dictionary<string, byte[]> alternate = null;
			var russian = false;
			foreach (var (prefix, folder) in Missions)
			{
				if (!scenarios.TryGetValue(prefix, out var entries))
				{
					c.Warnings.Add($"campaign: no scenario {prefix} in JW2_06.TRC");
					continue;
				}

				var scenario = ReadSection(archive, entries, prefix, "P_SCENA");
				var act = BitConverter.ToInt32(scenario, 0);
				if (act < 0 || act >= 12)
					throw new InvalidDataException($"campaign {folder}: invalid narration act {act}");

				// The request supplies the briefing. Its selector then chooses the physical
				// map, script and recap. In both retail editions Elf IX loads Elf XII.
				var active = $"{prefix[0]}{act + 1:D2}";
				if (!scenarios.TryGetValue(active, out var physical))
					throw new InvalidDataException($"campaign {folder}: missing active scenario {active}");

				byte[] Section(string name) => ReadSection(archive, physical, active, name);
				if (textEncoding == null)
				{
					textEncoding = CampaignTextEncoding(scenario);
					russian = textEncoding.CodePage == 1251;
					if (!BriefingFont.Export(c, russian))
						BriefingFont.RemoveGenerated(c, russian);

					alternate = AlternateRecaps(c, russian);
					if (alternate == null || alternate.Count == 0 || !BriefingFont.Export(c, !russian, c.RecapSource))
						BriefingFont.RemoveGenerated(c, !russian);
				}

				ExportMission(c, prefix, active, folder, Section, image, scenario, textEncoding,
					alternate?.GetValueOrDefault(active));
				ExportNarration(c, archive, folder, active);
			}

			// The mission browser's campaign group, under the race's name in the source edition's own words.
			c.WriteText("missions/pw.yaml", MissionsYaml(russian));
		}

		static byte[] ReadSection(TrcArchive archive, List<TrcArchive.Entry> entries, string prefix, string name)
		{
			var entry = entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
			if (entry.Name == null && name == $"{prefix}_1.JPG")
				return [];

			if (entry.Name == null)
				throw new FileNotFoundException($"campaign {prefix}: no {name} section");

			return archive.Read(entry.Index);
		}

		static Dictionary<string, byte[]> AlternateRecaps(InstallContext c, bool russian)
		{
			if (c.RecapSource == null)
				return null;

			var archive = c.RecapSource.Archive("Jw2_06.trc");
			var recaps = new Dictionary<string, byte[]>();
			foreach (var (key, entries) in Scenarios(archive))
			{
				var record = ReadSection(archive, entries, key, "P_SCENA");
				if (record.Length < 0x2808 || (CampaignTextEncoding(record).CodePage == 1251) == russian ||
					BitConverter.ToInt32(record, 0) + 1 != int.Parse(key[1..], CultureInfo.InvariantCulture))
					continue;

				recaps[key] = record;
			}

			if (recaps.Count == 0)
				c.Warnings.Add("campaign: no matching recaps in the other language");

			return recaps;
		}

		// The archive holds the scenarios one after another, each starting with its <prefix>_S.MP3 narration.
		static Dictionary<string, List<TrcArchive.Entry>> Scenarios(TrcArchive archive)
		{
			var scenarios = new Dictionary<string, List<TrcArchive.Entry>>();
			List<TrcArchive.Entry> current = null;
			foreach (var e in archive.Entries)
			{
				if (Regex.IsMatch(e.Name, @"^[A-Z]\d\d_S\.MP3$", RegexOptions.IgnoreCase))
					scenarios[e.Name[..3].ToUpperInvariant()] = current = [];

				current?.Add(e);
			}

			return scenarios;
		}

		static readonly int[] NarrationBitRates = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
		static readonly int[] NarrationMpeg2BitRates = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
		static readonly int[] NarrationSampleRates = [44100, 48000, 32000];

		static int NarrationFrameSize(ReadOnlySpan<byte> data)
		{
			// Raw Layer III without CRC: MPEG-1 for most tracks and MPEG-2 for the E02 ending.
			if (data.Length < 4 || data[0] != 0xff || data[1] is not (0xfb or 0xf3))
				return 0;

			var bitRate = data[2] >> 4;
			var sampleRate = (data[2] >> 2) & 3;
			if (bitRate == 0 || bitRate == 15 || sampleRate == 3 || (data[3] & 3) == 2)
				return 0;

			// MPEG-2 halves both the samples per frame and the sample rate.
			var rates = data[1] == 0xf3 ? NarrationMpeg2BitRates : NarrationBitRates;
			var size = 144000 * rates[bitRate] / NarrationSampleRates[sampleRate] + ((data[2] >> 1) & 1);
			return size <= data.Length ? size : 0;
		}

		static byte[] NormalizeNarration(byte[] data, string name)
		{
			// Some RU entries begin with a zero-filled 417-byte frame slot inside the TRC payload.
			const int PrefixSize = 417;
			var offset = data.Length >= PrefixSize && !data.AsSpan(0, PrefixSize).ContainsAnyExcept((byte)0) ? PrefixSize : 0;
			var mp3 = data.AsSpan(offset);
			var firstFrame = NarrationFrameSize(mp3);

			// Confirm the following frame boundary before discarding the slot.
			if (firstFrame == 0 || (offset != 0 && (mp3[1] != 0xfb || NarrationFrameSize(mp3[firstFrame..]) == 0)))
				throw new InvalidDataException($"campaign: {name} has no valid MP3 frame at the expected boundary");

			return offset == 0 ? data : mp3.ToArray();
		}

		static void ExportNarration(InstallContext c, TrcArchive archive, string folder, string activePrefix)
		{
			var introName = $"{activePrefix}_S.MP3";
			var outroName = $"{activePrefix}_E.MP3";
			var intro = NormalizeNarration(archive.Read(introName), introName);
			var outro = NormalizeNarration(archive.Read(outroName), outroName);
			c.WriteFile($"maps/{folder}/intro.mp3", intro);
			c.WriteFile($"maps/{folder}/outro.mp3", outro);
		}

		// Pw.exe loads the saved scoreboard, including points for actors no longer on the map.
		// All 48 stock missions start with zero losses, kills, razings and berries.
		static void ExportStartingScores(InstallContext c, string folder, byte[] header, byte[] playe, Dictionary<int, string> names, int count)
		{
			var scorePath = $"maps/{folder}/campaign-score.txt";
			var orderPath = $"maps/{folder}/campaign-order.txt";
			if (header.Length < 0x1674 + 4 * Players || playe.Length < 0x234 + 4 * Players)
			{
				// A shorter JW2 must not inherit another installation's starting scores.
				c.RemoveGenerated(scorePath);
				c.RemoveGenerated(orderPath);
				return;
			}

			var scores = new StringBuilder();
			var order = new StringBuilder();
			order.Append(CultureInfo.InvariantCulture, $"{count}\n");
			for (var slot = 0; slot < Players; slot++)
			{
				uint Field(int offset) => BitConverter.ToUInt32(header, offset + 4 * slot);
				var points = (long)Field(0x15d4) + Field(0x15f4) + Field(0x1654) + Field(0x1674);
				var alliance = BitConverter.ToUInt32(playe, 0x234 + 4 * slot);
				if (names.TryGetValue(slot, out var name))
					scores.Append(CultureInfo.InvariantCulture, $"{name} {Field(0x1454)} {Field(0x1474)} {points} {alliance}\n");

				// Preserve all eight slots for validation. Empty slots inside the scenario limit can break a tie.
				order.Append(CultureInfo.InvariantCulture, $"{name ?? "-"} {points} {alliance}\n");
			}

			c.WriteText(scorePath, scores.ToString());
			if (count is >= 1 and <= Players)
				c.WriteText(orderPath, order.ToString());
			else
			{
				c.Warnings.Add($"campaign {folder}: invalid scoreboard slot count {count}, using player order");
				c.RemoveGenerated(orderPath);
			}
		}

		static (string Text, int? TrailingLines) Recap(string text)
		{
			var lines = text.Replace("\r\n", "\n").Split('\n')
				.Where(line => !line.TrimStart().StartsWith('#')).ToArray();
			var end = Array.FindIndex(lines, line => line.Trim() == "@");
			if (end < 0)
				return (string.Join('\n', lines).TrimEnd(), null);

			// Fluent discards empty lines at the end. The recap uses them to stop the crawl.
			var count = end;
			while (count > 0 && string.IsNullOrWhiteSpace(lines[count - 1]))
				count--;

			return (string.Join('\n', lines, 0, count).TrimEnd(), end - count);
		}

		static void AppendRecap(StringBuilder messages, string suffix, string header, (string Text, int? TrailingLines) recap)
		{
			AppendMessage(messages, "pw-recap-header" + suffix, header.TrimEnd());
			AppendMessage(messages, "pw-recap-story" + suffix, recap.Text);
			if (recap.TrailingLines is int lines)
				AppendMessage(messages, "pw-recap-trailing-lines" + suffix, lines.ToString(CultureInfo.InvariantCulture));
		}

		static void ExportMission(InstallContext c, string prefix, string active, string folder, Func<string, byte[]> section,
			Func<int, string> image, byte[] scenario, Encoding textEncoding, byte[] alternate)
		{
			var map = Maps.Read(section);
			var playe = section("P_PLAYE");
			var availability = section("P_UB");
			var script = section("P_SCRIP");

			var headerData = section("JW2");
			var all = Maps.PlacedUnits(section("OBC"), headerData, image);
			var units = all.Where(u => !Unsupported.Contains(u.Type) && u.Owner >= 0 && u.Owner <= Wildlife).ToList();
			if (units.Count < all.Count)
				c.Warnings.Add($"campaign {prefix}: left out {all.Count - units.Count} units of types the mod does not have yet");

			// The players: the local one (P_PLAYE +0), every one that owns something, and every player a trigger can
			// address (E02's action 19 hands units to player 2, who starts with none). The race is P_PLAYE +0xa4.
			var human = BitConverter.ToInt32(playe, 0);
			if (human < 0 || human >= Players)
				throw new InvalidDataException($"campaign {prefix}: invalid local player {human}");

			var owners = units.Where(u => u.Owner < Players).Select(u => u.Owner)
				.Concat(ReferencedPlayers(script)).Append(human).Distinct().Order().ToList();
			var races = owners.ToDictionary(o => o, o =>
			{
				var race = BitConverter.ToInt32(playe, 0xa4 + 4 * o);
				if (race < 0 || race >= RaceNames.Length)
					throw new InvalidDataException($"campaign {prefix}: invalid race {race} for player {o}");

				return RaceNames[race];
			});
			var names = new Dictionary<int, string>();
			foreach (var o in owners)
			{
				var name = char.ToUpperInvariant(races[o][0]) + races[o][1..];
				names[o] = names.ContainsValue(name) ? $"{name}{o}" : name;
			}

			names[Wildlife] = "Creeps";
			var physical = active == prefix ? scenario : section("P_SCENA");
			ExportStartingScores(c, folder, headerData, playe, names, BitConverter.ToInt32(physical, 4));

			// Alliances: P_PLAYE 0x234, a bit mask per player.
			bool Allied(int a, int b) => a != b && (BitConverter.ToInt32(playe, 0x234 + 4 * a) & (1 << b)) != 0;

			// The header's fields: the English edition labels them "Title"/"Objective", the Russian one
			// «Название»/«Цель» or «Цели» (docs/formats/campaign.md). The matched label stays with the briefing.
			var header = Text(scenario, 8, 0x800, textEncoding);
			var (titleLabel, title) = Field(header, "Title", "Название");
			title ??= prefix;
			var (objectiveLabel, objective) = Field(header, "Objective", "Цель", "Цели");
			objective ??= title;
			var number = int.Parse(prefix[1..], CultureInfo.InvariantCulture);
			var race = races[human];
			var raceTitle = titleLabel == "Название" && RaceTitles.TryGetValue(race, out var raceName) ? raceName
				: char.ToUpperInvariant(race[0]) + race[1..];
			var introText = Text(scenario, 0x808, 0x1000, textEncoding);
			var briefingHeader = $"{Lines(header).FirstOrDefault()}\n{titleLabel ?? "Title"}: {title}\n{objectiveLabel ?? "Objective"}: {objective}".TrimStart('\n');
			var recapHeader = Text(physical, 8, 0x800, textEncoding);
			var recap = Recap(Text(physical, 0x1808, 0x1000, textEncoding));
			var ending = Story(recap.Text);

			var s = new StringBuilder(Maps.Header(map, $"{raceTitle} {number}: {title}", "Wizard Soft", "MissionSelector", "Campaign"));

			// The mission's text is in its map.ftl, as the engine's missions keep theirs: the briefing of the in-game menu
			// (MissionData Briefing; a YAML value can't hold line breaks, and the engine shows "\n" as it is), and what
			// mission.lua shows (its objective, ending and transmissions, by key: the engine loads Lua scripts without
			// UTF-8, so text in them loses every character outside ASCII; a Fluent file keeps it, and can be translated).
			s.Append("FluentMessages: map.ftl\n\n");
			var messages = BriefingFtl(prefix, briefingHeader, StoryParagraphs(introText));
			// The recap retains the location, indentation and hard line breaks that the
			// objectives panel and the script's paragraph-oriented fallback omit.
			if (ending.Length > 0)
			{
				AppendRecap(messages, "", recapHeader, recap);
				if (alternate != null)
				{
					var encoding = CampaignTextEncoding(alternate);
					var other = Recap(Text(alternate, 0x1808, 0x1000, encoding));
					if (Story(other.Text).Length > 0)
						AppendRecap(messages, encoding.CodePage == 1251 ? "-ru" : "-en", Text(alternate, 8, 0x800, encoding), other);
				}
			}

			s.Append("Players:\n");
			s.Append("\tPlayerReference@Neutral:\n\t\tName: Neutral\n\t\tOwnsWorld: True\n\t\tNonCombatant: True\n\t\tFaction: Random\n");
			s.Append("\tPlayerReference@Creeps:\n\t\tName: Creeps\n\t\tNonCombatant: True\n\t\tFaction: Random\n");
			s.Append(CultureInfo.InvariantCulture, $"\t\tEnemies: {string.Join(", ", owners.Select(o => names[o]))}\n");
			foreach (var o in owners)
			{
				s.Append(CultureInfo.InvariantCulture, $"\tPlayerReference@{names[o]}:\n\t\tName: {names[o]}\n");
				if (o == human)
					s.Append("\t\tPlayable: True\n\t\tAllowBots: False\n\t\tRequired: True\n\t\tLockSpawn: True\n\t\tLockTeam: True\n\t\tLockColor: True\n");
				else
					s.Append("\t\tBot: campaign\n");

				s.Append(CultureInfo.InvariantCulture, $"\t\tFaction: {races[o]}\n\t\tLockFaction: True\n\t\tColor: {Colors[o]}\n");
				var allies = owners.Where(x => Allied(o, x)).Select(x => names[x]).ToList();
				if (allies.Count > 0)
					s.Append(CultureInfo.InvariantCulture, $"\t\tAllies: {string.Join(", ", allies)}\n");

				s.Append(CultureInfo.InvariantCulture,
					$"\t\tEnemies: {string.Join(", ", owners.Where(x => x != o && !Allied(o, x)).Select(x => names[x]).Append("Creeps"))}\n");
			}

			// The camera starts over the human's units, where the one spawn point is (the engine wants one per playable
			// player; the units are all placed, SpawnStartingUnits is off).
			var humanUnits = units.Where(u => u.Owner == human).ToList();
			var camera = humanUnits.Count > 0
				? (X: (int)humanUnits.Average(u => u.X), Y: (int)humanUnits.Average(u => u.Y))
				: (X: map.Width / 2, Y: map.Height / 2);

			s.Append("\nActors:\n");
			s.Append(CultureInfo.InvariantCulture, $"\tSpawn0: mpspawn\n\t\tOwner: Neutral\n\t\tLocation: {camera.X},{camera.Y}\n");
			Maps.AppendObjects(s, map);
			var types = c.Game.Archive("Jw2_09.trc");
			foreach (var u in units)
			{
				s.Append(CultureInfo.InvariantCulture, $"\tUnit{u.Slot}: {u.Actor}\n\t\tOwner: {names[u.Owner]}\n\t\tLocation: {u.X},{u.Y}\n");
				if (u.Type < 96 || u.Type >= 160)
					s.Append(CultureInfo.InvariantCulture, $"\t\tFacing: {u.Facing}\n");

				if (u.Type == 0 && u.Placement is { } worker)
					s.Append(CultureInfo.InvariantCulture, $"\t\tPwWorkerPlacement:\n\t\t\tPixel: {worker.X},{worker.Y}\n\t\t\tCounter: {worker.Counter}\n");

				AppendStats(s, u, new ChrFile(types.Read(u.Type)).Record);
			}

			var head = headerData.Length >= 0x144c ? BitConverter.ToInt32(headerData, 0x1448) : 0;
			if (head != 0)
				AppendGroundItems(s, map, section("OBI"), head);

			// Unit availability, P_UB: a byte per player and type. A type nobody of its race may build is taken off the build
			// menus.
			var disabled = units.Select(u => u.Type).Concat(Enumerable.Range(0, 160)).Distinct()
				.Where(t => Units.Race(t) != "wild" && image(t) != null
					&& owners.Any(o => races[o] == Units.Race(t))
					&& owners.Where(o => races[o] == Units.Race(t)).All(o => availability[o * 170 + t] == 0))
				.Order().Select(image).ToList();

			// The computer players play their original scripts (JW2_16 <prefix>_<player>.txt) with the campaign AI
			// (rules/campaign-ai.yaml, PwCampaignBotModule): what they train, and how many wait before they attack. The
			// Primitive and Demon scripts number the player with two digits (P01_02.txt), the Elf and Tyrano ones with one
			// (E01_2.txt).
			var scripts = c.Game.Archive("Jw2_16.trc");
			string ScriptName(int player) =>
				scripts.Contains($"{active}_{player:00}.txt") ? $"{active}_{player:00}.txt" : $"{active}_{player}.txt";
			var ai = owners.Where(o => o != human).ToDictionary(o => names[o], o => AiScript(scripts, ScriptName(o), races[o], image));

			s.Append("\nRules: pw|rules/campaign-ai.yaml, pw|rules/campaign.yaml\n");
			s.Append("\tplayer:\n\t\t# The script decides victory and defeat (scripts/campaign.lua).\n\t\t-ConquestVictoryConditions:\n");
			s.Append("\t\tPwCampaignBotModule@campaign:\n");
			AppendPlans(s, "Train", ai, p => p.Train);
			AppendPlans(s, "Settings", ai, p => p.Settings);
			AppendPlans(s, "LaterTrain", ai, p => p.LaterTrain);
			AppendPlans(s, "Later", ai, p => p.Later);
			if (ai.Any(a => a.Value.LaterAfter >= 0))
			{
				s.Append("\t\t\tLaterAfter:\n");
				foreach (var (player, plan) in ai.Where(a => a.Value.LaterAfter >= 0))
					s.Append(CultureInfo.InvariantCulture, $"\t\t\t\t{player}: {plan.LaterAfter}\n");
			}

			// ON_EXCEPT_TRIGGER_TEAM: the player's placed units in the script's teams stay out of its attacks.
			var teamed = TeamSlots(script);
			var kept = ai.Where(a => a.Value.KeepTeams).Select(a => (a.Key, Units: units.Where(u => names[u.Owner] == a.Key && teamed.Contains(u.Slot))
				.Select(u => $"Unit{u.Slot}").ToList())).Where(k => k.Units.Count > 0).ToList();
			if (kept.Count > 0)
			{
				s.Append("\t\t\tKept:\n");
				foreach (var (player, list) in kept)
					s.Append(CultureInfo.InvariantCulture, $"\t\t\t\t{player}: {string.Join(", ", list)}\n");
			}

			s.Append("\tworld:\n\t\t-SpawnStartingUnits:\n\t\tLuaScript:\n\t\t\tScripts: pw|scripts/campaign.lua, mission.lua\n");

			// Every unit counts towards losing, not only the buildings (the short game): some missions start with an army
			// and no base (P07, P09), and would otherwise be lost on the first tick.
			s.Append("\t\tMapOptions:\n\t\t\tShortGameCheckboxEnabled: False\n\t\t\tShortGameCheckboxLocked: True\n\t\t\tShortGameCheckboxVisible: False\n");
			s.Append("\t\tMissionData:\n\t\t\tBriefing: pw-campaign-briefing\n");

			// The illustration replaces the map under one continuous crawl. Continue still starts the mission.
			var story = Pages(introText);
			s.Append(CultureInfo.InvariantCulture,
				$"\t\tPwBriefing:\n\t\t\tHeader: {YamlLine(briefingHeader)}\n");
			s.Append("\t\t\tUseBitmapFont: True\n");
			if (active != prefix)
				s.Append(CultureInfo.InvariantCulture, $"\t\t\tActiveStage: {int.Parse(active[1..], CultureInfo.InvariantCulture)}\n");

			// The briefing also uses this flag to select translations when the source font is missing.
			if (textEncoding.CodePage != 1251)
				s.Append("\t\t\tEnglishBitmapFont: True\n");

			// Keep picture markers separate from the flattened crawl. Changing map.yaml
			// for a presentation choice would invalidate existing saves and replays.
			c.WriteText($"maps/{folder}/briefing-pictures.txt",
				string.Join("\n", story.Select(p => p.Picture.ToString(CultureInfo.InvariantCulture))) + "\n");

			s.Append("\t\t\tPages:\n");
			if (story.Count > 0)
			{
				var text = string.Join("\n\n", story.Select(q => q.Text));
				s.Append(CultureInfo.InvariantCulture, $"\t\t\t\t0: briefing-{story[0].Picture}.png|{YamlLine(text)}\n");
				foreach (var index in new[] { story[0].Picture, 1 }.Distinct())
				{
					var jpg = section($"{active}_{index}.JPG");
					if (jpg.Length <= 1)
						continue;

					// At the top left of a 1024x1024 sheet: textures are a power of two on a side.
					const int Sheet = 1024;
					var (rgba, width, height) = Jpeg.Decode(jpg);
					var sheet = new byte[4 * Sheet * Sheet];
					for (var y = 0; y < Math.Min(height, Sheet); y++)
						Array.Copy(rgba, 4 * y * width, sheet, 4 * y * Sheet, 4 * Math.Min(width, Sheet));

					c.WriteFile($"maps/{folder}/briefing-{index}.png", new Png(sheet, SpriteFrameType.Rgba32, Sheet, Sheet).Save());
				}
			}

			s.Append("\t\tObjectivesPanel:\n\t\t\tPanelName: MISSION_OBJECTIVES\n");
			foreach (var actor in disabled)
				s.Append(CultureInfo.InvariantCulture, $"\t{actor}:\n\t\tBuildable:\n\t\t\tPrerequisites: ~disabled\n");

			// The narrations of the intro and the ending story, as hidden music tracks of the map: music is streamed, a
			// sound would be decoded whole and stall the game. PwRaceMusic and PwCampaignOutro stream these over the score.
			s.Append("\nMusic:\n");
			s.Append("\tintro:\n\t\tTitle: Briefing\n\t\tExtension: mp3\n\t\tHidden: true\n");
			s.Append("\toutro:\n\t\tTitle: Ending\n\t\tExtension: mp3\n\t\tHidden: true\n");

			Maps.WriteTerrain(c, $"maps/{folder}", map);
			c.WriteText($"maps/{folder}/map.yaml", s.ToString());

			var placed = units.Select(u => u.Slot).ToHashSet();
			if (active != prefix)
				objective = Field(recapHeader, "Objective", "Цель", "Цели").Value ?? Field(recapHeader, "Title", "Название").Value ?? active;

			c.WriteText($"maps/{folder}/mission.lua", MissionLua(active, script, names, human, owners, playe, objective, ending,
				camera, placed, image, textEncoding, messages));
			c.WriteText($"maps/{folder}/map.ftl", messages.ToString());
		}

		// OBI offsets are byte links. Free records can still contain complete item data.
		static void AppendGroundItems(StringBuilder s, Maps.Source map, byte[] pool, int head)
		{
			const int Size = 60;
			if (pool.Length != 512 * Size)
				throw new InvalidDataException($"Invalid campaign OBI size {pool.Length}");

			var previous = 0;
			var visited = new HashSet<int>();
			for (var p = head; p != 0; p = BitConverter.ToInt32(pool, p + 0x38))
			{
				if (p < Size || p > pool.Length - Size || p % Size != 0 || !visited.Add(p)
					|| BitConverter.ToInt32(pool, p + 0x34) != previous)
					throw new InvalidDataException($"Invalid campaign OBI link at {p}");

				previous = p;
				var id = BitConverter.ToInt32(pool, p);
				var x = BitConverter.ToInt32(pool, p + 0x24);
				var y = BitConverter.ToInt32(pool, p + 0x28);
				var amount = BitConverter.ToInt32(pool, p + 0x30);
				if (x < 0 || y < 0 || x % 32 != 0 || y % 32 != 0 || x / 32 >= map.Width || y / 32 >= map.Height || amount <= 0)
					throw new InvalidDataException($"Invalid campaign OBI placement at {p}");

				var actor = id switch
				{
					1 => "meat-small",
					3 => "meat-large",
					14 or 16 or 19 => $"story-item-{id}",
					_ => throw new InvalidDataException($"Unsupported campaign OBI item {id} at {p}")
				};

				s.Append(CultureInfo.InvariantCulture, $"\tGround{p / Size}: {actor}\n\t\tOwner: Neutral\n\t\tLocation: {x / 32 + Maps.Border},{y / 32 + Maps.Border}\n");
				if (id <= 4)
					s.Append(CultureInfo.InvariantCulture, $"\t\tPwMeatAmount: {amount}\n");
			}
		}

		// Attack and armour are bonuses over the .chr stats. Keep HP in absolute units so a hit costs
		// the same number of points and a wounded unit can heal back to its own cap.
		static void AppendStats(StringBuilder s, Maps.Placed u, byte[] type)
		{
			if (u.Meat > 0 && BitConverter.ToInt32(type, 0x1c8) != 0)
				s.Append(CultureInfo.InvariantCulture, $"\t\tPwMeatAmount: {u.Meat}\n");

			var attack = u.Attack - BitConverter.ToInt32(type, 0x158);
			var armor = u.Armor - BitConverter.ToInt32(type, 0x15c);
			if (attack != 0 || armor != 0 || u.MaxHp > 0 || u.Level > 0)
			{
				s.Append("\t\tPwStats:\n");
				if (u.Level > 0)
					s.Append(CultureInfo.InvariantCulture, $"\t\t\tLevel: {u.Level}\n");
				if (u.Type != 0 && u.Placement is { } point)
					s.Append(CultureInfo.InvariantCulture, $"\t\t\tPixel: {point.X},{point.Y}\n");
				if (attack != 0)
					s.Append(CultureInfo.InvariantCulture, $"\t\t\tAttack: {attack}\n");
				if (armor != 0)
					s.Append(CultureInfo.InvariantCulture, $"\t\t\tArmor: {armor}\n");
				if (u.MaxHp > 0)
					s.Append(CultureInfo.InvariantCulture, $"\t\t\tMaxHP: {u.MaxHp}\n");
				if (u.MaxHp > 0 && u.Hp > 0 && u.Hp != u.MaxHp)
					s.Append(CultureInfo.InvariantCulture, $"\t\t\tHP: {u.Hp}\n");
			}
		}

		// The unit tiers SET_NO_BASE_UNIT, _MIDDLE_ and _HIGH_ set, by race (Pw.exe tables 0x5476f4, 0x547734, 0x547794).
		static readonly Dictionary<string, Dictionary<string, int[]>> Tiers = new()
		{
			{ "NO_BASE_UNIT", new() { { "primitive", [1, 3] }, { "elf", [17, 19] }, { "tyrano", [33, 34, 36] }, { "demon", [49, 50, 54] } } },
			{ "NO_MIDDLE_UNIT", new() { { "primitive", [2, 4, 7, 6] }, { "elf", [18, 20, 21, 23] }, { "tyrano", [35, 37, 40, 39, 42] }, { "demon", [57, 55, 56] } } },
			{ "NO_HIGH_UNIT", new() { { "primitive", [8, 9] }, { "elf", [25, 26, 27] }, { "tyrano", [43, 44] }, { "demon", [53, 58] } } },
		};

		// A computer player's script as the campaign AI plays it: the start settings and wanted units, and the later
		// ones after a number of attacks.
		sealed class AiPlan
		{
			public readonly Dictionary<string, int> Train = [];
			public readonly Dictionary<string, int> Settings = [];
			public readonly Dictionary<string, int> LaterTrain = [];
			public readonly Dictionary<string, int> Later = [];
			public int LaterAfter = -1;
			public bool KeepTeams;
		}

		// An AI script (docs/formats/text.md). The main block runs again and again: its GO_IF_UNDER_RELCNT <label> 2 runs
		// the start block on the first tick, its GO_IF_OVER_ATTCNT <label> <n> the later block once n attacks have
		// been made. A script without them is its own start block. UNUSE(D)_SCRIPT turns the player's AI off; the
		// misspelling UNUNSED_SCRIPT is not in Pw.exe's command table, so the compiler ignores it and the player keeps
		// the default AI (docs/re/ai_script.md).
		static AiPlan AiScript(TrcArchive scripts, string name, string race, Func<int, string> image)
		{
			var plan = new AiPlan();
			if (!scripts.Contains(name))
				return plan;

			var blocks = new Dictionary<string, List<string[]>> { { "", [] } };
			var block = blocks[""];
			foreach (var raw in Encoding.GetEncoding(949).GetString(scripts.Read(name)).Split('\n'))
			{
				var words = raw.Split(';')[0].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
				if (words.Length == 0)
					continue;

				if (words[0].StartsWith(':'))
					blocks[words[0][1..]] = block = [];
				else
					block.Add(words);
			}

			int Arg(string[] words, int i) => words.Length > i && int.TryParse(words[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

			void Apply(List<string[]> lines, Dictionary<string, int> train, Dictionary<string, int> settings)
			{
				foreach (var words in lines)
				{
					var command = words[0];
					if (command is "UNUSE_SCRIPT" or "UNUSED_SCRIPT")
						settings["PASSIVE"] = 1;
					else if (command == "ON_EXCEPT_TRIGGER_TEAM")
						plan.KeepTeams = true;
					else if (command == "SET_UNIT_MAKE" && image(Arg(words, 1)) is string unit)
						train[unit] = Arg(words, 2);
					else if (command.StartsWith("SET_", StringComparison.Ordinal) && Tiers.TryGetValue(command[4..], out var tiers))
						foreach (var type in tiers.GetValueOrDefault(race) ?? [])
							train[image(type)] = Arg(words, 1);
					else if (command.StartsWith("SET_", StringComparison.Ordinal))
						settings[command[4..]] = Arg(words, 1);
					else if (command.StartsWith("ADD_", StringComparison.Ordinal))
					{
						settings[command] = Arg(words, 1);
						settings[command + "_MAX"] = Arg(words, 2);
					}
				}
			}

			var main = blocks[""];
			var start = main.FirstOrDefault(w => w[0] == "GO_IF_UNDER_RELCNT");
			var later = main.FirstOrDefault(w => w[0] == "GO_IF_OVER_ATTCNT");
			Apply(main.Where(w => !w[0].StartsWith("GO", StringComparison.Ordinal)).ToList(), plan.Train, plan.Settings);
			if (start != null && blocks.TryGetValue(start[1], out var startBlock))
				Apply(startBlock, plan.Train, plan.Settings);

			if (later != null && blocks.TryGetValue(later[1], out var laterBlock))
			{
				plan.LaterAfter = Arg(later, 2);
				foreach (var (type, count) in plan.Train)
					plan.LaterTrain[type] = count;

				Apply(laterBlock, plan.LaterTrain, plan.Later);
			}

			return plan;
		}

		// Players addressed by an in-use trigger action: 6 gives units to a5, 15 sets a1's resources, and 19 changes
		// the owner a4 to a5. Only known player arguments count; other stale fields in the trigger are ignored.
		static HashSet<int> ReferencedPlayers(byte[] script)
		{
			var players = new HashSet<int>();
			var count = script.Length > MoreTriggersAt ? 256 : 32;
			for (var i = 0; i < count; i++)
			{
				var t = i < 32 ? 4 + i * TriggerSize : MoreTriggersAt + (i - 32) * TriggerSize;
				if (script[t + 0x1bce] == 0)
					continue;

				var action = t + 0x8a6;
				var type = BitConverter.ToInt32(script, action);
				int Arg(int offset) => BitConverter.ToInt32(script, action + offset);
				if (type == 6)
					players.Add(Arg(0x958));
				else if (type == 15)
					players.Add(Arg(8));
				else if (type == ChangeTypeAction)
				{
					players.Add(Arg(0x704));
					players.Add(Arg(0x958));
				}
			}

			players.RemoveWhere(p => p < 0 || p >= Players);
			return players;
		}

		// The placed unit slots in any of the script's teams.
		static HashSet<int> TeamSlots(byte[] script)
		{
			var slots = new HashSet<int>();
			for (var i = 0; i < Teams; i++)
			{
				var o = TeamsAt + i * TeamSize;
				if (script[o + 0x7c] != 0)
					slots.UnionWith(Enumerable.Range(0, 20).Select(k => BitConverter.ToInt32(script, o + 0x2c + 4 * k)).Where(s => s != 0));
			}

			return slots;
		}

		static void AppendPlans(StringBuilder s, string field, Dictionary<string, AiPlan> ai, Func<AiPlan, Dictionary<string, int>> values)
		{
			var listed = ai.Where(a => values(a.Value).Count > 0).ToList();
			if (listed.Count == 0)
				return;

			s.Append(CultureInfo.InvariantCulture, $"\t\t\t{field}:\n");
			foreach (var (player, plan) in listed)
			{
				s.Append(CultureInfo.InvariantCulture, $"\t\t\t\t{player}:\n");
				foreach (var (key, value) in values(plan))
					s.Append(CultureInfo.InvariantCulture, $"\t\t\t\t\t{key}: {value.ToString(CultureInfo.InvariantCulture)}\n");
			}
		}

		// The text it shows goes to messages (map.ftl); mission.lua names it by key, nil where there is none.
		static string MissionLua(string prefix, byte[] script, Dictionary<int, string> names, int human, List<int> owners, byte[] playe,
			string objective, string ending, (int X, int Y) camera, HashSet<int> placed, Func<int, string> image,
			Encoding textEncoding, StringBuilder messages)
		{
			string Key(string id, string text) => AppendMessage(messages, id, text) ? Lua(id) : "nil";

			static string Int(int v) => v.ToString(CultureInfo.InvariantCulture);
			var s = new StringBuilder($"-- Generated by install-assets (OpenRA.Mods.Pw/AssetInstaller/Campaign.cs) from JW2_06.TRC scenario {prefix};\n" +
				"-- run by scripts/campaign.lua. Locations are pixel rectangles of the original map; teams list placed units.\n\n");
			s.Append("Mission = {\n");
			s.Append(CultureInfo.InvariantCulture, $"\tHuman = {Lua(names[human])},\n");
			s.Append(CultureInfo.InvariantCulture,
				$"\tPlayers = {{ {string.Join(", ", names.OrderBy(n => n.Key).Select(n => $"[{Int(n.Key)}] = {Lua(n.Value)}"))} }},\n");

			// P_PLAYE 0x144: starting berries per player.
			s.Append(CultureInfo.InvariantCulture,
				$"\tCash = {{ {string.Join(", ", owners.Select(o => $"{names[o]} = {Int(BitConverter.ToInt32(playe, 0x144 + 4 * o))}"))} }},\n");
			s.Append(CultureInfo.InvariantCulture, $"\tObjective = {Key("objective", objective)},\n\tEnding = {Key("ending", ending)},\n");
			s.Append(CultureInfo.InvariantCulture, $"\tCamera = {{ {Int(camera.X)}, {Int(camera.Y)} }},\n");

			s.Append("\tLocations = {\n");
			for (var i = 0; i < Locations; i++)
			{
				var o = LocationsAt + i * LocationSize + 0x24;
				var rect = Enumerable.Range(0, 4).Select(k => BitConverter.ToInt32(script, o + 4 * k)).ToArray();
				if (rect.Any(v => v != 0))
					s.Append(CultureInfo.InvariantCulture, $"\t\t[{Int(i)}] = {{ {string.Join(", ", rect.Select(Int))} }},\n");
			}

			// The unit types that action 19 changes from and to, by number.
			var changed = new SortedSet<int>();
			for (var i = 0; i < (script.Length > MoreTriggersAt ? 256 : 32); i++)
			{
				var t = i < 32 ? 4 + i * TriggerSize : MoreTriggersAt + (i - 32) * TriggerSize;
				var action = t + 0x8a6;
				if (script[t + 0x1bce] != 0 && BitConverter.ToInt32(script, action) == ChangeTypeAction)
				{
					changed.Add(BitConverter.ToInt32(script, action + 8));
					changed.Add(BitConverter.ToInt32(script, action + 0x25c));
				}
			}

			s.Append("\t},\n\tTypes = {\n");
			foreach (var type in changed.Where(t => t >= 0 && t < 170 && image(t) != null))
				s.Append(CultureInfo.InvariantCulture, $"\t\t[{Int(type)}] = {Lua(image(type))},\n");

			s.Append("\t},\n\tTeams = {\n");
			for (var i = 0; i < Teams; i++)
			{
				var o = TeamsAt + i * TeamSize;
				if (script[o + 0x7c] == 0)
					continue;

				var members = Enumerable.Range(0, 20).Select(k => BitConverter.ToInt32(script, o + 0x2c + 4 * k))
					.Where(placed.Contains).Select(slot => Lua($"Unit{slot}"));
				s.Append(CultureInfo.InvariantCulture, $"\t\t[{Int(i)}] = {{ {string.Join(", ", members)} }},\n");
			}

			// The first 32 triggers, then the teams and locations, then 224 more (T01 has an older script without them).
			s.Append("\t},\n\tTriggers = {\n");
			var count = script.Length > MoreTriggersAt ? 256 : 32;
			for (var i = 0; i < count; i++)
			{
				var t = i < 32 ? 4 + i * TriggerSize : MoreTriggersAt + (i - 32) * TriggerSize;
				if (script[t + 0x1bce] == 0)
					continue;

				var condition = t + 2;
				var action = t + 0x8a6;
				var conditionArgs = new[] { 8, 0x11c, 0x230, 0x344 }.Select(k => BitConverter.ToInt32(script, condition + k));
				var actionArgs = new[] { 8, 0x25c, 0x4b0, 0x704, 0x958 }.Select(k => BitConverter.ToInt32(script, action + k));
				var actionType = BitConverter.ToInt32(script, action);
				s.Append(CultureInfo.InvariantCulture, $"\t\t[{Int(i)}] = {{ Name = {Lua(Text(script, t + 0x1b4a, 0x80, textEncoding))},\n");
				s.Append(CultureInfo.InvariantCulture,
					$"\t\t\tCondition = {{ Type = {Int(BitConverter.ToInt32(script, condition))}, {string.Join(", ", conditionArgs.Select(Int))} }},\n");
				s.Append(CultureInfo.InvariantCulture, $"\t\t\tAction = {{ Type = {Int(actionType)}, {string.Join(", ", actionArgs.Select(Int))} }}");

				// Only these actions show their text; the others keep stale text from the editor.
				if (actionType == TransmissionAction || actionType == ObjectivesAction)
				{
					var raw = Text(script, action + 0x58, 0x800, textEncoding);
					var (speaker, message) = Transmission(raw);
					s.Append(CultureInfo.InvariantCulture, $",\n\t\t\tSpeaker = {Key($"speaker-{i}", speaker)}, Text = {Key($"transmission-{i}", message)}, " +
						$"Duration = {Int(raw.Length / 2 + 80)}");
				}

				s.Append(" },\n");
			}

			s.Append("\t},\n}\n");
			return s.ToString();
		}

		internal static string SourceLocale(GameFolder game) =>
			CampaignTextEncoding(game.Archive("Jw2_06.trc").Read("P_SCENA")).CodePage == 1251 ? "ru" : "en";

		// The Russian edition localizes the title field label in P_SCENA.
		static Encoding CampaignTextEncoding(byte[] scenario)
		{
			var russian = Encoding.GetEncoding(1251);
			return Field(Text(scenario, 8, 0x800, russian), "Название").Value != null ? russian : Encoding.GetEncoding(949);
		}

		// A null-ended string in the campaign's code page.
		static string Text(byte[] data, int offset, int max, Encoding encoding)
		{
			var end = Array.IndexOf(data, (byte)0, offset, max);
			return encoding.GetString(data, offset, (end < 0 ? offset + max : end) - offset);
		}

		static IEnumerable<string> Lines(string text) =>
			text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);

		// "Objective : Obstruct the Skeletons and" with its continuation lines, up to the next field or blank line:
		// the first of the candidate labels the header uses ("Title"/"Objective" in the English edition, «Название»/
		// «Цель» or «Цели» in the Russian one), with the label it was found under.
		static (string Label, string Value) Field(string header, params string[] names)
		{
			var lines = header.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToList();
			foreach (var name in names)
			{
				var i = lines.FindIndex(l => l.StartsWith(name, StringComparison.OrdinalIgnoreCase) && l.Contains(':'));
				if (i < 0)
					continue;

				var parts = new List<string> { lines[i][(lines[i].IndexOf(':') + 1)..].Trim() };
				for (var j = i + 1; j < lines.Count && lines[j].Length > 0 && !Regex.IsMatch(lines[j], @"^\w+\s*:"); j++)
					parts.Add(lines[j]);

				return (name, Clean(string.Join(" ", parts)));
			}

			return (null, null);
		}

		// A Fluent message of the text, one line per line; false (and nothing written) for empty text, which a Fluent
		// message can't be.
		static bool AppendMessage(StringBuilder messages, string id, string text)
		{
			if (string.IsNullOrWhiteSpace(text))
				return false;

			messages.Append(id).Append(" =\n");
			foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
			{
				messages.Append("    ");
				// Fluent strips the common indentation. An empty literal protects authored spaces.
				if (line.StartsWith(' '))
					messages.Append("{\"\"}");
				messages.Append(FluentText(line)).Append('\n');
			}

			messages.Append('\n');
			return true;
		}

		// A line of text inside a Fluent message: braces as literals, and a "[", "*" or "." that would open the line
		// as a literal too (Fluent reads those as syntax).
		static string FluentText(string line)
		{
			var text = Regex.Replace(line, "[{}]", m => $"{{\"{m.Value}\"}}");
			return text.Length > 0 && "[*.".Contains(text[0]) ? $"{{\"{text[0]}\"}}{text[1..]}" : text;
		}

		// The intro story's pages: each "#<n>" line starts one. The crawl uses the authored line breaks.
		static List<(int Picture, string Text)> Pages(string text)
		{
			var pages = new List<(int Picture, string Text)>();
			var picture = -1;
			var lines = new List<string>();
			void Flush()
			{
				if (picture >= 0)
					pages.Add((picture, string.Join('\n', lines).Trim()));

				lines.Clear();
			}

			foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
			{
				var match = Regex.Match(line.Trim(), @"^#(\d+)$");
				if (match.Success)
				{
					Flush();
					picture = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
				}
				else if (!line.TrimStart().StartsWith('#') && line.Trim() != "@")
					lines.Add(Clean(line));
			}

			Flush();
			return pages;
		}

		static string YamlLine(string text) => text.Replace("#", "").Replace("\n", "\\n").Trim();

		// The intro and ending stories: lines wrapped by hand, paragraphs split by blank lines, "#..." and "@" marker lines.
		static List<string> StoryParagraphs(string text)
		{
			var paragraphs = new List<string>();
			var current = new List<string>();
			foreach (var line in text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Append(""))
			{
				if (line.StartsWith('#') || line == "@")
					continue;

				if (line.Length > 0)
					current.Add(line);
				else if (current.Count > 0)
				{
					paragraphs.Add(Clean(string.Join(" ", current)));
					current.Clear();
				}
			}

			return paragraphs;
		}

		static string Story(string text) => string.Join("\n\n", StoryParagraphs(text));

		// The mission browser's campaign group: the map folders in order under the race's name in the source edition's
		// own words («Кампания Первобытных» names it as the Russian scenarios' headings do). The browser reads this
		// list from the content folder (mods/pw/mod.content.yaml, Missions).
		static string MissionsYaml(bool russian)
		{
			var s = new StringBuilder("# The campaign missions by race, in order: map folders the installer converts from JW2_06.TRC\n" +
				"# (OpenRA.Mods.Pw/AssetInstaller/Campaign.cs) into this content folder.\n");
			foreach (var group in Missions.GroupBy(mission => mission.Prefix[0]))
			{
				var name = group.Key switch
				{
					'P' => russian ? "Кампания Первобытных" : "Primitive Campaign",
					'E' => "Elf Campaign",
					'D' => "Demon Campaign",
					'T' => "Tyrano Campaign",
					_ => throw new InvalidOperationException($"Unknown campaign: {group.Key}"),
				};
				s.Append(name).Append(":\n");
				foreach (var (_, folder) in group)
					s.Append(CultureInfo.InvariantCulture, $"\t{folder}:\n");
			}

			return s.ToString();
		}

		// The briefing as a Fluent message of the map's own catalog (map.ftl, named by map.yaml's FluentMessages): a
		// MiniYaml value cannot hold a line break, while the engine resolves MissionData.Briefing through the map's
		// bundle on every briefing surface (mission browser, lobby, in-game info) and renders an indented line as one
		// line and a blank line as a paragraph break.
		static StringBuilder BriefingFtl(string prefix, string header, List<string> story)
		{
			var s = new StringBuilder("# Generated by install-assets (OpenRA.Mods.Pw/AssetInstaller/Campaign.cs) from JW2_06.TRC\n" +
				$"# scenario {prefix}'s P_SCENA (docs/formats/campaign.md); map.yaml's MissionData.Briefing is this message.\n");
			s.Append("pw-campaign-briefing =\n");
			foreach (var line in header.Split('\n'))
				s.Append("    ").Append(FluentText(line)).Append('\n');
			if (story.Count > 0)
			{
				s.Append('\n');
				for (var i = 0; i < story.Count; i++)
				{
				s.Append("    ").Append(FluentText(story[i])).Append('\n');
					if (i < story.Count - 1)
						s.Append('\n');
				}
			}

			return s.Append('\n');
		}

		// "Powerman - Chief [Jarrmyn], We cannot ...": the speaker and the message, the names unbracketed.
		static (string Speaker, string Message) Transmission(string raw)
		{
			var text = string.Join("\n", Lines(raw).Select(Clean)).Trim();
			// A speaker label may end the first line. Keep breaks inside the message.
			var label = Regex.Match(text, @"\A(.{1,39}?) -[ \n]");
			return label.Success
				? (label.Groups[1].Value.Trim(), text[label.Length..].Trim())
				: ("", text);
		}

		static string Clean(string text) => Regex.Replace(text.Replace("[", "").Replace("]", ""), @"\s+", " ").Trim();

		static string Lua(string text)
		{
			var s = new StringBuilder("\"");
			foreach (var ch in text)
			{
				s.Append(ch switch
				{
					'\\' => "\\\\",
					'"' => "\\\"",
					'\n' => "\\n",
					'\r' => "",
					_ => ch.ToString(),
				});
			}

			return s.Append('"').ToString();
		}
	}
}
