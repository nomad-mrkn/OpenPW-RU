-- Headless campaign defeat fixture: action 5 fails the objective, reports the loss tick and never wins.
local CampaignWorldLoaded, CampaignTick = WorldLoaded, Tick
local RealTest = Test
local Human, PassLine, FailLine, Finished = nil, nil, nil, false
local Waiters = { }

Test = {
    Headless = true,
    Pass = function(line) PassLine = line; print("campaign outcome: " .. tostring(line)) end,
    Fail = function(line) FailLine = line; print("campaign outcome: " .. tostring(line)) end,
}

local function Check(ok, message)
    if not ok then
        Finished = true
        print("CAMPAIGN LOSE5 TEST FAIL: " .. message)
        RealTest.Fail("CAMPAIGN LOSE5 TEST FAIL")
    else
        print("ok - " .. message)
    end
end

WorldLoaded = function()
    CampaignWorldLoaded()
    Human = Player.GetPlayer("Primitive")
    Waiters[1] = {
        deadline = DateTime.GameTime + PwTime.Ticks(10),
        cond = function() return FailLine ~= nil end,
    }
end

Tick = function()
    CampaignTick()
    if DateTime.GameTime % PwTime.TicksPerOriginal ~= 0 or Finished then
        return
    end

    local waiter = Waiters[1]
    if waiter and (waiter.cond() or DateTime.GameTime >= waiter.deadline) then
        Waiters[1] = nil
        if FailLine == nil then
            Check(false, "action 5 reports the defeat")
            return
        end

        Check(FailLine == "campaign: lost at tick 2", "action 5 fails at the trigger tick (" .. FailLine .. ")")
        Check(Human.IsObjectiveFailed(0), "the primary objective is marked failed")
        Check(not Human.IsObjectiveCompleted(0), "defeat does not complete the primary objective")
        Check(PwTest.WinState(Human) == "Lost", "the loss state drives the defeat end screen")
        Check(PassLine == nil, "defeat does not report a win")
        print("CAMPAIGN LOSE5 TEST PASS")
        Finished = true
        RealTest.Pass("CAMPAIGN LOSE5 TEST PASS")
    end
end
