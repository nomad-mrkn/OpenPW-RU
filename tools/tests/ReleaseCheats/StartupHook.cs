using System;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Commands;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Network;
using OpenRA.Traits;
using OpenRA.Widgets;

public static partial class StartupHook
{
	const string Power = "i got a power.";
	static readonly string Mode = Environment.GetEnvironmentVariable("OPENPW_RELEASE_CHEATS_FIXTURE");

	public static void Initialize()
	{
		if (!IsUnlockFixture && Mode != "opw32-caster-lifetime" && Mode?.StartsWith("opw32-primary-", StringComparison.Ordinal) != true)
			throw new InvalidOperationException("Select an OPW-32 primary-selection, caster-lifetime or building-unlock fixture mode.");

		Game.AfterGameStart += Probe;
		if (Mode.StartsWith("replay-unlock-", StringComparison.Ordinal))
			Game.OnShellmapLoaded += () => Game.RunAfterTick(() => Game.JoinReplay(Environment.GetEnvironmentVariable("OPENPW_UNLOCK_REPLAY")));
		else
			Game.OnShellmapLoaded += () => Game.RunAfterTick(Start);
	}

	static void Start()
	{
		if (IsUnlockFixture)
		{
			StartUnlockFixture();
			return;
		}

		var map = Game.ModData.MapCache.Single(m => Path.GetFileName(m.Path) == "primitive-01");
		Game.CreateAndStartLocalServer(map.Uid, [Order.Command($"state {Session.ClientState.Ready}")]);
	}

	static World CurrentWorld()
	{
		var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.Static | BindingFlags.NonPublic)
			.GetValue(null);
		return renderer.World;
	}

	static void Probe()
	{
		var world = CurrentWorld();
		if (world.Type != WorldType.Regular)
			return;

		Check(Game.IsHeadless, "null renderer");
		Check(world.LobbyInfo.NonBotClients.Count() == 1, "one human in the session");
		var player = world.Players.Single(p => !p.IsBot && !p.NonCombatant && p.PlayerReference.Playable);
		if (IsUnlockFixture)
		{
			ProbeUnlockFixture(world, player);
			return;
		}

		Check(world.LocalPlayer == player && !world.IsGameOver, "active local player");
		if (Mode == "opw32-caster-lifetime")
		{
			Check(world.WorldActor.TraitOrDefault<DevCommands>() == null, "developer chat commands are absent");
			AtTick(world, 10, () => ProbeAbilityCasterLifetime(world, player));
		}
		else
		{
			var entry = Ui.Root.Get("PLAYER_WIDGETS").Get<TextFieldWidget>("CHAT_TEXTFIELD");
			AtTick(world, 10, () => ProbePrimarySelection(world, player, entry));
		}
	}

	static void ProbeAbilityCasterLifetime(World world, Player player)
	{
		var mapActors = world.WorldActor.Trait<SpawnMapActors>().Actors;
		var missionChief = mapActors["Unit128"];
		Check(missionChief.Info.Name == "primitive-chief" && missionChief.Owner == player && missionChief.IsInWorld && !missionChief.IsDead,
			"Primitive Mission 1 starts with the live local Chief");
		// The campaign ends when its named Chief dies. Dispose a second Chief to let selection cleanup run.
		var mobile = missionChief.Info.TraitInfo<MobileInfo>();
		var cell = world.Map.FindTilesInAnnulus(missionChief.Location, 1, 3)
			.First(c => mobile.CanEnterCell(world, null, c));
		var chief = world.CreateActor(missionChief.Info.Name, [new OwnerInit(player), new LocationInit(cell)]);

		object Trait(Actor actor, string name) =>
			actor.TraitsImplementing<object>().Single(Game.ModData.ObjectCreator.FindType(name).IsInstanceOfType);

		var panel = Ui.Root.Get("COMMAND_PANEL");
		var logic = panel.LogicObjects.Single();
		var attack = panel.Get<ButtonWidget>("SLOT_0");
		// OPW-36 Jarrmyn has Fall out in cell six of the action grid, after the six logical Orders widgets.
		var slot = panel.Get<ButtonWidget>("SLOT_11");
		var dim = slot.Get("DIM");
		var icon = slot.Get<SpriteWidget>("ICON");
		var progress = slot.Get<LabelWidget>("PROGRESS");
		var initialGenerator = world.OrderGenerator;
		world.Selection.Combine(world, [chief], false, false);
		logic.Tick();
		Check(world.Selection.Actors.Single() == chief && slot.IsVisible() && slot.IsDisabled() && dim.IsVisible(),
			"selected Chief has a visible locked Fall out slot");
		Check(slot.GetTooltipDesc() == FluentProvider.GetMessage("label-ability-fall-out-locked"),
			"locked slot displays the research tooltip");

		var upgrades = Trait(player.PlayerActor, "PwUpgrades");
		var upgrade = world.Map.Rules.Actors["primitive-upgrade-fall-out-for-chief-1"];
		upgrades.GetType().GetMethod("Complete").Invoke(upgrades, [upgrade]);
		var mana = Trait(chief, "PwMana");
		var manaType = mana.GetType();
		var max = (int)manaType.GetProperty("Max").GetValue(mana);
		var ability = Trait(chief, "PwFallOut");
		var info = ability.GetType().GetField("Info").GetValue(ability);
		var cost = (int)info.GetType().GetField("Cost").GetValue(info);
		Check(slot.IsVisible() && !slot.IsDisabled() && !dim.IsVisible() && icon.GetSprite() != null
			&& progress.GetText() == $"{max}/{max}", "unlocked slot shows its icon, full mana and readiness");
		Check(slot.GetTooltipText() == FluentProvider.GetMessage("label-ability-fall-out", "cost", cost) + " (F)"
			&& slot.GetTooltipDesc() == FluentProvider.GetMessage("tooltip-ability-fall-out"),
			"unlocked slot displays the cost, F hotkey and casting tooltip");

		var buttonPoint = slot.RenderBounds.Location + new int2(1, 1);
		bool Mouse(MouseInputEvent kind) =>
			Sync.RunUnsynced(world, () =>
				slot.HandleMouseInput(new MouseInput(kind, MouseButton.Left, buttonPoint, int2.Zero, Modifiers.None, 1)));

		manaType.GetMethod("Spend").Invoke(mana, [max - cost + 1]);
		Check(slot.IsVisible() && slot.IsDisabled() && dim.IsVisible() && progress.GetText() == $"{cost - 1}/{max}",
			"unlocked slot reads the current mana and dims below the cost");
		Mouse(MouseInputEvent.Down);
		Mouse(MouseInputEvent.Up);
		Check(world.OrderGenerator == initialGenerator, "mana-disabled click leaves the current command mode intact");
		manaType.GetMethod("Give").Invoke(mana, [max]);
		Check(!slot.IsDisabled() && !dim.IsVisible(), "refilled Chief can cast again");

		Mouse(MouseInputEvent.Down);
		Mouse(MouseInputEvent.Up);
		var generator = world.OrderGenerator;
		Check(generator.GetType().Name == "AbilityOrderGenerator", "live slot click enters ability targeting");
		var enemy = world.Actors.First(a => a.IsInWorld && !a.IsDead && a.Owner.RelationshipWith(player) == PlayerRelationship.Enemy
			&& a.TraitsImplementing<object>().Any(Game.ModData.ObjectCreator.FindType("PwFallOutVictim").IsInstanceOfType));
		var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
		renderer.Viewport.Center([enemy]);
		world.ScreenMap.TickRender();
		var worldPixel = renderer.ScreenPxPosition(enemy.CenterPosition);
		var targetPoint = renderer.Viewport.WorldToViewPx(worldPixel);
		var confirm = new MouseInput(MouseInputEvent.Up, generator.ActionButton, targetPoint, int2.Zero, Modifiers.None, 1);
		var order = Sync.RunUnsynced(world, () => generator.Order(world, enemy.Location, worldPixel, confirm).Single());
		Check(order.OrderString == "PwFallOut" && order.Subject == chief && order.Target.Actor == enemy,
			"live targeting emits the Fall out order for the selected Chief and enemy");

		var idleGenerator = world.OrderGenerator;
		var hoverTitle = slot.GetTooltipText;
		var hoverDescription = slot.GetTooltipDesc;
		Check(Mouse(MouseInputEvent.Down) && slot.HasMouseFocus, "ability button is held before disposal");
		chief.Dispose();
		world.AddFrameEndTask(_ =>
		{
			Check(chief.Disposed && !chief.IsInWorld && world.Selection.Actors.Contains(chief),
				"frame-end disposal removed the actor before selection cleanup");

			// Rendering evaluates DIM visibility through the slot's readiness callback.
			Check(dim.IsVisible() && slot.IsDisabled() && !slot.IsVisible(), "stale slot is disabled and hidden");
			Check(hoverTitle() == "" && hoverDescription() == "" && progress.GetText() == "",
				"stale hover and mana callbacks return empty text");
			Mouse(MouseInputEvent.Up);
			Sync.RunUnsynced(world, slot.OnClick);
			Check(!slot.HasMouseFocus && world.OrderGenerator == idleGenerator,
				"stale mouse release and click cannot enter targeting");

			AtTick(world, world.WorldTick + 1, () =>
			{
				Check(world.Selection.Actors.Count == 0, "selection update removes the disposed Chief");
				logic.Tick();
				Check(panel.Children.All(w => !w.IsVisible()) && slot.IsDisabled(),
					"empty selection hides the entire command panel slot list");

				world.Selection.Combine(world, [mapActors["Unit56"]], false, false);
				logic.Tick();
				Check(attack.IsVisible() && !attack.IsDisabled() && attack.GetTooltipDesc() == FluentProvider.GetMessage("tooltip-attack"),
					"first slot can be reused by the next live selection");
				world.Selection.Combine(world, [missionChief], false, false);
				logic.Tick();
				var liveMana = Trait(missionChief, "PwMana");
				Check(slot.IsVisible() && slot.IsDisabled() && progress.GetText() == $"37/{max}" &&
					slot.GetTooltipDesc() == FluentProvider.GetMessage("tooltip-ability-fall-out"),
					"mission Chief reuses the researched slot with 37 mana, below the cost");
				manaType.GetMethod("Give").Invoke(liveMana, [cost - 37]);
				Check(progress.GetText() == $"{cost}/{max}", "mission Chief reaches the exact casting cost");
				Check(slot.IsVisible() && !slot.IsDisabled() && slot.GetTooltipDesc() == FluentProvider.GetMessage("tooltip-ability-fall-out"),
					"the same ability slot can be reused by the live mission Chief");
				Finish();
			});
		});
	}

	static void ProbePrimarySelection(World world, Player player, TextFieldWidget entry)
	{
		var mapActors = world.WorldActor.Trait<SpawnMapActors>().Actors;
		var controller = Ui.Root.Get("INTERACTION_CONTROLLER");
		Check(controller.GetType().Name == "PwWorldInteractionControllerWidget"
			&& controller.Parent.Children.SkipWhile(w => w != controller).OfType<ViewportControllerWidget>().Any(),
			"primary controller occupies the stock world input slot below the viewport");
		// Match the authenticated reference's placed units by type and initial map cell.
		var worker = mapActors["Unit35"];
		var hero = mapActors["Unit128"];
		var east = mapActors["Unit56"];
		var west = mapActors["Unit37"];
		Actor[] actors = [worker, hero, east, west];
		Check(actors.All(a => a.Owner == player) && worker.Info.Name == "primitive-buildman"
			&& hero.Info.Name == "primitive-chief" && east.Info.Name == "primitive-powerman" && west.Info == east.Info,
			"tick 922 and 934 actor mapping resolves to the local campaign actors");
		Check(actors.Select(a => a.ActorID).SequenceEqual(actors.Select(a => a.ActorID).Order()),
			"mapped actor IDs follow the authenticated reference chain");

		var renderer = (WorldRenderer)typeof(Game).GetField("worldRenderer", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
		var viewport = renderer.Viewport;
		viewport.Center(actors);
		// Match the reference framing: the third spear fighter is just beyond the right edge.
		var third = mapActors["Unit57"];
		var right = (renderer.ScreenPxPosition(east.CenterPosition).X + renderer.ScreenPxPosition(third.CenterPosition).X) / 2;
		viewport.Scroll(new System.Numerics.Vector2((right - viewport.BottomRight.X) * viewport.Zoom, 0), false);
		world.ScreenMap.TickRender();
		int2 Point(Actor a) => viewport.WorldToViewPx(renderer.ScreenPxPosition(a.CenterPosition));

		void Mouse(MouseInputEvent kind, int2 location, Modifiers modifiers) =>
			Sync.RunUnsynced(world, () => Ui.HandleInput(new MouseInput(kind, MouseButton.Left, location, int2.Zero, modifiers, 1)));
		void ClickAt(int2 p, Modifiers modifiers)
		{
			Mouse(MouseInputEvent.Down, p, modifiers);
			Mouse(MouseInputEvent.Up, p, modifiers);
		}

		void Click(Actor a, Modifiers modifiers = Modifiers.None) => ClickAt(Point(a), modifiers);

		void DragBetween(int2 a, int2 b)
		{
			Mouse(MouseInputEvent.Down, a, Modifiers.None);
			Mouse(MouseInputEvent.Move, b, Modifiers.None);
			Mouse(MouseInputEvent.Up, b, Modifiers.None);
		}

		void Drag(bool reverse, params Actor[] members)
		{
			var points = members.Select(Point).ToArray();
			var a = new int2(points.Min(p => p.X) - 6, points.Min(p => p.Y) - 6);
			var b = new int2(points.Max(p => p.X) + 6, points.Max(p => p.Y) + 6);
			if (reverse)
				(a, b) = (b, a);
			DragBetween(a, b);
		}

		void Group(Keycode key, Modifiers modifiers = Modifiers.None)
		{
			Check(Sync.RunUnsynced(world, () => Ui.HandleKeyPress(new KeyInput
				{ Event = KeyInputEvent.Down, Key = key, Modifiers = modifiers, MultiTapCount = 1 })),
				$"group hotkey accepted {key} {modifiers}");
			Sync.RunUnsynced(world, () => Ui.HandleKeyPress(new KeyInput { Event = KeyInputEvent.Up, Key = key, Modifiers = modifiers }));
		}

		void Selection(string label, params Actor[] expected)
		{
			Check(expected.ToHashSet().SetEquals(world.Selection.Actors),
				$"{label} membership (actual {string.Join(",", world.Selection.Actors.Select(a => a.ActorID))})");
		}

		var scoreMethod = world.Selection.GetType().GetMethod("Score", BindingFlags.NonPublic | BindingFlags.Static);
		uint Score(Actor a) => (uint)scoreMethod.Invoke(null, [a]);

		void Primary(string label, Actor expected)
		{
			var primary = world.Selection.GetType().GetProperty("Primary", BindingFlags.Instance | BindingFlags.NonPublic);
			Check((Actor)primary.GetValue(world.Selection) == expected,
				expected == null ? $"{label} primary is empty" : $"{label} primary is actor {expected.ActorID}");
		}

		if (Mode == "opw32-primary-empty")
		{
			void Empty(string label)
			{
				Selection(label);
				Primary(label, null);
			}

			var corner = new int2(250, 200);
			var opposite = new int2(325, 225);
			var worldCorner = viewport.ViewToWorldPx(corner);
			var worldOpposite = viewport.ViewToWorldPx(opposite);
			Check(controller.EventBounds.Contains(corner) && controller.EventBounds.Contains(opposite)
				&& world.Map.Contains(viewport.ViewToWorld(corner)) && world.Map.Contains(viewport.ViewToWorld(opposite))
				&& (worldCorner - worldOpposite).Length > Game.Settings.Game.SelectionDeadzone
				&& !world.ScreenMap.ActorsAtMouse(worldCorner).Any()
				&& !world.ScreenMap.ActorsInMouseBox(worldCorner, worldOpposite).Any(), "empty terrain input fixture");

			Empty("initial selection");
			ClickAt(corner, Modifiers.None);
			Empty("click on empty terrain");
			Click(worker);
			Selection("before empty drag", worker);
			Primary("before empty drag", worker);
			DragBetween(corner, opposite);
			Empty("drag on empty terrain");
			Click(worker);
			Selection("before empty click", worker);
			ClickAt(corner, Modifiers.None);
			Selection("empty click retains the worker", worker);
			Primary("empty click retains the worker", worker);

			// Opw41TargetFeedback: an empty click clears a lone building.
			var sanctuary = mapActors["Unit58"];
			Click(sanctuary);
			Selection("before clearing the lone Sanctuary", sanctuary);
			ClickAt(corner, Modifiers.None);
			Empty("empty click clears the lone Sanctuary");
			Click(worker);
			Selection("before toggling the last actor", worker);
			Click(worker, Modifiers.Shift);
			Empty("Shift-click clears the last actor");

			Click(worker);
			Selection("before unused group recall", worker);
			Group(Keycode.NUMBER_1);
			Empty("unused group recall");

			Click(east);
			Selection("before saving group 2", east);
			Group(Keycode.NUMBER_2, Modifiers.Ctrl);
			Click(west);
			Selection("before saving group 3", west);
			Group(Keycode.NUMBER_3, Modifiers.Ctrl);
			Check(world.ControlGroups.GetActorsInControlGroup(1).SequenceEqual([east])
				&& world.ControlGroups.GetActorsInControlGroup(2).SequenceEqual([west]), "saved groups each have one actor");
			world.AddFrameEndTask(w => w.Remove(east));
			west.Dispose();
			AtTick(world, world.WorldTick + 2, () =>
			{
				Check(!east.IsInWorld && !east.Disposed && west.Disposed, "group members removed and disposed respectively");
				Empty("selection after selected actor was disposed");
				Click(worker);
				Selection("before recall of removed actor", worker);
				Group(Keycode.NUMBER_2);
				Empty("recall after removal of the last group actor");
				Click(worker);
				Selection("before recall of disposed actor", worker);
				Group(Keycode.NUMBER_3);
				Empty("recall after disposal of the last group actor");
				Finish();
			});
			return;
		}

		static (int Current, int Max) HP(Actor a) => (a.Trait<Health>().HP, a.Trait<Health>().MaxHP);
		void PowerTarget(string label, Actor recipient, Action next)
		{
			var before = actors.Select(HP).ToArray();
			Submit(entry, Power);
			AtTick(world, world.WorldTick + 10, () =>
			{
				for (var i = 0; i < actors.Length; i++)
				{
					var delta = actors[i] == recipient ? 100 : 0;
					var expected = (before[i].Current + delta, before[i].Max + delta);
					var actual = HP(actors[i]);
					var report = $"{label} actor {actors[i].ActorID} HP {before[i]} -> {actual}, expected {expected}";
					if (actual != expected)
					{
						Game.EndTest(RunStatus.TestFailed, $"PRIMARY RECIPIENT FAIL {report}");
						return;
					}

					Console.WriteLine($"CHECK PASS {report}");
				}

				next();
			});
		}

		void Store(Keycode key, Actor first, Actor second)
		{
			Click(first);
			Click(second, Modifiers.Shift);
			Selection("assembled group", first, second);
			Primary("assembled group", first);
			Group(key, Modifiers.Ctrl);
		}

		if (Mode is "opw32-primary-equal-east" or "opw32-primary-equal-west")
		{
			Check(HP(east) == HP(west) && Score(east) == Score(west), $"tick 934 spear pair tied at {Score(east)}");
			var eastFirst = Mode == "opw32-primary-equal-east";
			Store(Keycode.NUMBER_1, eastFirst ? east : west, eastFirst ? west : east);
			Click(worker);
			Selection("before equal-score recall", worker);
			Group(Keycode.NUMBER_1);
			Selection("tick 934 equal-score recall", east, west);
			Primary("tick 934 equal-score recall", east);
			PowerTarget(Mode, east, Finish);
			return;
		}

		(string Label, Action Select, Actor Recipient, Actor[] Members)[] cases =
		[
			("single click", () => Click(hero), hero, [hero]),
			("Ctrl-click east", () => Click(east, Modifiers.Ctrl), east, [east, west]),
			("Ctrl-click west", () => Click(west, Modifiers.Ctrl), west, [east, west]),
			("forward mixed drag", () => Drag(false, hero, east, west), hero, [hero, east, west]),
			("reverse mixed drag", () => Drag(true, hero, east, west), hero, [hero, east, west]),
			("recall worker-first hero group", () =>
			{
				Store(Keycode.NUMBER_1, worker, hero);
				Click(east);
				Group(Keycode.NUMBER_1);
			}, hero, [worker, hero]),
			("recall hero-first worker group", () =>
			{
				Store(Keycode.NUMBER_2, hero, worker);
				Click(east);
				Group(Keycode.NUMBER_2);
			}, hero, [worker, hero]),
			("first worker power", () =>
			{
				Store(Keycode.NUMBER_3, worker, east);
				Click(hero);
				Group(Keycode.NUMBER_3);
				Selection("first recall before worker score change", worker, east);
				Check(Score(east) > Score(worker), $"first recall scores {Score(worker)}/{Score(east)}");
				Primary("first recall before worker score change", east);
				Click(worker);
			}, worker, [worker]),
			("second worker power", () => Click(worker), worker, [worker]),
			("recall after worker score change", () =>
			{
				Check(Score(worker) > Score(east), $"second recall scores {Score(worker)}/{Score(east)}");
				Group(Keycode.NUMBER_3);
			}, worker, [worker, east]),
			("wide mixed drag", () => Drag(false, worker, hero, east, west), hero, [worker, hero, east, west]),
			("west power after tied spear drag", () =>
			{
				Drag(false, east, west);
				Selection("tied spear drag", east, west);
				Check(Score(east) == Score(west), $"spear drag tie at {Score(east)}");
				Primary("tied spear drag", east);
				Click(west);
			}, west, [west]),
			("spear drag after west score change", () =>
			{
				Check(Score(west) > Score(east), $"spear drag scores {Score(east)}/{Score(west)}");
				Drag(false, east, west);
			}, west, [east, west]),
		];

		void Run(int i)
		{
			if (i == cases.Length)
			{
				Finish();
				return;
			}

			var (label, select, recipient, members) = cases[i];
			select();
			Selection(label, members);
			Primary(label, recipient);
			// Boost the fixture actor in isolation so this sequence tests primary selection independently of cheat targeting.
			Click(recipient);
			Selection(label + " boost", recipient);
			PowerTarget(label, recipient, () => Run(i + 1));
		}

		Run(0);
	}

	static void Submit(TextFieldWidget entry, string text)
	{
		entry.Text = text;
		Check(entry.OnEnterKey(default) && entry.Text.Length == 0, $"chat submits and closes for {text}");
	}

	static void AtTick(World world, int tick, Action check)
	{
		Game.RunAfterDelay(1, () =>
		{
			if (world.WorldTick >= tick)
				check();
			else
				AtTick(world, tick, check);
		});
	}

	static void Check(bool condition, string name)
	{
		if (!condition)
			throw new InvalidOperationException(name);

		Console.WriteLine($"CHECK PASS {name}");
	}

	static void Finish()
	{
		Game.Disconnect();
		hosted?.Shutdown();
		Game.EndTest(RunStatus.Success, $"RELEASE_CHEATS_FIXTURE {Mode} PASS");
	}
}
