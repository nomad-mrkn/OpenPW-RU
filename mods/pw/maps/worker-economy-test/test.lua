-- Test: Worker economy. The four races' workers gather the same base 12 berries and
-- 16 after the gathering upgrade; bushes show the four art stages at 1,500, 1,000
-- and 500 berries; a worker finding its bush held searches the original 11 x 11
-- cell block (here a free bush outside a 5-cell circle but inside the block); and the
-- Elf Wizard's berry flight plays the recording's 16 flight frames, one per original tick.
-- For each race the fixture checks the worker takes exactly 12 berries from the bush
-- before the upgrade and takes exactly 16 berries from the bush after it.

local Neutral = Player.GetPlayer("Neutral")

local function At(x, y) return CPos.New(x, y) end

local function CheckArt(bush, amount, frame, label)
    PwTest.SetBerries(bush, amount)
    local art = PwTest.BerryArt(bush)
    Check(art == "idle:" .. frame, label .. " (" .. amount .. " berries) shows idle:" .. frame .. " (" .. art .. ")")
end

local function ArtTest()
    local bush = Actor.Create("berry-bush-0", true, { Owner = Neutral, Location = At(16, 10) })
    Check(PwTest.Berries(bush) == 4000, "a bush without PwBerryAmount starts with the rule's 4,000 berries")
    Check(PwTest.BerryArt(bush) == "idle:0", "a full bush shows frame 0")
    CheckArt(bush, 1500, 0, "1,500 berries stays at the 1,500 threshold")
    CheckArt(bush, 1499, 1, "1,499 berries advances to the 1,000-1,499 stage")
    CheckArt(bush, 1000, 1, "1,000 berries stays at the 1,000 threshold")
    CheckArt(bush, 999, 2, "999 berries advances to the 500-999 stage")
    CheckArt(bush, 500, 2, "500 berries stays at the 500 threshold")
    CheckArt(bush, 499, 3, "499 berries advances to the almost empty frame")
    CheckArt(bush, 0, 3, "an empty bush stays on the almost empty frame")
    Check(PwTest.Rule("berry-bush-0", "BerryBush", "MaxGatherers") == 1, "a bush allows one gatherer at a time")
    CheckArt(bush, 1500, 0, "the art returns to frame 0 when set back to 1,500")
    -- Remove the threshold fixture so its 1,500-berry bush cannot be picked as the contention free bush.
    bush.Destroy()
end

-- Four race bases in the corners, each with a main building, a bush and a worker beside it.
local Races = {
    { name = "Primitive", hq = "primitive-sanctuary", workerType = "primitive-buildman",
      upgrade = "primitive-upgrade-gathering-amount-1", hqAt = { 2, 2 }, bushAt = { 10, 3 }, workerAt = { 10, 4 } },
    { name = "Tyrano", hq = "tyrano-tyranonest", workerType = "tyrano-dinos",
      upgrade = "tyrano-upgrade-gathering-amount-1", hqAt = { 25, 2 }, bushAt = { 21, 3 }, workerAt = { 21, 4 } },
    { name = "Elf", hq = "elf-heaven", workerType = "elf-wizard",
      upgrade = "elf-upgrade-gathering-amount-1", hqAt = { 2, 22 }, bushAt = { 12, 23 }, workerAt = { 12, 24 } },
    { name = "Demon", hq = "demon-demonden", workerType = "demon-insect",
      upgrade = "demon-upgrade-gathering-amount-skill-1", hqAt = { 25, 22 }, bushAt = { 21, 23 }, workerAt = { 21, 24 } },
}

local function RunRace(race, delay)
    Later(delay, function()
        local player = Player.GetPlayer(race.name)
        player.Cash = 0
        Actor.Create(race.hq, true, { Owner = player, Location = At(race.hqAt[1], race.hqAt[2]) })
        local bush = Actor.Create("berry-bush-0", true, { Owner = Neutral, Location = At(race.bushAt[1], race.bushAt[2]) })
        local worker = Actor.Create(race.workerType, true, { Owner = player, Location = At(race.workerAt[1], race.workerAt[2]) })
        local flies = race.workerType == "elf-wizard"

        local function WaitTaken(amount, before, label, thenFn)
            if flies then
                WaitFor(label .. " takes " .. amount .. " berries from the bush", 400, function()
                    return PwTest.Berries(bush) == before - amount
                end, function(ok)
                    if not ok then return end
                    Check(PwTest.Carried(worker) == 0, race.name .. " Wizard carries no berries while they fly")
                    thenFn()
                end)
            else
                WaitFor(label .. " gathers " .. amount .. " berries", 400, function()
                    return PwTest.Carried(worker) == amount
                end, function(ok)
                    if not ok then return end
                    Check(PwTest.Berries(bush) == before - amount, label .. " takes exactly " .. amount .. " berries from the bush")
                    thenFn()
                end)
            end
        end

        local function WaitDelivery(amount, before, earnedStart, label, thenFn)
            WaitFor(label .. " delivers " .. amount .. " berries", 1200, function()
                return PwTest.Carried(worker) == 0 and PwTest.Earned(player) == earnedStart + amount
            end, function(delivered)
                if not delivered then return end
                Check(PwTest.Berries(bush) == before - amount, race.name .. " delivery does not change the bush")
                Check(PwTest.Gatherers(bush) <= 1, race.name .. " bush never holds more than one gatherer")
                if thenFn then thenFn() end
            end)
        end

        Check(PwTest.TripAmount(worker) == 12, race.name .. " worker takes 12 berries per trip before the gathering upgrade")
        Check(PwTest.Rule(race.workerType, "BerryGatherer", "Amount") == 12, race.name .. " worker's BerryGatherer amount is 12")
        local base = PwTest.Berries(bush)
        local earned = PwTest.Earned(player)
        -- A Gather order issued in the actor creation tick is dropped; order after the actor is in the world.
        Later(1, function() PwTest.Gather(worker, bush) end)
        WaitTaken(12, base, race.name .. " worker", function()
            WaitDelivery(12, base, earned, race.name .. " worker", function()
                worker.Stop()
                PwTest.CompleteUpgrade(player, race.upgrade)
                Check(PwTest.Researched(player, race.upgrade), race.name .. " gathering upgrade is researched")
                Check(PwTest.TripAmount(worker) == 16, race.name .. " worker takes 16 berries per trip after the gathering upgrade")
                local before = PwTest.Berries(bush)
                local earned2 = PwTest.Earned(player)
                Later(1, function()
                    PwTest.Gather(worker, bush)
                    WaitTaken(16, before, race.name .. " upgraded worker", function()
                        WaitDelivery(16, before, earned2, race.name .. " upgraded worker", function()
                            worker.Stop()
                        end)
                    end)
                end)
            end)
        end)
    end)
end

local function YieldTest()
    for i, race in ipairs(Races) do
        RunRace(race, i)
    end
end

local function ContentionTest()
    local player = Player.GetPlayer("Crew")
    local taken = Actor.Create("berry-bush-0", true, { Owner = Neutral, Location = At(14, 11) })
    local free = Actor.Create("berry-bush-0", true, { Owner = Neutral, Location = At(19, 16) })
    local first = Actor.Create("primitive-buildman", true, { Owner = player, Location = At(13, 11) })
    local second = Actor.Create("primitive-buildman", true, { Owner = player, Location = At(18, 14) })
    local takenFull, freeFull = PwTest.Berries(taken), PwTest.Berries(free)
    Later(4, function()
        PwTest.Gather(first, taken)
        WaitFor("the first worker holds the bush", 100, function()
            return PwTest.Gatherers(taken) == 1
        end, function(ok)
            if not ok then return end
            Later(2, function() PwTest.Gather(second, taken) end)
            local most = 0
            WaitFor("the second worker goes to the free bush 5 cells diagonally", 1200, function()
                most = math.max(most, PwTest.Gatherers(taken))
                return PwTest.Berries(free) < freeFull
            end, function(found)
                if not found then return end
                Check(most <= 1, "contention never puts two gatherers on one bush (most " .. most .. ")")
                Check(PwTest.Berries(taken) < takenFull, "the held bush is still gathered")
                Check(PwTest.Berries(free) < freeFull, "a worker finding the bush held uses the 11 x 11 block search")
            end)
        end)
    end)
end

local function FlightTest()
    local player = Player.GetPlayer("Flight")
    player.Cash = 0
    Actor.Create("elf-heaven", true, { Owner = player, Location = At(8, 8) })
    local bush = Actor.Create("berry-bush-0", true, { Owner = Neutral, Location = At(20, 8) })
    local wizard = Actor.Create("elf-wizard", true, { Owner = player, Location = At(20, 9) })
    local samples = 0
    Later(6, function()
        PwTest.Gather(wizard, bush)
        WaitFor("the Wizard starts flying the berries", 200, function()
            return PwTest.BerryFlying(wizard)
        end, function(ok)
            if not ok then return end
            local first = PwTest.BerryFlightArt(wizard)
            local sequence, frame, count = string.match(first, "^(.-):(%d+)/(%d+)$")
            Check(sequence == "flight", "the flying berries play the flight sequence (" .. first .. ")")
            Check(tonumber(count) == 16, "the flight sequence has the recording's 16 frames (" .. first .. ")")
            local previous = tonumber(frame)
            local function OnSample()
                if not PwTest.BerryFlying(wizard) then return end
                local art = PwTest.BerryFlightArt(wizard)
                local _, currentText = string.match(art, "^(.-):(%d+)/(%d+)$")
                if currentText == nil then return end
                local current = tonumber(currentText)
                Check(current == (previous + 1) % 16,
                    "the berry flight advances one frame per original tick (" .. previous .. " -> " .. current .. ")")
                previous = current
                samples = samples + 1
                if samples < 8 then Later(1, OnSample) end
            end
            Later(1, OnSample)
        end)
        WaitFor("the flying berries reach the Heaven and add 12 berries", 400, function()
            return PwTest.Earned(player) >= 12 and not PwTest.BerryFlying(wizard)
        end, function(delivered)
            if delivered then
                Check(samples == 8, "eight consecutive flight frames were sampled (" .. samples .. ")")
                Check(PwTest.Carried(wizard) == 0, "the Wizard never carries the flying berries")
            end
        end)
    end)
end

WorldLoaded = function()
    ArtTest()
    YieldTest()
    ContentionTest()
    FlightTest()
    FinishWhenDone("WORKER ECONOMY", 4000)
end
