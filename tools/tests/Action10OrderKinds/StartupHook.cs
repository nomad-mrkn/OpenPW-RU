using System;
using OpenRA;
using OpenRA.Mods.Common.Traits;
using OpenRA.Network;

public static class StartupHook
{
	static bool reported;

	public static void Initialize() => Game.AfterGameStart += OnAfterGameStart;

	static void OnAfterGameStart()
	{
		reported = false;
		Game.RunAfterTick(Check);
	}

	static void Check()
	{
		if (reported)
			return;

		var om = (OrderManager)typeof(Game).GetField("OrderManager",
			System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
		var world = om?.World;
		if (world == null || world.Type != WorldType.Regular)
			return;

		Game.RunAfterTick(Check);
		if (world.WorldTick < 20)
			return;

		var named = world.WorldActor.Trait<SpawnMapActors>().Actors;
		if (!named.TryGetValue("Unit1", out var u1) || !named.TryGetValue("Unit3", out var u2) || u1 == null || u2 == null || u1.IsDead || u2.IsDead)
		{
			Report(false, "Missing or dead test units Unit1/Unit3.");
			return;
		}

		var a1 = u1.CurrentActivity?.GetType().Name ?? "idle";
		var a2 = u2.CurrentActivity?.GetType().Name ?? "idle";
		if (a1 == "Move" && a2 == "AttackMoveActivity")
			Report(true, $"action 10 order kinds ok: u1={a1} u2={a2} at W{world.WorldTick}");
		else if (world.WorldTick >= 60)
			Report(false, $"action 10 order kinds wrong: u1={a1} u2={a2} at W{world.WorldTick}");
	}

	static void Report(bool pass, string message)
	{
		reported = true;
		Game.EndTest(pass ? RunStatus.Success : RunStatus.TestFailed, (pass ? "A10 PASS: " : "A10 FAIL: ") + message);
	}
}
