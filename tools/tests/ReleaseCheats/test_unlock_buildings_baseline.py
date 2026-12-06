"""Offline source compatibility check for OPW-40e on the published v0.5-RU pin."""

import hashlib
import json
import os
import re
import subprocess
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parents[3]
SOURCE = "1a0def40bb66e80de4187a261de5910069982cc7"
TREE = "8c0e6aaa04f2130b9a3e67ea74d8de207bc0efd4"
ENGINE = "a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697"
PR_BASE = "ab90a6c4e151d2f5a1c48c4dad515f029191c9f4"
PR_HEAD = "f69f9c9ac2e7ed2065d9ef772532b0199af80dbf"
PHRASE = "unlock buildings."
INPUTS = {
    "tick1374-20261206/operator-backlog-post-v05.md": "ab634612f22a6c9ff5c4a55495471ed350872d64a6f9487ca14e391794d0db4d",
    "tick1371-20261206/coverage.json": "ab99d5e81d209f918f243d948d0c6d69e5d944a320ee10cd7cf3c3c5f3ba56be",
    "tick1369-20261206/briefing-requirement-binding.json": "658df6883ed678a30a3e711a43974f517b8fa65c7ffbb827b85406ceacf60df5",
    "tick1374-20261206/lane-plan.json": "ddaf66196f19990349a49e06d9f04379c41cbe8d1fc21b064360187d9d0441ef",
    "tick1349-20261206/pr78-publication.json": "5ad58f2752008bb871cc60f12d9dff75405ff3aa49395c68e094e0bef9c2ee62",
    "tick840-20261202/replay-authentication.json": "130e9e4e02d8de54adef3c22d94e4f22c14f80c50434c9fa678b1843b5c5d204",
}
CHEAT = "OpenRA.Mods.Pw/Traits/PwReleaseCheats.cs"
SESSION = "OpenRA.Mods.Pw/ServerTraits/PwPrivateCheatSession.cs"
CHAT = "OpenRA.Mods.Pw/Widgets/Logic/PwReleaseCheatChatLogic.cs"
BUILDER = "OpenRA.Mods.Pw/Traits/Builder.cs"
PANEL = "OpenRA.Mods.Pw/Widgets/Logic/CommandPanelLogic.cs"
HUD_LAYOUT = "mods/pw/chrome/layouts/ingame-player.yaml"


def git(*args):
    return subprocess.run(
        ["git", *args], cwd=ROOT, check=True, capture_output=True, timeout=10,
    ).stdout.decode("utf-8").rstrip()


def source(path, revision=SOURCE):
    return git("show", f"{revision}:{path}")


def engine_source(path):
    return (Path(os.environ["OPW40_ENGINE_SOURCE"]) / path).read_text(encoding="utf-8-sig")


def retained(path):
    data = (Path(os.environ["OPW40_COORDINATOR_RUNTIME"]) / path).read_bytes()
    assert hashlib.sha256(data).hexdigest() == INPUTS[path], path
    return data.decode("utf-8-sig")


def contains(code, snippet):
    assert " ".join(snippet.split()) in " ".join(code.split()), snippet


def test_published_pin_and_item_9():
    assert git("rev-parse", f"{SOURCE}^{{tree}}") == TREE
    assert f'ENGINE_VERSION="{ENGINE}"' in source("mod.config").splitlines()
    assert engine_source("VERSION").strip() == ENGINE
    backlog_path = "tick1374-20261206/operator-backlog-post-v05.md"
    backlog = retained(backlog_path)
    item = backlog.split("## 9. ", 1)[1].split("## 10. ", 1)[0]
    assert f"`{PHRASE}`" in item
    assert "private/skirmish games only" in item
    assert "campaign building gating stays as it is" in item

    wave = json.loads(retained("tick1371-20261206/coverage.json"))
    assert wave["comparison"] == {"release": "v0.5-RU", "source": SOURCE, "tree": TREE, "engine": ENGINE}
    assert wave["wave_0"]["9"]["evidence"] == ["backlog"]
    assert wave["inputs"]["backlog"]["sha256"] == INPUTS[backlog_path]
    binding_path = "tick1369-20261206/briefing-requirement-binding.json"
    binding = json.loads(retained(binding_path))
    assert wave["inputs"]["binding"]["sha256"] == INPUTS[binding_path]
    assert (binding["source"], binding["approved_sha256"]) == (SOURCE, INPUTS[backlog_path])


def test_exact_ingame_chat_path_and_synchronized_order():
    assert re.search(r"Logic:.*LoadIngameChatLogic, PwReleaseCheatChatLogic", source(HUD_LAYOUT))
    contains(source(CHAT), 'var entry = widget.Get<TextFieldWidget>("CHAT_TEXTFIELD"); var submitChat = entry.OnEnterKey;')
    contains(source(CHAT), 'if (PwReleaseCheats.TrySubmit(world, entry.Text)) entry.Text = ""; return submitChat(input);')
    normal_chat = engine_source("OpenRA.Mods.Common/Widgets/Logic/Ingame/IngameChatLogic.cs")
    assert 'if (chatText.Text != "")' in normal_chat
    assert "orderManager.IssueOrder(Order.Chat(chatText.Text.Trim(), teamNumber));" in normal_chat
    contains(normal_chat, 'chatText.Text = ""; if (!isMenuChat) CloseChat();')

    cheat = source(CHEAT)
    contains(cheat, "var player = world.LocalPlayer; if (world.IsReplay || world.IsLoadingGameSave || !CanUseCheats(world, player)"
             " || !PwPrivateCheatSession.AllowsCheats(world)) return false; var subject = player.PlayerActor;")
    contains(cheat, 'switch (text) { case "eat berry berry.": order = new Order(BerryOrder, subject, false);')
    contains(cheat, "world.IssueOrder(order); return true;")
    assert PHRASE not in cheat
    order_manager = engine_source("OpenRA.Game/Network/OrderManager.cs")
    contains(order_manager, "if (order.IsImmediate) localImmediateOrders.Add(order); else localOrders.Add(order);")
    assert "Connection.Send(NetFrameNumber, localOrders);" in order_manager
    assert "UnitOrders.ProcessOrder(this, World, clientId, order);" in order_manager
    contains(engine_source("OpenRA.Game/Network/UnitOrders.cs"), "order.Subject.ResolveOrder(order);")


def test_private_session_and_resolver_recheck():
    assert "\tPwPrivateCheatSession\n" in source("mods/pw/mod.yaml")
    assert "\tPwReleaseCheats:\n" in source("mods/pw/rules/player.yaml")
    contains(engine_source("OpenRA.Game/Server/Server.cs"),
             "IsMultiplayer => Type == ServerType.Dedicated || Type == ServerType.Multiplayer;")
    game = engine_source("OpenRA.Game/Game.cs")
    assert "isSkirmish ? ServerType.Skirmish : ServerType.Local" in game
    assert 'om = JoinServer(CreateLocalServer(mapUID), "");' in game
    assert "Game.CreateLocalServer(map, isSkirmish: true)" in engine_source("OpenRA.Mods.Common/Widgets/Logic/MainMenuLogic.cs")

    session = source(SESSION)
    assert 'PrivateSessionOption = "pw-private-cheat-session";' in session
    contains(session, "if (server.IsMultiplayer) return; endpoint = server.GetEndpointForLocalConnection().ToString();"
             " PrivateEndpoints.TryAdd(endpoint, 0);")
    assert "PrivateEndpoints.TryRemove(endpoint, out _);" in session
    contains(session, "void INotifySyncLobbyInfo.LobbyInfoSynced(Server.Server server) { if (server.IsMultiplayer) return;")
    contains(session, "server.LobbyInfo.GlobalSettings.LobbyOptions.TryAdd(PrivateSessionOption, new Session.LobbyOptionState"
             " { Value = (server.GameSave?.LastOrdersFrame ?? 0).ToStringInvariant(), IsLocked = true, });")
    contains(session, "return world.Type == WorldType.Regular && world.LobbyInfo.NonBotClients.Count() == 1"
             " && Exts.TryParseInt32Invariant(cutoff, out var lastIneligibleFrame) && Game.NetFrameNumber > lastIneligibleFrame"
             " && (world.IsReplay || (Game.IsCurrentWorld(world) && CurrentServerSettings.Target is { } target"
             " && PrivateEndpoints.ContainsKey(target.ToString())));")
    cheat = source(CHEAT)
    contains(cheat, "var player = self.Owner;")
    contains(cheat, "if (order.OrderString is not (BerryOrder or PowerOrder or RevealOrder or StageOrder)"
             " || changingStage || !CanUseCheats(world, player)"
             " || (!world.IsReplay && player != world.LocalPlayer) || !PwPrivateCheatSession.AllowsCheats(world)) return;")
    contains(cheat, "return !world.IsGameOver && player is { IsBot: false, NonCombatant: false, WinState: WinState.Undefined };")
    contains(cheat, "case BerryOrder: self.Trait<PlayerResources>().GiveCash(10000);")


def test_campaign_override_and_construction_consumers():
    campaign = source("OpenRA.Mods.Pw/AssetInstaller/Campaign.cs")
    assert 'var availability = section("P_UB");' in campaign
    contains(campaign, 'var disabled = units.Select(u => u.Type).Concat(Enumerable.Range(0, 160)).Distinct()'
             ' .Where(t => Units.Race(t) != "wild" && image(t) != null && owners.Any(o => races[o] == Units.Race(t))'
             ' && owners.Where(o => races[o] == Units.Race(t)).All(o => availability[o * 170 + t] == 0))'
             ' .Order().Select(image).ToList();')
    assert r"\t{actor}:\n\t\tBuildable:\n\t\t\tPrerequisites: ~disabled\n" in campaign
    contains(source("mods/pw/rules/defaults.yaml"), "ProvidesPrerequisite: RequiresCondition: !constructing")
    tech_tree = engine_source("OpenRA.Mods.Common/Traits/Player/TechTree.cs")
    contains(tech_tree, "return prerequisites.All(p => !(p.Replace(\"~\", \"\").StartsWith('!')"
             ' ^ !ownedPrereqs.ContainsKey(p.Replace("!", "").Replace("~", ""))));')
    assert "a.Actor.Owner == player && a.Actor.IsInWorld && !a.Actor.IsDead" in tech_tree

    panel = source(PANEL)
    contains(panel, "var techTree = builderActor.Owner.PlayerActor.Trait<TechTree>(); var types = builder.Info.Types")
    assert "techTree.HasPrerequisites(buildable.Prerequisites)" in panel.split("void ShowBuildList", 1)[1].split("void ShowBuildingGroup", 1)[0]
    assert "slot.IsDisabled = () => !available || resources.Cash + resources.Resources < cost;" in panel
    assert "slot.IsDisabled = () => !queue.CanBuild(actorInfo);" in panel

    builder = source(BUILDER)
    assert 'const string OrderID = "PwBuildAt";' in builder
    assert "new Order(Builder.OrderID, builder, Target.FromCell(world, topLeft), false)" in source(
        "OpenRA.Mods.Pw/Orders/BuildAtCellOrderGenerator.cs",
    )
    gates = ["!CanBuild(order.TargetString)", "!CanPlace(world, self, actorInfo, buildingInfo, cell)",
             "!techTree.HasPrerequisites(buildable.Prerequisites)", "TakeCash(cost, true)", "new OwnerInit(self.Owner)"]
    offsets = [builder.index(gate) for gate in gates]
    assert offsets == sorted(offsets)
    assert 'Prerequisites.Contains("~disabled")' in source("OpenRA.Mods.Pw/Traits/BotModules/PwCampaignBotModule.cs")
    assert "PwCampaignProgress.MarkWon(" in source("OpenRA.Mods.Pw/Scripting/PwCampaignGlobal.cs")
    assert "PwCampaignProgress.IsOpen(race, number)" in source("OpenRA.Mods.Pw/Widgets/Logic/PwMainMenuLogic.cs")


@pytest.mark.parametrize(("race", "count", "with_prerequisites", "example", "needs"), [
    ("primitive", 10, 8, "skyhouse", "primitive-blacksmith"),
    ("elf", 10, 8, "manahall", "elf-redhall, elf-bluehall"),
    ("tyrano", 10, 7, "landnisdos", "tyrano-landnest, tyrano-upgradenest"),
    ("demon", 9, 7, "highportal", "demon-magicden"),
])
def test_stock_worker_building_lists(race, count, with_prerequisites, example, needs):
    units = source(f"mods/pw/rules/{race}/units.yaml")
    types, = re.findall(r"^\tBuilder:\n\t\tTypes: (.+)$", units, re.MULTILINE)
    buildings = source(f"mods/pw/rules/{race}/buildings.yaml")
    actors = dict(re.findall(r"^([a-z][\w-]*):\n((?:\t.*\n?|\n|#[^\n]*\n)*)", buildings, re.MULTILINE))
    assert len(actors) == count
    assert set(types.split(", ")) == actors.keys()
    requirements = {}
    for actor, block in actors.items():
        buildable = re.search(r"^\tBuildable:\n((?:\t\t.*\n)+)", block, re.MULTILINE)
        assert buildable, actor
        prerequisites = re.search(r"^\t\tPrerequisites: (.+)$", buildable[1], re.MULTILINE)
        if prerequisites:
            requirements[actor] = prerequisites[1]
    assert len(requirements) == with_prerequisites
    assert requirements[f"{race}-{example}"] == needs
    assert all(p in actors for value in requirements.values() for p in value.split(", "))


def test_file_overlap_and_pr78_is_optional_for_baseline():
    plan = json.loads(retained("tick1374-20261206/lane-plan.json"))
    hud = next(row for row in plan if row[1] == "OPW-40b")
    assert "Own the bottom HUD/selection widgets and their chrome layout." in hud[-1]
    assert "Logic: CommandPanelLogic" in source(HUD_LAYOUT)
    pr = json.loads(retained("tick1349-20261206/pr78-publication.json"))
    assert (pr["upstream_base"], pr["published_commit"]) == (PR_BASE, PR_HEAD)
    assert git("merge-base", SOURCE, PR_HEAD) != PR_HEAD
    delta = set(git("diff", "--name-only", PR_BASE, PR_HEAD).splitlines())
    assert {CHEAT, CHAT, HUD_LAYOUT} <= delta
    assert {BUILDER, PANEL, SESSION}.isdisjoint(delta)
    assert PHRASE not in source(CHEAT, PR_HEAD)
    assert "PwPrivateCheatSession.AllowsCheats(world)" in source(CHEAT, PR_HEAD)


def test_reuse_historical_private_session_receipt():
    replay = json.loads(retained("tick840-20261202/replay-authentication.json"))
    assert replay["namedCheck"] == "OPW27_RELEASE_CHEATS PASS"
    assert replay["exit"] == replay["exceptionLogs"] == 0
    assert set(replay["fixtures"]) == {"local", "resume", "skirmish", "multiplayer", "resume-hosted", "replay-local", "replay-multiplayer"}
    assert replay["fork"] != SOURCE
