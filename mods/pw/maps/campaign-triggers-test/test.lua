-- Headless campaign trigger fixture: runs campaign.lua over mission.lua and checks every implemented condition/action
-- handler, the reveal/camera split, action 16 repeat, one-message-at-a-time timing, victory latch, outro order and
-- fallback timer. Hold wins for inspection, but propagate any unexpected loss immediately.
local CampaignWorldLoaded, CampaignTick = WorldLoaded, Tick
local RealTest = Test
local PassLine, PassAt

Test = {
    Headless = true,
    Pass = function(line)
        PassLine = line
        PassAt = DateTime.GameTime
        print("campaign outcome: " .. tostring(line))
    end,
    Fail = function(line)
        RealTest.Fail(line)
    end,
}

local Checks, Failures = 0, { }
local Function, Waiters, Schedules = { }, { }, { }
local Finished = false
local Human, Primitive, Elf, Tyrano, Demon
local Secondary, EnemiesKilled = nil, false

local function Check(ok, message)
    Checks = Checks + 1
    if ok then
        print("ok - " .. message)
    else
        Failures[#Failures + 1] = message
        print("check failed - " .. message)
    end
end

local function WaitFor(message, timeout, condition, andThen)
    Waiters[#Waiters + 1] = {
        message = message,
        deadline = DateTime.GameTime + PwTime.Ticks(timeout),
        cond = condition,
        andThen = andThen,
    }
end

local function At(tick, fn)
    Schedules[tick] = Schedules[tick] or { }
    Schedules[tick][#Schedules[tick] + 1] = fn
end

local function CameraCell()
    return math.floor(Camera.Position.X / 1024), math.floor(Camera.Position.Y / 1024)
end

local function CameraAt(x, y)
    local cx, cy = CameraCell()
    return math.abs(cx - x) <= 1 and math.abs(cy - y) <= 2
end

local function StoryItem()
    for _, actor in ipairs(Map.ActorsInWorld) do
        if actor.Type == "story-item-22" then
            return actor
        end
    end
end

local function Finish()
    if Finished then
        return
    end

    Finished = true
    if #Failures == 0 then
        print("CAMPAIGN TRIGGERS TEST PASS (" .. Checks .. " checks)")
        RealTest.Pass("CAMPAIGN TRIGGERS TEST PASS")
    else
        print("CAMPAIGN TRIGGERS TEST FAIL: " .. table.concat(Failures, "; "))
        RealTest.Fail("CAMPAIGN TRIGGERS TEST FAIL")
    end
end

WorldLoaded = function()
    CampaignWorldLoaded()
    Human = Player.GetPlayer("Primitive")
    Primitive, Elf, Tyrano, Demon = Human, Player.GetPlayer("Elf"), Player.GetPlayer("Tyrano"), Player.GetPlayer("Demon")

    Check(Mission.Players[1] == "Elf" and Elf.Faction == "elf"
        and Mission.Players[2] == "Tyrano" and Tyrano.Faction == "tyrano"
        and Mission.Players[3] == "Demon" and Demon.Faction == "demon",
        "fixture carries all four races")

    Secondary = Human.AddSecondaryObjective("Outro handshake")
    PwCampaign.BeginOutro(Human, Secondary)
    PwCampaign.OutroFinished(Human)
    WaitFor("the outro order completes the armed objective", 20, function()
        return Human.IsObjectiveCompleted(Secondary)
    end, function(ok)
        Check(ok, "PwCampaignOutro arms one objective and completes it from the local order")
    end)

    At(21, function()
        -- Older recordings can acknowledge during the victory cue, before BeginOutro.
        local early = Human.AddSecondaryObjective("Early outro acknowledgement")
        PwCampaign.ArmOutro(Human, early)
        PwCampaign.OutroFinished(Human)
        WaitFor("an early acknowledgement resolves the next armed objective", 20, function()
            return Human.IsObjectiveCompleted(early)
        end, function(ok)
            Check(ok and not Human.IsObjectiveCompleted(0), "the early order completes only the second armed objective")
        end)
    end)

    At(2, function()
        Check(Demon.Cash == 1234, "action 15 sets a player's berries")
        Check(StoryItem() == nil, "a transmission keeps its trigger running for its duration")
        Check(CameraAt(40, 40), "action 0 centers the camera on a location")
    end)

    At(4, function()
        local item = StoryItem()
        Check(item ~= nil, "action 1 completes after its duration and releases condition 20")
        Check(item ~= nil and item.Location.X == 18 and item.Location.Y == 4,
            "action 2 places the story item at the location centre")
    end)

    local first, speaker = Map.NamedActor("Unit1"), Map.NamedActor("Unit14")
    local position, health
    At(24, function()
        position, health = speaker.CenterPosition, speaker.Health
        Check(first.IsInWorld and speaker.IsInWorld, "both actors are present before the scene")
    end)

    At(30, function()
        Check(not first.IsInWorld and not speaker.IsInWorld and not first.IsDead and not speaker.IsDead,
            "action 23 removes the living team without killing it")
        Check(CameraAt(20, 26), "action 25 can frame a hidden speaker before action 22")
        Check(not Human.IsObjectiveFailed(0), "a hidden speaker does not trigger condition 17")
    end)

    At(36, function()
        Check(first.IsInWorld and speaker.IsInWorld and speaker.CenterPosition == position and speaker.Health == health,
            "action 22 returns the same actors at their previous position and health")
        local dead = Map.NamedActor("Unit5")
        Check(not dead or dead.IsDead, "action 22 does not resurrect a dead team member")
    end)

    At(61, function()
        Check(Demon.Cash == 2222, "action 18 marks a trigger done and skips its later condition")
    end)

    local enemy = Map.NamedActor("Unit4")
    At(101, function()
        Check(not enemy.IsInWorld and not enemy.IsDead and Elf.HasNoRequiredUnits()
            and Tyrano.HasNoRequiredUnits() and Demon.HasNoRequiredUnits(),
            "the only remaining enemy is hidden")
        Check(Human.Cash ~= 4321, "a hidden enemy prevents early victory")
    end)
    At(108, function()
        Check(enemy.IsInWorld and PwTest.IsVisible(Human, enemy.Location),
            "action 20 reveals a team shown in the same tick")
        enemy.Kill()
    end)

    WaitFor("action 19 changes type and owner", 10, function()
        return #Demon.GetActorsByType("demon-skeleton") == 1
    end, function(ok)
        Check(ok, "action 19 changes a team member to the destination type and owner")
    end)

    WaitFor("action 6 gives location units to a player", 10, function()
        return Map.NamedActor("Unit10").Owner == Demon
    end, function(ok)
        Check(ok, "action 6 gives the units in a location to the named player")
    end)

    WaitFor("action 7 destroys location units", 10, function()
        local actor = Map.NamedActor("Unit11")
        return actor.IsDead or not actor.IsInWorld
    end, function(ok)
        Check(ok, "action 7 destroys the units in a location")
    end)

    WaitFor("action 9 moves location units", 10, function()
        local location = Map.NamedActor("Unit12").Location
        return location.X == 16 and location.Y == 20
    end, function(ok)
        Check(ok, "action 9 moves the units in one location to another")
    end)

    WaitFor("action 24 moves a team to a location", 10, function()
        local location = Map.NamedActor("Unit14").Location
        return location.X == 20 and location.Y == 26
    end, function(ok)
        Check(ok, "action 24 translates a team to a location centre")
    end)

    WaitFor("action 10 orders a team to a location", 400, function()
        local location = Map.NamedActor("Unit15").Location
        return math.abs(location.X - 4) <= 2 and math.abs(location.Y - 12) <= 2
    end, function(ok)
        Check(ok, "action 10 orders a team to a location")
    end)

    WaitFor("action 21 kills a team and conditions 17/18 see it empty", 20, function()
        return Tyrano.Cash == 666
    end, function(ok)
        Check(ok, "conditions 17 and 18 pass when a team has no living members")
    end)

    WaitFor("condition 16 counts a team inside a location", 20, function()
        return Elf.Cash == 777
    end, function(ok)
        Check(ok, "condition 16 counts team members in a location")
    end)

    WaitFor("action 16 keeps running until the team centroid is inside", 600, function()
        return Human.Cash == 888
    end, function(ok)
        Check(ok, "action 16 completes only after the team reaches the location")
        local location = Map.NamedActor("Unit9").Location
        Check(location.X >= 14 and location.X <= 18 and location.Y >= 9 and location.Y <= 11,
            "action 16's team stands inside the destination rectangle")
    end)

    WaitFor("action 20 reveals terrain without moving the camera", 20, function()
        return CameraAt(40, 40) and PwTest.IsVisible(Human, CPos.New(30, 30))
    end, function(ok)
        Check(ok, "action 20 reveals the first team member's sight and leaves the camera alone")
        WaitFor("the next camera action clears the scripted reveal", 60, function()
            return CameraAt(42, 40) and not PwTest.IsVisible(Human, CPos.New(30, 30))
        end, function(cleared)
            Check(cleared, "a later camera cut clears the scripted reveal")
            Check(PwTest.IsExplored(Human, CPos.New(30, 30)), "the revealed terrain stays explored")
        end)
    end)

    WaitFor("action 17 resets a done trigger and condition 21 waits for the counter", 120, function()
        return Demon.Cash == 2222
    end, function(ok)
        Check(ok, "action 17 lets a trigger run again; action 26 counts and condition 21 matches")
    end)

    WaitFor("action 25 centers on a team", 100, function()
        return CameraAt(41, 40)
    end, function(ok)
        Check(ok, "action 25 centers the camera on a team")
    end)

    WaitFor("victory latch and outro fallback timer complete the mission", 3600, function()
        return PassLine ~= nil
    end, function(ok)
        Check(ok, "the fallback outro timer completes the objective and reports the win")
        Check(PassLine == "campaign: won at tick 125", "the win line carries the victory tick")
        Check(Human.IsObjectiveCompleted(0), "the primary objective is completed")
        Check(not Human.IsObjectiveFailed(0), "the win does not fail the objective")
        Check(PwTest.WinState(Human) == "Won", "the win state drives the victory end screen")
        Check(Human.Cash == 4321, "condition 19 and its action chain ran before the win")
        Check(PassAt ~= nil and PassAt - PwTime.Ticks(125) == 6615,
            "the five-second cue and four-minute fallback take 6,615 world ticks (got " .. tostring(PassAt and PassAt - PwTime.Ticks(125)) .. ")")
        Finish()
    end)
end

Tick = function()
    CampaignTick()
    if DateTime.GameTime % PwTime.TicksPerOriginal ~= 0 then
        return
    end

    local now = PwTime.Now
    for _, fn in ipairs(Schedules[now] or { }) do
        fn()
    end

    if not EnemiesKilled and now >= 90 then
        EnemiesKilled = true
        for _, actor in ipairs(Map.ActorsInWorld) do
            if not actor.IsDead and actor.HasProperty("Health") and (actor.Owner == Elf or actor.Owner == Tyrano or actor.Owner == Demon) then
                actor.Kill()
            end
        end
    end


    for index = #Waiters, 1, -1 do
        local waiter = Waiters[index]
        if waiter then
            local ok = waiter.cond()
            if ok or DateTime.GameTime >= waiter.deadline then
                table.remove(Waiters, index)
                Check(ok, waiter.message)
                if waiter.andThen then
                    waiter.andThen(ok)
                end
            end
        end
    end
end
