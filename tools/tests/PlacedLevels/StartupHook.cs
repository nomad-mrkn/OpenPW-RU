using System;
using System.Buffers.Binary;
using System.Linq;
using System.Reflection;
using System.Text;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Pw.AssetInstaller;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Traits;

// Run on demon-01 with Game.Platform=Null and DOTNET_STARTUP_HOOKS=.../PlacedLevels.dll.
#pragma warning disable CA1050
public static class StartupHook
{
	public static void Initialize() => Game.AfterGameStart += Probe;

	static void Probe()
	{
		var world = ((WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.NonPublic | BindingFlags.Static)
			.GetValue(null)).World;
		if (world.Type != WorldType.Regular)
			return;

		if (!Game.IsHeadless || world.WorldTick != 0)
			throw new InvalidOperationException("Expected Null before the first simulation tick.");

		Check(world, 5, 5);
		Check(world, 0, 0);
		Check(world, -1, 0);
		Check(world, 10, 0);
		Console.WriteLine("TECH-014 placed levels passed");
		Game.Exit();
	}

	static void Check(World world, int rawLevel, int expected)
	{
		// Rebuild the recorded D01 Giant slot and CHR base stats without game archives.
		const int Size = 0x1d0;
		const int Slot = 17 * Size;
		var obc = new byte[Slot + Size];
		var header = new byte[0x1440];
		var type = new byte[0x1cc];
		static void Write(byte[] bytes, int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
		Write(header, 0x143c, Slot);
		Write(obc, Slot, 2);
		Write(obc, Slot + 0x10, 700);
		Write(obc, Slot + 0x18, 700);
		Write(obc, Slot + 0x1c, 90);
		Write(obc, Slot + 0x20, 30);
		Write(obc, Slot + 0x54, rawLevel);
		Write(type, 0x158, 45);
		Write(type, 0x15c, 5);
		var unit = Maps.PlacedUnits(obc, header, id => id == 2 ? "primitive-giant" : null).Single();
		var yaml = new StringBuilder("Actors:\n\tTest: primitive-giant\n");
		typeof(Campaign).GetMethod("AppendStats", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, [yaml, unit, type]);
		var node = MiniYaml.FromString(yaml.ToString(), "placed-test").Single().Value.Nodes.Single();
		var giant = new ActorReference(unit.Actor, node.Value);
		var original = world.WorldActor.Trait<SpawnMapActors>().Actors["Unit17"];
		giant.Add(new OwnerInit(original.Owner));
		giant.Add(new LocationInit(original.Location));
		var actor = world.CreateActor(false, giant);
		var levels = actor.Trait<PwLevels>();
		var range = actor.Trait<Armament>().MaxRange().Length;
		// The engine applies the 90 px bonus as a whole percentage of 160 px.
		if (levels.Level != expected || levels.DisplayLevel != expected + 1 || range != (expected == 5 ? 5120 * 156 / 100 : 5120))
			throw new InvalidOperationException($"OBC {rawLevel}: level {levels.Level}, range {range}");

		var stats = actor.TraitsImplementing<IPwStatBonus>().ToArray();
		if (actor.Trait<Health>().HP != 700 || stats.Sum(s => s.AttackBonus) != 45 || stats.Sum(s => s.ArmorBonus) != 25)
			throw new InvalidOperationException("The placed stats already include the initial level.");

		levels.GiveExperience(levels.ExperiencePerLevel);
		if (levels.Level != expected + 1 || levels.AttackBonus != 3 || levels.ArmorBonus != 3)
			throw new InvalidOperationException("The first promotion should only add the next level's gains.");
	}
}
