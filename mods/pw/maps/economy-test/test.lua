-- Test: Economy. Merged from gathering-test, population-test, rally-test (research/tools/merge_tests.py): each is a section of
-- this map, 54 cells from the next, with its own players; At(x, y) is a cell of the section. A
-- section's checks carry its name.
local BaseCheck, BaseWaitFor, BaseFinish = Check, WaitFor, FinishWhenDone
local Sections, Deadline = { }, 0

-- gathering-test
do
    local function At(x, y) return CPos.New(x + 0, y + 0) end
    local function Check(ok, message) return BaseCheck(ok, "Gathering: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Gathering: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local Beside, DepleteBush, ItemUnitsNotTrainable, OneAtATime, SpreadOverExits, TrainAndGather, WorldLoaded, me, powerhouse, sanctuary, soldierhouse
    -- Gathering berries. The local player (Multi0) is Primitive; GatheringBushNear lies below the Sanctuary, GatheringBushFar far to the right.
    -- 1. A Buildman fresh out of the Sanctuary takes a gather order as its first order and delivers berries.
    -- 2. A worker delivers the last load from an isolated bush. The bush stays empty on the map.
    -- 3. Trained units walk out to different cells around the building, the front row first.
    -- 4. Workers deliver from a cell right beside the Sanctuary, on the side nearest to them.
    -- 5. Units with an item (Shield of Peace, ...) can't be trained; they come from equipping at the Blacksmith.
    -- 6. One worker gathers a bush at a time (BerryBush.MaxGatherers 1, as the original): three sent to one bush,
    --    never two gathering it at once; one finding it taken goes to the free bush 4 cells away.
    WorldLoaded = function()
        me = Player.GetPlayer("Gathering")
        me.Cash = 5000
        sanctuary = Actor.Create("primitive-sanctuary", true, { Owner = me, Location = At(10, 10) })
        powerhouse = Actor.Create("primitive-powerhouse", true, { Owner = me, Location = At(18, 2) })
        soldierhouse = Actor.Create("primitive-soldierhouse", true, { Owner = me, Location = At(2, 2) })

        Later(5, TrainAndGather)
        Later(5, DepleteBush)
        Later(5, ItemUnitsNotTrainable)
        Later(5, SpreadOverExits)
        Later(5, OneAtATime)
        FinishWhenDone("GATHERING", 3000)
    end

    TrainAndGather = function()
        sanctuary.Build({ "primitive-buildman" }, Expect("Sanctuary trains a Buildman", function(units)
            local worker = units[1]
            local spawn = worker.CenterPosition
            local exit = At(12, 14)
            Check(worker.IsIdle and spawn.X == exit.X * 1024 and spawn.Y == exit.Y * 1024,
                "Buildman spawns idle at the Sanctuary exit pixel")
            WaitFor("trained Buildman waits for an order", 200, function() return worker.IsIdle end, function()
                Later(300, function()
                    Check(worker.CenterPosition == spawn, "Buildman stays at the exit without a rally or another worker")
                    PwTest.Gather(worker, GatheringBushNear)
                    WaitFor("trained Buildman gathers berries on its first order", 600, function() return PwTest.Carried(worker) > 0 end, function(ok)
                        if not ok then return end
                        -- Unloaded means delivered (cash isn't a measure here: the Powerhouse is paying for Powermen meanwhile).
                        WaitFor("trained Buildman delivers them", 600, function() return PwTest.Carried(worker) == 0 end, function(ok)
                            if ok then Check(Beside(worker.Location, 10, 10, 6, 4), "Buildman delivers from right beside the Sanctuary") end
                        end)
                    end)
                end)
            end)
        end))
    end

    DepleteBush = function()
        local worker = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(24, 12) })
        Check(PwTest.Berries(GatheringBushFar) == 12, "isolated bush starts with 12 berries")
        Later(2, function()
            PwTest.Gather(worker, GatheringBushFar)
            WaitFor("bush is gathered empty", 600, function() return PwTest.Berries(GatheringBushFar) == 0 end, function(ok)
                if not ok then return end
                Check(GatheringBushFar.IsInWorld and not GatheringBushFar.IsDead, "empty bush stays on the map")
                Check(PwTest.Carried(worker) == 12, "Buildman carries the last 12 berries")
                WaitFor("Buildman delivers the last load and stops", 600, function()
                    return PwTest.Carried(worker) == 0 and worker.IsIdle
                end)

                -- Sample every world tick for twice the former 60-tick interval.
                local untilTick = DateTime.GameTime + PwTime.Ticks(120)
                local stayedEmpty = true
                WaitFor("bush stays empty for 120 original ticks", 200, function()
                    stayedEmpty = stayedEmpty and GatheringBushFar.IsInWorld and not GatheringBushFar.IsDead
                        and PwTest.Berries(GatheringBushFar) == 0
                    return stayedEmpty and DateTime.GameTime >= untilTick
                end)
            end)
        end)
    end

    OneAtATime = function()
        local neutral = Player.GetPlayer("Neutral")
        local taken = Actor.Create("berry-bush-2", true, { Owner = neutral, Location = At(2, 26) })
        local free = Actor.Create("berry-bush-3", true, { Owner = neutral, Location = At(6, 26) })
        local workers = { }
        for i = 0, 2 do
            workers[#workers + 1] = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(2 + i, 29) })
        end

        local most, ticks = 0, 0
        local full = PwTest.Berries(taken)
        local function Sample()
            most = math.max(most, PwTest.Gatherers(taken))
            ticks = ticks + 1
            if ticks < 600 then
                Later(1, Sample)
                return
            end

            Check(most == 1, "never more than one worker gathers a bush at once (most at once: " .. most .. ")")
            Check(PwTest.Berries(taken) < full, "the bush they were sent to is gathered")
            Check(PwTest.Berries(free) < full, "a worker finding its bush taken gathers the free one 4 cells away")
        end

        Later(2, function()
            for _, w in ipairs(workers) do PwTest.Gather(w, taken) end
            Sample()
        end)
    end

    -- Whether a cell is next to (not on) the footprint at x, y of size w x h.
    Beside = function(cell, x, y, w, h)
        local inside = cell.X >= x and cell.X < x + w and cell.Y >= y and cell.Y < y + h
        return not inside and cell.X >= x - 1 and cell.X <= x + w and cell.Y >= y - 1 and cell.Y <= y + h
    end

    SpreadOverExits = function()
        local exits = { }
        local types = { "primitive-powerman", "primitive-powerman", "primitive-powerman" }
        powerhouse.Build(types, Expect("Powerhouse trains three Powermen", function(units)
            local men = units
            WaitFor("trained Powermen walk out", 300, function()
                for _, m in ipairs(men) do if not m.IsIdle then return false end end
                return true
            end, function()
                -- Three units have seven front exits. Probing an occupied one must not move its occupant.
                local stayed = #exits == #men
                for _, exit in ipairs(exits) do
                    if exit.unit.Location ~= exit.cell then stayed = false end
                end
                Check(stayed, "trained Powermen keep their exits while other exits are open")
                local seen, distinct, beside, front, cells = { }, true, true, 0, { }
                for _, m in ipairs(men) do
                    local key = m.Location.X .. "," .. m.Location.Y
                    if seen[key] then distinct = false end
                    seen[key] = true
                    cells[#cells + 1] = key
                    if math.abs(m.Location.X - 20) > 4 or math.abs(m.Location.Y - 3) > 3 then beside = false end
                    if m.Location.Y == 5 or m.Location.Y == 6 then front = front + 1 end
                end
                Check(distinct, "trained Powermen stand on different exit cells")
                Check(beside, "trained Powermen stand around the Powerhouse (within 2 cells)")
                Check(front >= 2, "trained Powermen mostly use the front exits below the Powerhouse (" .. table.concat(cells, " ") .. ")")
            end)
        end))
        -- Build refuses orders if a production callback is already registered.
        Trigger.OnProduction(powerhouse, function(_, unit)
            exits[#exits + 1] = { unit = unit, cell = unit.Location }
        end)
    end

    ItemUnitsNotTrainable = function()
        local trainable = Split(PwTest.Trainable(powerhouse) .. "," .. PwTest.Trainable(soldierhouse), ",")
        Check(Contains(trainable, "primitive-powerman") and Contains(trainable, "primitive-soldier"),
            "Powerhouse and Soldierhouse train their units")
        for _, unit in ipairs({ "primitive-powerman-shield-of-peace", "primitive-soldier-fire-arrow",
            "primitive-soldier-venom-arrow", "primitive-knight-spear-of-justice" }) do
            Check(not Contains(trainable, unit), unit .. " is not trainable")
        end
    end
    Sections[#Sections + 1] = WorldLoaded
end

-- population-test
do
    local function At(x, y) return CPos.New(x + 54, y + 0) end
    local function Check(ok, message) return BaseCheck(ok, "Population: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Population: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local Limit, WorldLoaded, builder, me, powerhouse
    -- Population (docs/game/rules.md): units use it (Buildman 1, Powerman 2, ...), finished buildings provide it
    -- (Sanctuary 9, House 10, production buildings 1). Training can't start past the limit.
    -- 1. Units and queued units count; the limit is the finished buildings' sum.
    -- 2. A Powerman that would go past the limit isn't started.
    -- 3. A House under construction provides nothing; finished, it adds 10 and training can go on.
    -- 4. Damage to the site stays (UnderConstruction): a quarter of its HP knocked off once it is past half, it is
    --    finished as damaged by that much, not healed up to its progress.
    WorldLoaded = function()
        me = Player.GetPlayer("Population")
        me.Cash = 20000
        Actor.Create("primitive-sanctuary", true, { Owner = me, Location = At(10, 10) })
        powerhouse = Actor.Create("primitive-powerhouse", true, { Owner = me, Location = At(18, 2) })
        builder = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(8, 20) })
        Actor.Create("primitive-buildman", true, { Owner = me, Location = At(9, 20) })
        Actor.Create("primitive-buildman", true, { Owner = me, Location = At(10, 20) })

        Later(5, Limit)
        FinishWhenDone("POPULATION", 3000)
    end

    Limit = function()
        local limit = PwTest.Rule("primitive-sanctuary", "ProvidesPopulation", "Amount")
            + PwTest.Rule("primitive-powerhouse", "ProvidesPopulation", "Amount")
        local workers = 3 * PwTest.Rule("primitive-buildman", "UsesPopulation", "Amount")
        local powerman = PwTest.Rule("primitive-powerman", "UsesPopulation", "Amount")
        local houseAdds = PwTest.Rule("primitive-house", "ProvidesPopulation", "Amount")
        Check(PwTest.PopulationLimit(me) == limit, "Sanctuary and PowerHouse provide " .. limit .. " (" .. PwTest.PopulationLimit(me) .. ")")
        Check(PwTest.PopulationUsed(me) == workers, "three Buildmen use " .. workers .. " (" .. PwTest.PopulationUsed(me) .. ")")

        local before = me.Cash
        PwTest.Construct(builder, "primitive-house", At(4, 24))
        Later(5, function()
            Check(me.Cash == before and #me.GetActorsByType("primitive-house") == 0,
                "the Buildman approaches without paying or placing a House")
        end)
        WaitFor("a Buildman starts a House", 300, function()
            return #me.GetActorsByType("primitive-house") > 0
        end, function(started)
            if not started then return end
            local house = me.GetActorsByType("primitive-house")[1]
            Check(me.Cash == before - PwTest.Rule("primitive-house", "Valued", "Cost"), "pay once on placement")

            -- Start production after the debit check so training expenses cannot mask the site cost.
            -- As many Powermen as fit start; one more is over the limit.
            local fit = math.floor((limit - workers) / powerman)
            for i = 1, fit + 1 do PwTest.Train(powerhouse, "primitive-powerman") end
            local used = workers + fit * powerman
            Check(PwTest.PopulationUsed(me) == used,
                "only " .. fit .. " of " .. (fit + 1) .. " Powermen start (" .. PwTest.PopulationUsed(me) .. " used, expected " .. used .. ")")
            Check(PwTest.PopulationLimit(me) == limit, "a House under construction provides nothing")
            local damage
            WaitFor("the Buildman goes inside the House to build it", 300, function() return not builder.IsInWorld end, function(ok)
                if not ok then return end
                Check(PwTest.PopulationUsed(me) == used, "the Buildman still uses supply inside the House")
                -- Past half its HP: early on, a quarter would destroy the site.
                WaitFor("the House under construction grows past half its HP", 2000, function()
                    return house.IsDead or house.Health * 2 >= house.MaxHealth
                end, function(grown)
                    if not grown or house.IsDead then return end
                    damage = math.floor(house.MaxHealth / 4)
                    house.Health = house.Health - damage
                end)
            end)
            WaitFor("the House is finished", 2000, function() return house.IsDead or PwTest.Finished(house) end, function(ok)
                if not ok or house.IsDead then
                    Check(false, "the House damaged while built survives to be finished")
                    return
                end
                -- The foundation and all earned construction HP total the cap.
                local expected = house.MaxHealth - (damage or 0)
                Check(damage ~= nil and house.Health == expected,
                    "the House damaged while built is finished damaged (" .. house.Health .. " of " .. house.MaxHealth .. ", expected " .. expected .. ")")
                Check(PwTest.PopulationLimit(me) == limit + houseAdds, "a finished House adds " .. houseAdds .. " (" .. PwTest.PopulationLimit(me) .. ")")
                Later(2, function() Check(builder.IsInWorld and not builder.IsDead, "the Buildman comes out of the finished House") end)
                PwTest.Train(powerhouse, "primitive-powerman")
                Check(PwTest.PopulationUsed(me) >= used + powerman, "with the House, the Powerman left over starts")
            end)
        end)
    end
    Sections[#Sections + 1] = WorldLoaded
end

-- rally-test
do
    local function At(x, y) return CPos.New(x + 0, y + 54) end
    local function Check(ok, message) return BaseCheck(ok, "Rally: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Rally: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local WorldLoaded, bushFar, me, powerhouse, sanctuary
    -- Rally points (RallyPoint on every production building, after OpenSYW).
    -- 1. A Powerman trained at a PowerHouse with a rally point walks to it.
    -- 2. A Buildman trained at a Sanctuary whose rally point is on a berry bush starts gathering there
    --    (GatherAtRallyPoint), not at the nearer bush.
    -- 3. A main building can't be placed near a berry bush: two free cells between them (AcceptsBerries
    --    BushClearance); other buildings can be right against it.
    WorldLoaded = function()
        me = Player.GetPlayer("Rally")
        me.Cash = 5000
        sanctuary = Actor.Create("primitive-sanctuary", true, { Owner = me, Location = At(10, 10) })
        powerhouse = Actor.Create("primitive-powerhouse", true, { Owner = me, Location = At(18, 2) })
        bushFar = Map.NamedActor("RallyBushFar")

        Later(2, function()
            local spot = At(4, 28)
            powerhouse.RallyPoint = spot
            powerhouse.Build({ "primitive-powerman" }, Expect("the PowerHouse trains a Powerman", function(units)
                local man = units[1]
                WaitFor("the Powerman walks to the rally point", 1500, function()
                    return man.IsIdle and (man.Location - spot).Length <= 2
                end)
            end))

            sanctuary.RallyPoint = At(24, 9)
            sanctuary.Build({ "primitive-buildman" }, Expect("the Sanctuary trains a Buildman", function(units)
                local worker = units[1]
                local start = PwTest.Berries(bushFar)
                WaitFor("the Buildman gathers at the bush under the rally point", 1500, function()
                    return PwTest.Carried(worker) > 0 and PwTest.Berries(bushFar) < start
                end)
            end))
        end)
        Later(2, function()
            local bush = Actor.Create("berry-bush-0", true, { Owner = Player.GetPlayer("Neutral"), Location = At(28, 26) })
            local worker = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(20, 30) })
            Later(1, function()
                Check(not PwTest.CanPlace(worker, "primitive-sanctuary", At(22, 24)), "a Sanctuary can't be placed right against a berry bush")
                Check(not PwTest.CanPlace(worker, "primitive-sanctuary", At(21, 24)), "nor one cell from it")
                Check(PwTest.CanPlace(worker, "primitive-sanctuary", At(20, 24)), "a Sanctuary two cells from the bush can")
                Check(PwTest.CanPlace(worker, "primitive-house", At(30, 26)), "a House can be placed right against it")
            end)
        end)
        FinishWhenDone("RALLY", 3000)
    end
    Sections[#Sections + 1] = WorldLoaded
end

WorldLoaded = function()
    for _, start in ipairs(Sections) do start() end
    BaseFinish("ECONOMY", Deadline)
end
