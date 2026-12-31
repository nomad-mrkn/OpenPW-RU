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
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.Widgets.Logic;
using OpenRA.Traits;

namespace OpenRA.Mods.Pw.Traits
{
	[TraitLocation(SystemActors.World)]
	[Desc("A campaign mission's briefing (the original's Brief.mnt): shown before the mission starts, the game paused,",
		"page by page, each its picture (a file of the map) and text under the header, while the map's \"intro\" music",
		"track (the narration) plays; CONTINUE turns the page, and after the last one the mission starts",
		"(PwBriefingLogic, PwBriefingWidget). AssetInstaller/Campaign.cs writes it for each mission.")]
	public class PwBriefingInfo : TraitInfo
	{
		[Desc("The lines at the top: the stage, title and objective (\\n between lines).")]
		public readonly string Header = "";

		[Desc("One-based stage loaded after this briefing, or zero to use the requested mission number.")]
		public readonly int ActiveStage = 0;

		[Desc("Use the installed campaign's bitmap font when available.")]
		public readonly bool UseBitmapFont = false;

		[Desc("Use the English installation's handwritten face for this mission, regardless of the UI language.")]
		public readonly bool EnglishBitmapFont = false;

		[Desc("The pages in order: \"<picture file>|<text>\" (\\n between paragraphs).")]
		public readonly Dictionary<int, string> Pages = [];

		public IEnumerable<(string Picture, string Text)> PageList =>
			Pages.OrderBy(p => p.Key).Select(p =>
			{
				var split = p.Value.IndexOf('|');
				return split < 0 ? ("", Unescape(p.Value)) : (p.Value[..split], Unescape(p.Value[(split + 1)..]));
			});

		public static string Unescape(string text) => text.Replace("\\n", "\n");

		// A new conversion can change map metadata without changing the English source text.
		internal static bool MatchesMap(string key, string mapUid)
		{
			var mod = MapCache.UnknownMap;
			if (string.IsNullOrWhiteSpace(mapUid) || !mod.TryGetMessage(key + ".map-id", out var uid) ||
				string.IsNullOrWhiteSpace(uid))
				return false;

			return uid == mapUid || (mod.TryGetMessage(key + ".alternate-map-ids", out var aliases) &&
				aliases.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(mapUid, StringComparer.Ordinal));
		}

		public override object Create(ActorInitializer init) { return new PwBriefing(init.World); }
	}

	public class PwBriefing(World world) : RenderPostProcessPassBase("menufade", PostProcessPassType.AfterAnnotations)
	{
		// Desaturate the battlefield only. The recap text and button are drawn later in the UI pass.
		internal bool ShowingRecap { get; set; }
		protected override bool Enabled => ShowingRecap;
		protected override void PrepareRender(WorldRenderer wr, IShader shader)
		{
			shader.SetVec("From", (int)MenuPostProcessEffect.EffectType.Desaturated);
			shader.SetVec("To", (int)MenuPostProcessEffect.EffectType.Desaturated);
			shader.SetVec("Blend", 0f);
		}

		// Shown once a game (not again when the player widgets are rebuilt).
		public bool Shown;
		public bool Closed { get; private set; }

		readonly List<(string Speaker, string Text, int Duration)> pending = [];

		public void QueueTransmission(string speaker, string text, int duration) => pending.Add((speaker, text, duration));

		public void Close()
		{
			Closed = true;
			foreach (var (speaker, text, duration) in pending)
				PwBriefingLogic.DisplayTransmission(world, speaker, text, duration);

			pending.Clear();
		}
	}
}
