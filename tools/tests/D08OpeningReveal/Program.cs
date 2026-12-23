// Copyright (c) The OpenPW Developers and Contributors
// This file is distributed under the GNU General Public License, version 3 or later. See COPYING.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using OpenRA;
using OpenRA.Graphics;

namespace OpenRA.Mods.Pw.Tests;

static class Program
{
	static int Main(string[] args)
	{
		AssemblyLoadContext.Default.Resolving += (context, name) =>
		{
			// OpenRA loads its mods in their own contexts.
			if (name.Name.StartsWith("OpenRA.Mods.", StringComparison.Ordinal))
				return null;

			var path = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
			return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
		};
		return Run(args);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static int Run(string[] args)
	{
		Game.AfterGameStart += () =>
		{
			var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer",
				BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			if (renderer.World.Type == WorldType.Regular)
				Game.RunAfterTick(() => Probe(renderer));
		};
		try
		{
			return (int)Game.InitializeAndRun(args);
		}
		catch (Exception e)
		{
			Console.Error.WriteLine(e);
			return 1;
		}
		finally
		{
			Log.Dispose();
		}
	}

	static void Probe(WorldRenderer renderer)
	{
		var world = renderer.World;
		var player = world.LocalPlayer;
		Check(Game.IsHeadless && player.InternalName == "Demon", "D08 human player on the Null platform");
		Check(player.Shroud.FogEnabled, "campaign fog is enabled");
		var hut = world.Actors.Single(a => a.Info.Name == "elf-bluehall" &&
			a.Owner.InternalName == "Elf" && a.Location == new CPos(149, 50));

		var nearby = new CPos(151, 54);
		var distant = new CPos(165, 70);
		var elfCamera = new CPos(150, 53);
		var returnCamera = new CPos(75, 69);
		var elfLine = FluentProvider.GetMessage("transmission-2");
		var returnLine = FluentProvider.GetMessage("transmission-9");
		bool Said(string line) => TextNotificationsManager.Notifications.Any(n => n.Pool == TextNotificationPool.Mission && n.Text == line);
		CPos CameraCell() => world.Map.CellContaining(renderer.Viewport.CenterPosition);

		Check(CameraCell() == new CPos(66, 74), "starts at the Demon base");
		Check(world.FogObscures(hut) && !player.Shroud.IsExplored(nearby), "the Elf encounter starts under shroud");
		var memory = player.FrozenActorLayer.FromID(hut.ActorID);
		Check(memory != null && !memory.IsValid && !memory.HasRenderables, "the unseen hut has no visible snapshot");
		WaitFor(() => Said(elfLine), () =>
		{
			// Shroud resolves sources during player ticks. Sample after that update.
			var firstLineTick = world.WorldTick;
			WaitFor(() => world.WorldTick >= firstLineTick + 2, () =>
			{
				Check(player.Shroud.IsVisible(nearby) && !world.FogObscures(hut),
					"the Elf building and surrounding terrain must be visible during the Gargoyle line");
				Check(memory.IsValid && !memory.Visible, "the live hut replaces its snapshot in sight");
				Check(CameraCell() == elfCamera, "the camera stays at the scripted Elf location");
				Check(!player.Shroud.IsExplored(distant), "distant terrain stays under shroud");
				Check(world.Selection.Actors.Count == 0, "the cut leaves selection empty");
				Console.WriteLine($"Elf encounter visible at world tick {world.WorldTick}, camera {CameraCell()}");

				WaitFor(() => Said(returnLine), () =>
				{
					Check(CameraCell() == returnCamera, "the dialogue returns the camera to the Demon base");
					Check(player.Shroud.IsExplored(nearby) && !player.Shroud.IsVisible(nearby),
						"the opening grant expires and leaves the local exploration");
					// The Null platform skips the render tick that captures the last visible sprites.
					Sync.RunUnsynced(world, () => world.TickRender(renderer));
					Check(world.FogObscures(hut) && memory.Visible && !memory.Hidden && memory.HasRenderables,
						"the explored hut keeps its last visible sprites under fog");
					Check(!player.Shroud.IsExplored(distant), "the return leaves distant terrain under shroud");
					Check(world.Selection.Actors.Count == 0, "the return leaves selection empty");
					Console.WriteLine($"Demon base return at world tick {world.WorldTick}, camera {CameraCell()}");
					Game.EndTest(RunStatus.Success, "OPW40_D08_OPENING_REVEAL_OFFLINE PASS");
				});
			});
		});
	}

	static void WaitFor(Func<bool> condition, Action next)
	{
		if (condition())
			next();
		else
			Game.RunAfterTick(() => WaitFor(condition, next));
	}

	static void Check(bool condition, string message)
	{
		if (!condition)
			throw new InvalidOperationException(message);
	}
}
