-- No mission triggers. Only the generic defeat scan can report a loss.
local CampaignTick, RealTest = Tick, Test
local Loss

Test = {
    Headless = true,
    Pass = function(line) RealTest.Fail(line) end,
    Fail = function(line) Loss = line end,
}

Tick = function()
    CampaignTick()
    if DateTime.GameTime % PwTime.TicksPerOriginal ~= 0 then
        return
    end

    local now = PwTime.Now
    local human = Player.GetPlayer("Primitive")
    if now < 4 and (Loss or human.IsObjectiveFailed(0)) then
        return RealTest.Fail("Premature defeat at tick " .. now)
    end

    if now == 1 then
        PwCampaign.SetHidden(Map.NamedActor("Unit1"), true)
    elseif now == 2 then
        if not human.HasNoRequiredUnits() or not PwCampaign.HasHiddenRequiredUnits(human) then
            return RealTest.Fail("Expected only a hidden required soldier")
        end

        print("ok - hidden soldier prevents defeat at tick 2")
        PwCampaign.SetHidden(Map.NamedActor("Unit1"), false)
    elseif now == 3 then
        if human.HasNoRequiredUnits() or PwCampaign.HasHiddenRequiredUnits(human) then
            return RealTest.Fail("Expected the soldier back in the world")
        end

        Map.NamedActor("Unit1").Kill()
    elseif now == 4 then
        if Loss ~= "campaign: lost at tick 4" then
            return RealTest.Fail("Expected defeat after wipeout, got " .. tostring(Loss))
        end

        if not human.IsObjectiveFailed(0) or human.IsObjectiveCompleted(0) or PwTest.WinState(human) ~= "Lost" then
            return RealTest.Fail("Expected failed objective and Lost state")
        end

        RealTest.Pass("CAMPAIGN WIPEOUT TEST PASS: " .. Loss)
    end
end
