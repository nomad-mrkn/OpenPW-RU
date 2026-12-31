-- Keep the test running after the campaign reports its outcome.
local CampaignWorldLoaded, CampaignTick = WorldLoaded, Tick
local RealTest, Loss = Test, nil
local Hero, Phantom, Human, BoardedAt, KilledAt
Test = {
    Headless = true,
    Fail = function(line) Loss = line end,
    Pass = function(line) RealTest.Fail("Unexpected victory: " .. line) end,
}

WorldLoaded = function()
    CampaignWorldLoaded()
    Human = Player.GetPlayer("Demon")
    Hero, Phantom = Map.NamedActor("Unit2"), Map.NamedActor("Unit103")
    Hero.GrantCondition("deca")
    Hero.EnterTransport(Phantom)
end

Tick = function()
    CampaignTick()
    local now = PwTime.Now
    if KilledAt then
        if Loss and Hero.IsDead and Human.IsObjectiveFailed(0) and Human.Cash == 1234 then
            RealTest.Pass("CAMPAIGN TRANSPORT TEST PASS")
        elseif now > KilledAt + 5 then
            RealTest.Fail("Hero death must trigger both the survivor threshold and defeat")
        end
    elseif Loss or Human.IsObjectiveFailed(0) then
        RealTest.Fail("Live Deca triggered defeat: " .. tostring(Loss))
    elseif now > 600 then
        RealTest.Fail("Timed out waiting for Deca to " .. (BoardedAt and "unload" or "board"))
    elseif not BoardedAt then
        if Phantom.PassengerCount == 1 and not Hero.IsInWorld and not Hero.IsDead then
            BoardedAt = now
            print("Deca boarded alive at tick " .. now)
            -- While aboard, the hero's last position must not satisfy a location check.
            Mission.Triggers[1] = { Name = "Hero on map", Condition = { Type = 14, 2, 0 }, Action = { Type = 26 } }
            Mission.Triggers[2] = { Name = "Both on map", Condition = { Type = 16, 2, 0, 0 }, Action = { Type = 26 } }
            Mission.Triggers[3] = { Name = "One location check", Condition = { Type = 21, 1 }, Action = { Type = 15, 7, 4567 } }
            Mission.Triggers[4] = { Name = "Both location checks", Condition = { Type = 21, 2 }, Action = { Type = 15, 7, 5678 } }
        end
    elseif not Hero.IsInWorld then
        if Human.Cash == 1234 then
            RealTest.Fail("Passenger missing from the living team count")
        elseif Human.Cash == 4567 or Human.Cash == 5678 then
            RealTest.Fail("Passenger counted at a map location")
        elseif now == BoardedAt + 5 and DateTime.GameTime % PwTime.TicksPerOriginal == 0 then
            Phantom.UnloadPassengers()
        end
    elseif not Phantom.HasPassengers and Human.Cash == 5678 then
        print("Deca unloaded alive at tick " .. now)
        KilledAt = now
        Hero.Kill()
    end
end
