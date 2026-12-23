#region Copyright & License Information
/*
 * Copyright (c) OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Linq;
using System.Numerics;
using OpenRA.Mods.Common.LoadScreens;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw
{
	public sealed class PwLoadScreen : BlankLoadScreen
	{
		[FluentReference]
		const string VerifyingHd = "loadscreen-verifying-hd";

		[FluentReference]
		const string LoadingHd = "loadscreen-loading-hd";

		int loadingThread;
		int sheets;
		int displayedSheets;
		long lastDisplay;

		public override void StartGame(Arguments args)
		{
			Game.BeforeGameStart += BeginMap;
			Game.AfterGameStart += EndMap;
			base.StartGame(args);
		}

		protected override void Dispose(bool disposing)
		{
			Game.BeforeGameStart -= BeginMap;
			Game.AfterGameStart -= EndMap;
			base.Dispose(disposing);
		}

		void BeginMap()
		{
			if (!Game.ModData.SpriteLoaders.OfType<PwPngSheetLoader>().Any(l => l.StartupCategories != PwHdCategory.None && l.InstalledPack != null))
				return;

			loadingThread = Environment.CurrentManagedThreadId;
			sheets = 0;
			displayedSheets = -1;
			Display();
		}

		void EndMap() => loadingThread = 0;

		internal void BeginHdSheet()
		{
			if (loadingThread != Environment.CurrentManagedThreadId)
				return;

			sheets++;
			Display();
		}

		public override void Display()
		{
			if (loadingThread != Environment.CurrentManagedThreadId)
			{
				base.Display();
				return;
			}

			var renderer = Game.Renderer;
			if (renderer?.Fonts == null || sheets == displayedSheets ||
				(displayedSheets >= 0 && Game.RunTime - lastDisplay < 200))
				return;

			var message = sheets == 0 ? FluentProvider.GetMessage(LoadingHd) : FluentProvider.GetMessage(VerifyingHd, "sheet", sheets);
			var font = renderer.Fonts["BigBold"];
			var size = font.Measure(message);
			renderer.BeginUI();
			font.DrawText(message, new Vector2((renderer.Resolution.Width - size.X) / 2,
				(renderer.Resolution.Height - size.Y) / 2), Color.White);
			renderer.EndFrame(new NullInputHandler());
			displayedSheets = sheets;
			lastDisplay = Game.RunTime;
		}
	}
}
