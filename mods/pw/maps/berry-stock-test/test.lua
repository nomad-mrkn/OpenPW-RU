-- Test: Berry stock option. This MissionSelector map sets "Berries per Bush" (PwBerryStock) to 20,000, the
-- highest choice, gives every bush that starting stock, whatever the map gives it. The bushes are the berry
-- count test's: three with their own stocks from P01 (1,500, 3,500, 5,000) and one without (the rule's 4,000). With
-- the option at Map Default (the berry count test) they keep their own.
-- 1. The option lists Map Default and every amount, in order, and the lobby has 20,000 selected.
-- 2. Every bush starts with 20,000 berries, and its tooltip shows 20,000.
-- 3. A bush can't be set above 20,000.

-- Identify the language independently of the tooltip and lobby option under test.
local BerryText = {
    ["Berry bush"] = { prefix = "Berries: ", mapDefault = "Map Default" },
    ["Ягодный куст"] = { prefix = "Ягоды: ", mapDefault = "По карте" },
}
local expected

local function Stock(bush, amount, label)
    local berries = PwTest.Berries(bush)
    local tooltip = PwTest.BerryTooltip(bush)
    Check(berries == amount, label .. " has " .. amount .. " berries (" .. berries .. ")")
    Check(expected ~= nil and tooltip == expected.prefix .. amount,
        "the tooltip of " .. label .. " shows " .. amount .. " (" .. tooltip .. ")")
end

WorldLoaded = function()
    expected = BerryText[UserInterface.GetFluentMessage("actor-berry-bush.name")]
    local choices = PwTest.LobbyOptionChoices("berrybushamount")
    Check(expected ~= nil and choices == "map=" .. expected.mapDefault .. ",0=0,4000=4000,8000=8000,12000=12000,16000=16000,20000=20000",
        "Berries per Bush offers Map Default and every amount in order (" .. choices .. ")")
    local choice = PwTest.LobbyOptionValue("berrybushamount")
    Check(choice == "20000", "the lobby has 20,000 selected (" .. choice .. ")")

    Stock(SouthBush, 20000, "the bush of 1,500")
    Stock(EastBush, 20000, "the bush of 3,500")
    Stock(NorthBush, 20000, "the bush of 5,000")
    Stock(AuthoredBush, 20000, "a bush without a stock of its own")

    for _, bush in ipairs({ SouthBush, EastBush, NorthBush, AuthoredBush }) do
        PwTest.SetBerries(bush, 20001)
    end
    Stock(SouthBush, 20000, "the bush of 1,500 set to 20,001")
    Stock(EastBush, 20000, "the bush of 3,500 set to 20,001")
    Stock(NorthBush, 20000, "the bush of 5,000 set to 20,001")
    Stock(AuthoredBush, 20000, "a bush without a stock of its own set to 20,001")

    -- RU 0x45f69f counts the first casting step as one. Only five berries remain.
    local owner = Worker.Owner
    local cash = owner.Cash
    local wizard = Actor.Create("elf-wizard", true, { Owner = owner, Location = CPos.New(15, 4) })
    PwTest.SetBerries(EastBush, 5)
    Later(1, function() PwTest.Gather(wizard, EastBush) end)
    WaitFor("the Wizard starts casting", 100, function()
        return PwTest.LightningActive(wizard)
    end, function(ok)
        if not ok then return end
        local start = DateTime.GameTime
        WaitFor("the Wizard depletes the bush", 60, function()
            return PwTest.Berries(EastBush) == 0
        end, function(taken)
            if not taken then return end
            local elapsed = DateTime.GameTime - start
            Check(elapsed == PwTime.Ticks(42) - 1, "42 casting steps including the first (" .. elapsed .. " elapsed world ticks)")
            Check(PwTest.BerryFlying(wizard) and owner.Cash == cash, "no credit at launch")
            WaitFor("the five remaining berries arrive", 400, function()
                return not PwTest.BerryFlying(wizard) and owner.Cash == cash + 5
            end)
        end)
    end)

    FinishWhenDone("BERRY STOCK", 600)
end
