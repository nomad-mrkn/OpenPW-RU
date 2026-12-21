-- Test: Berry counts. Each berry bush starts with its own stock (PwBerryAmount, which the installer writes from the
-- original map: MAP3 bits 12-27, docs/formats/map.md), shows what is left on its tooltip, and holds no more than it
-- started with. The bushes have the stocks of three P01 bushes.
-- 1. The bushes start with 1,500, 3,500 and 5,000 berries; one without a stock of its own has the rule's 4,000.
-- 2. Each tooltip shows the remaining berries in the active language.
-- 3. A bush can't be set above its starting stock.
-- 4. A Buildman gathering 12 berries takes them from its bush alone, and that bush's tooltip follows.

-- Use the bush name to identify the language independently of the tooltip under test.
local BerryPrefixes = {
    ["Berry bush"] = "Berries: ",
    ["Ягодный куст"] = "Ягоды: ",
}

local function Stock(bush, amount, label)
    local berries = PwTest.Berries(bush)
    local tooltip = PwTest.BerryTooltip(bush)
    local prefix = BerryPrefixes[UserInterface.GetFluentMessage("actor-berry-bush.name")]
    Check(berries == amount, label .. " has " .. amount .. " berries (" .. berries .. ")")
    Check(prefix ~= nil and tooltip == prefix .. amount,
        "the tooltip of " .. label .. " shows " .. amount .. " (" .. tooltip .. ")")
end

WorldLoaded = function()
    Stock(SouthBush, 1500, "the 1,500 bush")
    Stock(EastBush, 3500, "the 3,500 bush")
    Stock(NorthBush, 5000, "the 5,000 bush")
    Stock(AuthoredBush, 4000, "a bush without a stock of its own")

    PwTest.SetBerries(SouthBush, 1501)
    Stock(SouthBush, 1500, "the 1,500 bush set to 1,501")

    Later(1, function() PwTest.Gather(Worker, SouthBush) end)
    WaitFor("the Buildman gathers 12 berries", 600, function() return PwTest.Carried(Worker) == 12 end, function(ok)
        if not ok then return end
        Stock(SouthBush, 1488, "the bush it gathered from")
        Stock(EastBush, 3500, "another bush")
    end)

    FinishWhenDone("BERRY COUNT", 700)
end
