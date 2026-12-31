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
        -- Guard the fixture timing so an earlier or later boarding cannot miss the race.
        local hideFrame = PwTime.Ticks(Mission.Triggers[7].Condition[1])
        if DateTime.GameTime <= hideFrame and (not Hero.IsInWorld or Phantom.HasPassengers) then
            RealTest.Fail("Hero must still be on the map when action 23 fires")
            return
        elseif DateTime.GameTime > hideFrame + 1 then
            RealTest.Fail("Hero must board at the end of the action 23 frame")
            return
        end
        if Phantom.PassengerCount == 1 and not Hero.IsInWorld and not Hero.IsDead then
            BoardedAt = now
            print("Deca boarded alive at tick " .. now .. " world " .. DateTime.GameTime)
            -- While aboard, the hero's last position must not satisfy a location check.
            Mission.Triggers[1] = { Name = "Hero on map", Condition = { Type = 14, 2, 0 }, Action = { Type = 26 } }
            Mission.Triggers[2] = { Name = "Both on map", Condition = { Type = 16, 2, 0, 0 }, Action = { Type = 26 } }
            Mission.Triggers[3] = { Name = "One location check", Condition = { Type = 21, 1 }, Action = { Type = 15, 7, 4567 } }
            Mission.Triggers[4] = { Name = "Both location checks", Condition = { Type = 21, 2 }, Action = { Type = 15, 7, 5678 } }
            Mission.Triggers[5] = { Name = "Hide carrier and team", Condition = { Type = 0 }, Action = { Type = 23, 0 } }
            Mission.Triggers[6] = { Name = "Return carrier only", Condition = { Type = 20, 5, 2 }, Action = { Type = 22, 0 } }
        end
    elseif not Hero.IsInWorld then
        if Human.Cash == 1234 then
            RealTest.Fail("Passenger missing from the living team count")
        elseif Human.Cash == 4567 or Human.Cash == 5678 then
            RealTest.Fail("Passenger counted at a map location")
        elseif now == BoardedAt + 2 and (Phantom.IsInWorld or Phantom.IsDead or not Phantom.HasPassengers) then
            RealTest.Fail("Last carrier should be hidden with its passenger")
        elseif now == BoardedAt + 5 and DateTime.GameTime % PwTime.TicksPerOriginal == 0 then
            if not Phantom.IsInWorld or Phantom.PassengerCount ~= 1 then
                RealTest.Fail("Carrier did not return with its passenger")
                return
            end
            print("Carrier returned with Deca still aboard")
            Phantom.UnloadPassengers()
        end
    elseif Phantom.HasPassengers then
        RealTest.Fail("Action 22 placed a passenger on the map while still aboard")
    elseif Human.Cash == 5678 then
        print("Deca unloaded alive at tick " .. now)
        KilledAt = now
        Hero.Kill()
    end
end
