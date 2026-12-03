-- Test: "Berries per Bush" offers the full range in skirmish and multiplayer. The chosen value sets the starting stock
-- and regrowth cap for three bushes with stocks from P01 (1,500, 3,500, 5,000) and one using the rule's 4,000.
-- The berry count test covers Map Default. This map uses 20,000 and can also be replayed with the original 1,000 default.
-- 1. The dropdown lists every choice in order and the lobby applies the selected value.
-- 2. Starting berries keep their separate lobby value of 400.
-- 3. Every bush starts with the selected stock and its tooltip shows that stock.
-- 4. Setting a bush above the selected stock clamps it to the regrowth cap.

local function Stock(bush, amount, label)
    local berries = PwTest.Berries(bush)
    local tooltip = PwTest.BerryTooltip(bush)
    Check(berries == amount, label .. " has " .. amount .. " berries (" .. berries .. ")")
    Check(tooltip == "Berries: " .. amount, "the tooltip of " .. label .. " shows " .. amount .. " (" .. tooltip .. ")")
end

local function CheckOriginalStock()
    Stock(SouthBush, 1000, "the bush of 1,500")
    Stock(EastBush, 1000, "the bush of 3,500")
    Stock(NorthBush, 1000, "the bush of 5,000")
    Stock(AuthoredBush, 1000, "a bush without a stock of its own")

    PwTest.SetBerries(NorthBush, 5000)
    Stock(NorthBush, 1000, "the bush of 5,000 set to 5,000")
end

WorldLoaded = function()
    local choices = PwTest.LobbyOptionChoices("berrybushamount")
    Check(choices == "map=Map Default,1000=1000,4000=4000,8000=8000,12000=12000,16000=16000,20000=20000",
        "Berries per Bush offers the full ordered range (" .. choices .. ")")
    Check(PwTest.LobbyOptionValue("startingcash") == "400", "starting berries keep their separate lobby value of 400")

    local choice = PwTest.LobbyOptionValue("berrybushamount")
    if choice == "1000" then
        CheckOriginalStock()
    else
        Check(choice == "20000", "the lobby selected 20,000 (" .. choice .. ")")
        Stock(SouthBush, 20000, "the bush of 1,500")
        Stock(EastBush, 20000, "the bush of 3,500")
        Stock(NorthBush, 20000, "the bush of 5,000")
        Stock(AuthoredBush, 20000, "a bush without a stock of its own")
        for _, bush in ipairs({ SouthBush, EastBush, NorthBush, AuthoredBush }) do
            PwTest.SetBerries(bush, 20001)
            Stock(bush, 20000, "the bush set to 20,001")
        end
    end

    FinishWhenDone("BERRY STOCK", 10)
end
