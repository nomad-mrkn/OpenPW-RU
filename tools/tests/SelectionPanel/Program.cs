using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using OpenRA;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Network;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;

Console.OutputEncoding = Encoding.UTF8;
var (engine, modSearchPaths, support, log) = (args[0], args[1], args[2], args[3]);
var capturePortraits = args.Skip(4).Contains("--capture-portraits");
var badgeCheck = Array.IndexOf(args, "--level-badges");
const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
foreach (var field in new[] { "systemSupportPath", "modernUserSupportPath", "legacyUserSupportPath" })
	typeof(Platform).GetField(field, PrivateStatic).SetValue(null, support);
var tick = typeof(Game).GetMethod("LogicTick", PrivateStatic);
var orderManager = typeof(Game).GetField("OrderManager", PrivateStatic);
OrderManager Manager() => (OrderManager)orderManager.GetValue(null);
typeof(Game).GetMethod("Initialize", PrivateStatic).Invoke(null,
	[new Arguments([
		"Game.Mod=pw", capturePortraits ? "Game.Platform=Default" : "Game.Platform=Null",
		"Game.FetchNews=false", "Game.EnableDiscordService=false",
		"Debug.CheckVersion=false", "Game.IntroductionPromptVersion=2", "Debug.SystemInformationVersionPrompt=999",
		$"Engine.EngineDir={engine}", $"Engine.SupportDir={support}", $"Engine.ModSearchPaths={modSearchPaths}",
		$"Engine.LogDir={log}", $"Engine.ReplayDir={log}",
	])]);

World world = null;
Widget commands = null;
Widget selection = null;
Widget[] cells = null;
Widget[] orders = null;
Widget guard = null;
Widget hold = null;
const string Attack = "Атаковать";
const string Hunt = "Охота (выкл.)";
const string Patrol = "Патрулировать";
const string Guard = "Охранять";
const string Hold = "Удерживать позицию";
const string Disguise = "Маскировка динозавров";

try
{
	if (badgeCheck >= 0)
	{
		Check(capturePortraits, "The level badge check requires the windowed renderer for live portrait pixels");
		RunLevelBadgeChecks(args[badgeCheck + 1]);
		Game.Disconnect();
		Game.Exit();
		typeof(Game).GetMethod("Run", PrivateStatic).Invoke(null, null);
		Check(!Directory.EnumerateFiles(log, "exception*.log", SearchOption.AllDirectories).Any(), "No exception logs");
		Console.WriteLine("OPW35A_LEVEL_BADGE_FOCUSED PASS");
		Environment.Exit(0);
	}

	if (args.Skip(4).Contains("--portrait-health"))
	{
		RunPortraitHealthChecks();
		if (capturePortraits)
		{
			Game.Exit();
			typeof(Game).GetMethod("Run", PrivateStatic).Invoke(null, null);
		}

		Console.WriteLine("OPW41_PORTRAIT_HEALTH_TINT_FOCUSED PASS");
		Environment.Exit(0);
	}

	RunChecks();
	Console.WriteLine("OPW36_SELECTION_PANEL_FOCUSED PASS");
	Environment.Exit(0);
}
catch (Exception error)
{
	Console.Error.WriteLine(error);
	Environment.Exit(1);
}

void RunLevelBadgeChecks(string referenceDirectory)
{
	StartMission("elf", "ELF");
	var actor = Find("elf-whiteelf");
	var teammate = Find("elf-redelf");
	var health = actor.Trait<IHealth>();
	dynamic levels = Trait(actor, "PwLevels");
	Check(levels.Level == 0 && health.HP == health.MaxHP, "WhiteElf starts at displayed level 1 and full HP");
	Widget groupCard = null;
	for (var level = 1; level <= 10; level++)
	{
		if (level > 1)
			levels.GiveExperience((int)levels.ExperiencePerLevel);
		Check(levels.Level == level - 1, $"Earned displayed level {level}");
		Select(actor);
		CheckBadge("single", selection, selection.Get("PORTRAIT"), level, 50, 30, 30, 17, 266 + level);
		Select(actor, teammate);
		groupCard = selection.Get($"UNIT_{Array.IndexOf(world.Selection.Actors.ToArray(), actor)}");
		CheckBadge("group", groupCard, groupCard.Get("ICON"), level, 38, 23, 24, 15, 256 + level);
		Check(groupCard.RenderBounds.Contains(groupCard.Get("LEVEL_BADGE").RenderBounds) &&
			groupCard.Children.Count == 4 && groupCard.Get("ICON").IsVisible(), "Group card fits the portrait, badge and mana widgets");
		var otherCard = selection.Get($"UNIT_{Array.IndexOf(world.Selection.Actors.ToArray(), teammate)}");
		Check(((dynamic)otherCard.Get("LEVEL_BADGE")).GetImageName() == "1", "The teammate retains its own level");
	}

	var badgeBounds = groupCard.Get("LEVEL_BADGE").RenderBounds;
	Press(groupCard, new int2(badgeBounds.Left + badgeBounds.Width / 2, badgeBounds.Top + badgeBounds.Height / 2));
	Check(world.Selection.Actors.Single() == actor, "Clicking the badge narrows the group to its actor");

	void CheckBadge(string form, Widget card, Widget portraitWidget, int level, int portraitSize, int x, int y, int size, int member)
	{
		dynamic badge = card.Get("LEVEL_BADGE");
		dynamic portrait = portraitWidget;
		Check(card.IsVisible() && portraitWidget.IsVisible() && badge.IsVisible() && !badge.Get("VALUE").IsVisible(),
			$"{form} level {level} shows the sprite");
		var imageName = (string)badge.GetImageName();
		Check(imageName == level.ToString(CultureInfo.InvariantCulture), $"{form} badge uses current level {level}");
		var sprite = ChromeProvider.GetImage((string)badge.ImageCollection, imageName);
		Check(sprite.Bounds.Width == size && sprite.Bounds.Height == size, $"{form} level {level} native dimensions");
		using var referenceStream = File.OpenRead(Path.Combine(referenceDirectory, $"frame-{member}.png"));
		var reference = new Png(referenceStream);
		Check(reference.Width == size && reference.Height == size && reference.PixelStride is 3 or 4, $"Reference {member} format");
		var pixels = ReadPortrait(sprite);
		for (var i = 0; i < size * size; i++)
		{
			var p = i * reference.PixelStride;
			Check(pixels[4 * i] == reference.Data[p + 2] && pixels[4 * i + 1] == reference.Data[p + 1] &&
				pixels[4 * i + 2] == reference.Data[p] && pixels[4 * i + 3] == (reference.PixelStride == 4 ? reference.Data[p + 3] : 255),
				$"{form} level {level} member {member}, pixel ({i % size}, {i / size})");
		}

		var healthy = (Sprite)portrait.GetSprite();
		var scale = (float)portrait.GetScale();
		var artWidth = healthy.Size.X * scale;
		var artHeight = healthy.Size.Y * scale;
		var bounds = portraitWidget.RenderBounds;
		var (left, top) = (bounds.X + (bounds.Width - artWidth) / 2, bounds.Y + (bounds.Height - artHeight) / 2);
		int X(int n) => (int)Math.Round(left + n * (artWidth / portraitSize), MidpointRounding.AwayFromZero);
		int Y(int n) => (int)Math.Round(top + n * (artHeight / portraitSize), MidpointRounding.AwayFromZero);
		var expected = Rectangle.FromLTRB(X(x), Y(y), X(x + size), Y(y + size));
		Check((Rectangle)badge.RenderBounds == expected, $"{form} level {level} badge is at its portrait-relative position");
		Console.WriteLine($"{form} level {level}: member {member}, {size * size} exact pixels, bounds {expected}");

		if (level is not (1 or 10))
			return;

		Capture($"{form}-level-{level}-full");
		var normal = ReadPortrait(healthy);
		var injuredHp = health.MaxHP * 76 / 100;
		health.InflictDamage(actor, actor, new Damage(health.HP - injuredHp), true);
		Check(health.HP == injuredHp, $"{form} uses live damaged HP");
		var damaged = ReadPortrait((Sprite)portrait.GetSprite());
	var step = 31 - 31 * injuredHp / health.MaxHP;
		Check(damaged.Length == normal.Length && !damaged.SequenceEqual(normal), $"{form} portrait pixels change with HP");
		for (var p = 0; p < normal.Length; p += 4)
			Check(damaged[p] == normal[p] && damaged[p + 1] == normal[p + 1] && damaged[p + 3] == normal[p + 3] &&
			damaged[p + 2] == Math.Min(normal[p + 3], normal[p + 2] + step * normal[p + 3] / 31), $"{form} portrait red tint at pixel {p / 4}");
		Check(((string)badge.GetImageName()) == imageName && pixels.SequenceEqual(ReadPortrait(sprite)), $"{form} retains the badge at damaged HP");
		Capture($"{form}-level-{level}-hurt");
		health.InflictDamage(actor, actor, new Damage(health.HP - health.MaxHP), true);
		Check(health.HP == health.MaxHP && (Sprite)portrait.GetSprite() == healthy, $"{form} recovers its original portrait");

		void Capture(string name)
		{
			UpdatePanel();
			typeof(Game).GetMethod("RenderTick", PrivateStatic).Invoke(null, null);
			var screenshot = Path.Combine(log, $"{name}.png");
			Game.Renderer.SaveScreenshot(screenshot);
			Check(SpinWait.SpinUntil(() => new FileInfo(screenshot) is { Exists: true, Length: > 0 }, TimeSpan.FromSeconds(8)),
				$"{name} screenshot saved");
			Console.WriteLine(JsonSerializer.Serialize(new
			{
				Capture = name, health.HP, health.MaxHP, Member = member,
				Badge = new[] { expected.X, expected.Y, expected.Width, expected.Height },
				Portrait = new[] { left, top, artWidth, artHeight },
			}));
		}
	}
}

void RunPortraitHealthChecks()
{
	StartMission("elf", "ELF");
	var actor = Find("elf-whiteelf");
	var teammate = Find("elf-redelf");
	var health = actor.Trait<IHealth>();
	Check(health.HP == health.MaxHP, "The WhiteElf starts at full health");
	Select(actor);
	ExercisePortrait("single", selection.Get("PORTRAIT"));

	Select(actor, teammate);
	var group = Enumerable.Range(0, 2).Select(i => selection.Get($"UNIT_{i}")).ToArray();
	var whiteElf = group[Array.IndexOf(world.Selection.Actors.ToArray(), actor)];
	Check(((string)((dynamic)whiteElf).GetTooltipText()).Contains($"({health.HP}/{health.MaxHP}", StringComparison.Ordinal),
		"Group tooltip includes live health before optional mana");
	var other = group.Single(w => w != whiteElf).Get("ICON");
	ExercisePortrait("group", whiteElf.Get("ICON"), other);

	Game.Disconnect();
	if (!capturePortraits)
		Log.Dispose();
	Check(!Directory.EnumerateFiles(log, "exception*.log", SearchOption.AllDirectories).Any(), "No exception logs");

	void ExercisePortrait(string form, Widget widget, Widget other = null)
	{
		Check(widget.IsVisible(), $"{form} portrait is visible");
		Sprite ReadSprite(Widget portrait) => portrait == null ? null : ((dynamic)portrait).GetSprite();
		var healthy = ReadSprite(widget);
		var bounds = widget.RenderBounds;
		if (!capturePortraits)
		{
			// NullPlatform cannot read back uploaded atlas pixels. Seed an opaque
			// pixel in the CPU copy so this run also checks the red ramp.
			var data = healthy.Sheet.GetData();
			var p = 4 * (healthy.Bounds.Top * healthy.Sheet.Size.Width + healthy.Bounds.Left);
			data[p] = 33;
			data[p + 1] = 70;
			data[p + 2] = 75;
			data[p + 3] = 255;
		}

		var normal = ReadPortrait(healthy);
		Check(normal.Where((_, i) => i % 4 == 3).Any(a => a != 0), $"{form} has visible source pixels");
		var teammateSprite = ReadSprite(other);
		foreach (var (state, hp, red) in new[]
		{
			("healthy", health.MaxHP, 0),
			("intermediate", health.MaxHP * 52 / 100, 123),
			("critical", health.MaxHP * 16 / 100, 222),
			("recovered", health.MaxHP * 52 / 100, 123),
			("healed", health.MaxHP, 0),
		})
		{
			if (health.HP != hp)
				health.InflictDamage(actor, actor, new Damage(health.HP - hp), true);
			Check(health.HP == hp, $"{state} uses the actor's live HP");

			// Read the same sprite delegate that the widget draws, even before the next UI tick.
			var actual = ReadSprite(widget);
			var pixels = ReadPortrait(actual);
			var matches = pixels.Length == normal.Length;
			for (var p = 0; matches && p < pixels.Length; p += 4)
				matches = pixels[p] == normal[p] && pixels[p + 1] == normal[p + 1] && pixels[p + 3] == normal[p + 3]
					&& pixels[p + 2] == Math.Min(normal[p + 3], normal[p + 2] + red);

			Check(matches && (red == 0 ? actual == healthy : actual != healthy), $"{form} {state} uses the expected red step");
			Check(actual.Size == healthy.Size && widget.RenderBounds == bounds, $"{form} {state} retains portrait size and bounds");
			Check(ReadSprite(other) == teammateSprite, $"{form} {state} preserves the healthy teammate's portrait");
			if (capturePortraits)
			{
				UpdatePanel();
				typeof(Game).GetMethod("RenderTick", PrivateStatic).Invoke(null, null);
				var screenshot = Path.Combine(log, $"{form}-{state}.png");
				Game.Renderer.SaveScreenshot(screenshot);
				Check(SpinWait.SpinUntil(() => new FileInfo(screenshot) is { Exists: true, Length: > 0 },
					TimeSpan.FromSeconds(8)), $"{form} {state} screenshot saved");
			}

			Console.WriteLine($"{form} {state}: {health.HP}/{health.MaxHP}");
		}
	}
}

static byte[] ReadPortrait(Sprite sprite)
{
	Check(sprite?.Channel == TextureChannel.RGBA, "The existing portrait is a color sprite");
	var pixels = sprite.Sheet.GetData();
	var bounds = sprite.Bounds;
	var rowLength = 4 * bounds.Width;
	var result = new byte[rowLength * bounds.Height];
	for (var y = 0; y < bounds.Height; y++)
		Array.Copy(pixels, 4 * ((bounds.Top + y) * sprite.Sheet.Size.Width + bounds.Left), result, y * rowLength, rowLength);

	return result;
}

static bool MoraleVisible(Actor actor)
{
	dynamic glow = actor.TraitsImplementing<object>().Single(t => t.GetType().Name == "WithIdleOverlay"
		&& ((dynamic)t).Info.Image == "spell-morale" && ((dynamic)t).Info.Sequence == "effect");
	return !glow.IsTraitDisabled;
}

void RunChecks()
{
	StartMission("primitive", "PRI");
	var chief = Find("primitive-chief");
	var fighters = world.Actors.Where(a => a.Owner == world.LocalPlayer && a.Info.Name == "primitive-powerman")
		.OrderBy(a => (a.CenterPosition - chief.CenterPosition).HorizontalLengthSquared).ToArray();
	var nearby = fighters.First();
	WaitFor(() => MoraleVisible(nearby), "P01 starts with Morale on the nearest Powerman");
	Check(!MoraleVisible(chief) && !MoraleVisible(fighters.Last()), "No self or distant Morale ring");
	Select(chief);
	dynamic moraleLabel = selection.Get("MORALE");
	Check(moraleLabel.IsVisible() && (string)moraleLabel.GetText() == FluentProvider.GetMessage("label-tag-morale"),
		"The Chief shows the localized Morale row below combat stats");
	Check(moraleLabel.RenderBounds.Top >= selection.Get("ATTACK").RenderBounds.Bottom,
		"Morale sits below attack and armour");
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, "Радиоактивное заражение");
	Check(!Enabled(5), "Fall out is visible but locked before research");
	var health = chief.Trait<IHealth>();
	var initialHp = health.HP;
	CheckStat("Здоровье", "label-stat-hp", "hp", initialHp, health.MaxHP);
	chief.InflictDamage(chief, new Damage(15));
	UpdatePanel();
	Check(health.HP < initialHp, "The selected Chief took damage");
	CheckStat("Здоровье", "label-stat-hp", "hp", health.HP, health.MaxHP);

	dynamic mana = Trait(chief, "PwMana");
	int capacity = mana.Max;
	int previousMana = mana.Mana;
	CheckStat("Мана", "label-stat-mana", "mana", previousMana, capacity);
	Check(mana.Spend(previousMana), "The Chief spends mana through PwMana");
	UpdatePanel();
	CheckStat("Мана", "label-stat-mana", "mana", 0, capacity);
	Console.WriteLine("Primitive health damage and mana spending refreshed the selected actor");

	Select(chief, nearby);
	Check(!moraleLabel.IsVisible() && MoraleVisible(nearby), "A group hides the Morale row and keeps the world ring");
	Select(nearby);
	Check(!moraleLabel.IsVisible() && MoraleVisible(nearby), "The recipient keeps the ring without the Chief's Morale row");
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold);
	CheckNoMana();
	Press(orders[0]);
	Check(world.OrderGenerator.GetType().Name == "PwAttackMoveOrderGenerator", "Attack still targets the map");
	Press(orders[2]);
	Check(world.OrderGenerator.GetType().Name == "PatrolOrderGenerator", "Patrol still targets the map");
	Press(guard);
	Check(world.OrderGenerator.GetType().Name != "PatrolOrderGenerator", "Guard clears pending map targeting");

	var builder = Find("primitive-buildman");
	Select(builder);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, null, null, null, "Базовые здания", "Военные здания");
	CheckNoMana();
	Press(cells[8]);
	UpdatePanel();
	Check(OccupiedBuildChoices() == 2, "Base buildings opens the economy choices");
	var availableBuild = cells.Skip(5).FirstOrDefault(w => w.IsVisible() && w != cells[8] && w != cells[9]
		&& !((dynamic)w).IsDisabled());
	Check(availableBuild != null, "An available economy building remains buildable");
	Press(availableBuild);
	Check(world.OrderGenerator.GetType().Name == "BuildAtCellOrderGenerator", "The chosen building enters placement mode");
	Press(cells[9]);
	UpdatePanel();
	Check(OccupiedBuildChoices() == 8, "War buildings exposes every remaining BuildMan choice");
	Press(cells[9]);
	UpdatePanel();
	Check(OccupiedBuildChoices() == 0, "The open category toggles closed");
	Select(Find("primitive-sanctuary"));
	Check(cells.Any(w => w.IsVisible()) && orders.All(w => !w.IsVisible()), "Buildings retain the production palette");

	StartMission("elf", "ELF");
	var white = Find("elf-whiteelf");
	Select(white);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, "Щит", "Массовый щит");
	Check(!Enabled(5) && !Enabled(6), "Both WhiteElf spells are visible while level-locked");
	CheckStat("Мана", "label-stat-mana", "mana", 100, 100);
	dynamic levels = Trait(white, "PwLevels");
	levels.GiveExperience((int)levels.ExperiencePerLevel);
	UpdatePanel();
	Check(Enabled(5) && !Enabled(6), "Internal level 1 unlocks Shield first");
	levels.GiveExperience(2 * (int)levels.ExperiencePerLevel);
	UpdatePanel();
	Check(Enabled(5) && Enabled(6), "Internal level 3 unlocks Mass temper");
	Press(cells[5]);
	Check(world.OrderGenerator.GetType().Name == "AbilityOrderGenerator", "Shield retains unit targeting");
	Sync.RunUnsynced(world, world.CancelInputMode);

	var red = Find("elf-redelf");
	Select(red);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, "Молния");
	Check(!Enabled(5), "Thunder bolt is visible while level-locked");
	levels = Trait(red, "PwLevels");
	levels.GiveExperience((int)levels.ExperiencePerLevel);
	UpdatePanel();
	Check(Enabled(5), "Internal level 1 unlocks Thunder bolt");

	// Use the live PwMana trait with a zero-capacity rule value. Restore the shared actor info immediately.
	var redMana = Trait(red, "PwMana");
	var manaInfo = redMana.GetType().GetField("info", PrivateInstance).GetValue(redMana);
	var maxField = manaInfo.GetType().GetField("Max");
	var configuredMax = (int)maxField.GetValue(manaInfo);
	try
	{
		maxField.SetValue(manaInfo, 0);
		Check(((dynamic)redMana).Max == 0, "The test actor has a mana trait with zero capacity");
		UpdatePanel();
		CheckNoMana();
	}
	finally
	{
		maxField.SetValue(manaInfo, configuredMax);
	}

	StartMission("tyrano", "TYR");
	Select(Find("tyrano-masos"));
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold);
	CheckNoMana();
	Select(Find("tyrano-velocis"));
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, Disguise);
	CheckNoMana();
	Select(Find("tyrano-dilophos"));
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold, Disguise);
	Check(!Enabled(5), "Disguise is visible but locked before research");
	CheckNoMana();

	StartMission("demon", "DEMON");
	Select(Find("demon-skeleton"));
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold);
	CheckStat("Очки убийств", "label-stat-kp", "hp", world.Selection.Actors.Single().Trait<IHealth>().HP,
		world.Selection.Actors.Single().Trait<IHealth>().MaxHP);
	CheckNoMana();
	var zombie = Find("demon-risezombie1");
	Select(zombie);
	CheckGrid(Attack, Hunt, Patrol, Guard, Hold);
	CheckNoMana();
	Press(hold);
	WaitFor(() => ((dynamic)hold).IsHighlighted(), "Hold executes through Orders slot 3");
	Check(((dynamic)hold).IsHighlighted(), "Hold shows the active position mode");
	Press(orders[0]);
	var targeting = world.OrderGenerator;
	zombie.Dispose();
	world.Tick();
	Check(zombie.Disposed && !((dynamic)hold).IsHighlighted(), "Hold ignores a disposed actor before the next panel tick");
	var pending = (List<Order>)typeof(OrderManager).GetField("localOrders", PrivateInstance).GetValue(Manager());
	var orderCount = pending.Count;
	Press(guard);
	Press(hold);
	Check(pending.Count == orderCount && world.OrderGenerator == targeting, "Stale Guard and Hold keep pending targeting and submit no order");
	Select();
	CheckGrid();
	CheckNoMana();
	Check(!selection.Get("HEALTH_VALUE").IsVisible(), "Empty selection hides the health value");

	Game.Disconnect();
	Log.Dispose();
	Check(!Directory.EnumerateFiles(log, "exception*.log", SearchOption.AllDirectories).Any(), "No exception logs");
}

void StartMission(string mission, string tribe)
{
	if (world != null)
	{
		Game.Disconnect();
		Ui.ResetAll();
		Game.LoadShellMap();
	}

	foreach (var id in new[] { "SINGLEPLAYER_BUTTON", "CAMPAIGN_BUTTON", $"TRIBE_{tribe}", "MISSION_01", "STARTGAME_BUTTON" })
	{
		dynamic button = Ui.Root.Get(id);
		Check(button.IsVisible() && !button.IsDisabled(), $"{id} is available");
		button.OnClick();
	}

	var map = Game.ModData.MapCache.Single(m => m.Path != null && Path.GetFileName(m.Path.TrimEnd('/', '\\')) == $"{mission}-01");
	WaitFor(() => Manager().World?.Map.Uid == map.Uid && Manager().World.WorldTick > 0, $"{mission} mission starts");
	world = Manager().World;
	commands = Ui.Root.Get("COMMAND_PANEL");
	selection = Ui.Root.Get("SELECTION_PANEL");
	// The first six logical widgets are Orders. Read their positions in stock screen order.
	orders = new[] { 0, 1, 2, 4, 3, 5 }.Select(i => commands.Get($"SLOT_{i}")).ToArray();
	cells = Enumerable.Range(6, 16).Select(i => commands.Get($"SLOT_{i}")).ToArray();
	guard = orders[3];
	hold = orders[4];
}

void CheckGrid(params string[] labels)
{
	Check(cells.Take(8).All(w => w.RenderBounds.Top == cells[0].RenderBounds.Top)
		&& cells.Skip(8).All(w => w.RenderBounds.Top == cells[8].RenderBounds.Top)
		&& cells[8].RenderBounds.Top > cells[0].RenderBounds.Top, "The command grid has two rows of eight");
	for (var i = 0; i < 8; i++)
	{
		Check(cells[i].RenderBounds.Left == cells[i + 8].RenderBounds.Left
			&& (i == 0 || cells[i].RenderBounds.Left >= cells[i - 1].RenderBounds.Right), $"Column {i + 1} aligns without overlap");
	}

	foreach (var (position, cell) in orders.Zip(cells))
	{
		if (PositionVisible(position))
			Check(position.RenderBounds == cell.RenderBounds && !cell.IsVisible(), $"{position.Id} occupies its grid cell");
	}

	for (var index = 0; index < cells.Length; index++)
	{
		var control = index < orders.Length && PositionVisible(orders[index]) ? orders[index] : cells[index];
		var expected = labels.ElementAtOrDefault(index);
		var actual = control.IsVisible() ? (string)((dynamic)control).GetTooltipText() : null;
		Check(expected == null ? actual == null : actual?.StartsWith(expected, StringComparison.Ordinal) == true,
			$"{world.LocalPlayer.Faction.InternalName}, slot {index + 1}: expected {expected ?? "<empty>"}, found {actual ?? "<empty>"}");
	}

	Console.WriteLine($"{world.LocalPlayer.Faction.InternalName}: {world.Selection.Actors.SingleOrDefault()?.Info.Name ?? "empty"} grid verified");
}

Actor Find(string type) => world.Actors.First(a => a.Owner == world.LocalPlayer && a.Info.Name == type);
static object Trait(Actor actor, string type) => actor.TraitsImplementing<object>().Single(t => t.GetType().Name == type);
static bool PositionVisible(Widget widget) => widget.Parent.IsVisible() && widget.IsVisible();
bool Enabled(int index) => cells[index].IsVisible() && !((dynamic)cells[index]).IsDisabled();
int OccupiedBuildChoices() => cells.Skip(5).Count(w => w.IsVisible()) - 2;
void CheckNoMana() => Check(!selection.Get("MANA_VALUE").IsVisible(), "Mana value is hidden");
void CheckStat(string caption, string key, string amountName, int amount, int max)
{
	var expected = FluentProvider.GetMessage(key, amountName, amount, "max", max);
	dynamic label = selection.Get(amountName == "mana" ? "MANA_VALUE" : "HEALTH_VALUE");
	Check(label.IsVisible() && (string)label.GetText() == $"{amount}/{max}" &&
		expected.StartsWith(caption, StringComparison.Ordinal) && ((string)label.GetTooltipText()).StartsWith(expected + "\n", StringComparison.Ordinal),
		$"Expected numeric value and localized tooltip for {expected}");
}

void Select(params Actor[] actors)
{
	world.Selection.Combine(world, actors, false, false);
	UpdatePanel();
}

void UpdatePanel() => Sync.RunUnsynced(world, Ui.Tick);

void Press(Widget button, int2? position = null)
{
	Check(button.IsVisible() && !((dynamic)button).IsDisabled(), $"{button.Id} visible and enabled");
	var input = new DefaultInputHandler(world);
	var bounds = button.RenderBounds;
	var point = position ?? new int2(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
	input.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.None, point, default, Modifiers.None, 0));
	input.OnMouseInput(new MouseInput(MouseInputEvent.Down, MouseButton.Left, point, default, Modifiers.None, 1));
	Check(button.HasMouseFocus, $"{button.Id} receives input at {point}");
	input.OnMouseInput(new MouseInput(MouseInputEvent.Up, MouseButton.Left, point, default, Modifiers.None, 1));
}

void WaitFor(Func<bool> ready, string condition)
{
	var timer = Stopwatch.StartNew();
	while (!ready() && timer.Elapsed < TimeSpan.FromSeconds(10))
	{
		tick.Invoke(null, null);
		Thread.Sleep(10);
	}

	Check(ready(), condition);
}

static void Check(bool success, string condition)
{
	if (!success)
		throw new InvalidOperationException(condition);
}
