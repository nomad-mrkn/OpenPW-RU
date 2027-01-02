-- Timings in original ticks (tickrate-plan.md): how long things take, measured in world ticks and divided by the world
-- ticks in one original tick (PwTime.TicksPerOriginal). Each is checked against the value measured before the tick
-- change (Baseline), within 3% or 2 original ticks. A missing baseline only prints the value.
-- Baselines from 2026-11-22 except the corrected approach, work and body timings below.
Baseline = {
    ["cure heals 60 hp"] = 32,
    ["soldier walks 10 cells"] = 51,
    -- Quarter of the 40-cell TECH-031 motion medians (197 east, 221 southeast).
    ["Spear Knight east 10 cells"] = 49.25,
    ["Spear Knight southeast 10 cells"] = 55.25,
    -- Pixel approach, four ticks to enter work and 48 work frames including the first active tick.
    ["buildman first berries"] = 56.5,
    ["pteras flies 8 cells"] = 37,
    ["soldier attack cycle"] = 29,
    ["soldier attack cycle, again"] = 29,
    ["buildman first delivery"] = 93.5,
    ["redelf regains 10 mana"] = 161,
    ["soldierhouse trains a soldier"] = 258,
    -- 12 ticks of approach on this map plus the original 288 ticks of work.
    ["buildman builds a house"] = 300,
    -- Includes the approach. The first through twentieth repair steps span 19 four-tick intervals.
    ["buildman repairs 100 hp"] = 92.5,
    -- OPW-47w: 14 ticks to fall + 320 on the ground. Measurement starts one tick after death.
    ["soldier body lies"] = 14 + 320 - 1,
    ["velociraptor respawns"] = 2255,
}

Measure = function(name, startTick)
    local ticks = (DateTime.GameTime - startTick) / PwTime.TicksPerOriginal
    local base = Baseline[name]
    if base == nil then
        print("TIMING " .. name .. " = " .. ticks)
        Check(true, name .. " measured: " .. ticks)
        return
    end
    local allowed = math.max(2, base * 0.03)
    Check(math.abs(ticks - base) <= allowed, name .. ": " .. ticks .. " original ticks (before: " .. base .. ")")
end

-- Measure from now until cond() holds (or the original-tick timeout passes: a failed check).
Until = function(name, timeout, cond)
    local start = DateTime.GameTime
    WaitFor(name .. " happens", timeout, cond, function(ok) if ok then Measure(name, start) end end)
end

WorldLoaded = function()
    me = Player.GetPlayer("Multi0")
    enemy = Player.GetPlayer("Enemy")
    creeps = Player.GetPlayer("Creeps")
    me.Cash = 20000
    -- Population room for the trained Soldier.
    for x = 2, 14, 3 do Actor.Create("primitive-house", true, { Owner = me, Location = CPos.New(x, 31) }) end

    Later(5, Walk)
    Later(5, Attack)
    Later(5, Train)
    Later(5, Construct)
    Later(5, ManaRegen)
    Later(5, Cure)
    Later(5, Body)
    Later(5, Respawn)
    Later(5, Gather)
    Later(180, BerryRoute)
    Later(5, Fly)
    Later(5, Repair)
    Later(500, function() KnightRoute("east", CPos.New(6, 15), CPos.New(20, 15)) end)
    Later(500, function() KnightRoute("southeast", CPos.New(6, 7), CPos.New(17, 18)) end)
    FinishWhenDone("TIMING", 3500)
end

-- A Soldier walks 10 cells.
Walk = function()
    local soldier = Actor.Create("primitive-soldier", true, { Owner = me, Location = CPos.New(2, 2) })
    soldier.Stance = "HoldFire"
    Later(2, function()
        soldier.Move(CPos.New(12, 2))
        Until("soldier walks 10 cells", 400, function() return soldier.Location == CPos.New(12, 2) end)
    end)
end

-- A direct Move exercises the equipped Knight's speed even when the base Knight uses a custom stride.
KnightRoute = function(heading, start, goal)
    local knight = Actor.Create("primitive-knight-spear-of-justice", true, { Owner = me, Location = start })
    knight.Stance = "HoldFire"
    Later(2, function()
        local origin = knight.CenterPosition
        PwTest.MoveToPosition(knight, Map.CenterOfCell(goal))
        Until("Spear Knight " .. heading .. " 10 cells", 100, function()
            local delta = knight.CenterPosition - origin
            return delta.X ^ 2 + delta.Y ^ 2 >= WDist.FromCells(10).Length ^ 2
        end)
    end)
end

-- A Soldier shoots a Giant that doesn't fight back: the first hit after the order, then the next two.
Attack = function()
    local soldier = Actor.Create("primitive-soldier", true, { Owner = me, Location = CPos.New(2, 5) })
    local target = Actor.Create("primitive-giant", true, { Owner = enemy, Location = CPos.New(6, 5) })
    soldier.Stance = "HoldFire"
    target.Stance = "HoldFire"
    local hits = { }
    Trigger.OnDamaged(target, function() hits[#hits + 1] = DateTime.GameTime end)
    Later(2, function()
        local start = DateTime.GameTime
        soldier.Attack(target)
        WaitFor("the Soldier hits three times", 300, function() return #hits >= 3 end, function(ok)
            if not ok then return end
            -- With the full launch delay, the three 36 px batches reach the Giant at tick 17.
            local first = hits[1] - start
            Check(first == PwTime.Ticks(17), "Soldier first hit after order: " .. first .. " world ticks")
            Check(hits[3] - hits[1] == PwTime.Ticks(58), "Soldier fires twice more in 58 original ticks")
            Measure("soldier attack cycle", hits[1] + (DateTime.GameTime - hits[2]))
            Measure("soldier attack cycle, again", hits[2] + (DateTime.GameTime - hits[3]))
        end)
    end)
end

-- A SoldierHouse trains a Soldier.
Train = function()
    local house = Actor.Create("primitive-soldierhouse", true, { Owner = me, Location = CPos.New(20, 2) })
    local done = false
    Trigger.OnProduction(house, function() done = true end)
    Later(2, function()
        PwTest.Train(house, "primitive-soldier")
        Until("soldierhouse trains a soldier", 600, function() return done end)
    end)
end

-- A BuildMan beside the place builds a House.
Construct = function()
    local worker = Actor.Create("primitive-buildman", true, { Owner = me, Location = CPos.New(2, 9) })
    Later(2, function()
        local foundation
        PwTest.Construct(worker, "primitive-house", CPos.New(4, 9))
        Until("buildman builds a house", 900, function()
            local houses = Utils.Where(me.GetActorsByType("primitive-house"), function(h) return h.Location == CPos.New(4, 9) end)
            if #houses ~= 1 then return false end
            local house = houses[1]
            if not foundation then
                foundation = DateTime.GameTime
                Check(house.Health == 1, "House starts at 1 HP")
            end

            local age = DateTime.GameTime - foundation
            if age == PwTime.Ticks(1) then Check(house.Health == 104, "House rises to 104 HP on its first work tick") end
            if not PwTest.Finished(house) then return false end
            -- The original House goes from 1 HP to full in 288 ticks and releases its worker on that tick.
            Check(age == PwTime.Ticks(288) and house.Health == house.MaxHealth and worker.IsInWorld,
                "House reaches full HP and releases the Buildman at age 288 (measured " .. age / PwTime.TicksPerOriginal .. ")")
            return true
        end)
    end)
end

-- A RedElf with no mana regains 10.
ManaRegen = function()
    local red = Actor.Create("elf-redelf", true, { Owner = me, Location = CPos.New(14, 9) })
    red.Stance = "HoldFire"
    -- Start just after a global pulse so this still measures ten full intervals (Pw.exe 0x46090a).
    Later(16 - PwTime.Now % 16, function()
        PwTest.SetMana(red, 0)
        Until("redelf regains 10 mana", 400, function() return PwTest.Mana(red) >= 10 end)
    end)
end

-- A Unicorn's Cure heals a hurt RedElf by 60 HP.
Cure = function()
    local unicorn = Actor.Create("elf-unicorn", true, { Owner = me, Location = CPos.New(17, 12) })
    local hurt = Actor.Create("elf-redelf", true, { Owner = me, Location = CPos.New(18, 12) })
    unicorn.Stance = "HoldFire"
    hurt.Stance = "HoldFire"
    Later(2, function()
        hurt.Health = 10
        Until("cure heals 60 hp", 400, function() return hurt.Health >= 70 end)
    end)
end

-- A Soldier's body lies until it is gone.
Body = function()
    local soldier = Actor.Create("primitive-soldier", true, { Owner = enemy, Location = CPos.New(2, 14) })
    soldier.Stance = "HoldFire"
    Later(2, function()
        soldier.Kill()
        Later(1, function()
            Check(PwTest.Bodies(me, CPos.New(2, 14)) == 1, "soldier enters the graveyard")
            Until("soldier body lies", 1000, function() return PwTest.Bodies(me, CPos.New(2, 14)) == 0 end)
        end)
    end)
end

-- A dead Velociraptor comes back.
Respawn = function()
    local raptor = Actor.Create("wild-velociraptor", true, { Owner = creeps, Location = CPos.New(30, 30) })
    Later(2, function()
        raptor.Kill()
        Until("velociraptor respawns", 3000, function() return #creeps.GetActorsByType("wild-velociraptor") > 0 end)
    end)
end

-- A BuildMan gathers a bush: its first berries, then the first delivery.
Gather = function()
    Actor.Create("primitive-sanctuary", true, { Owner = me, Location = CPos.New(22, 20) })
    local bush = Actor.Create("berry-bush-1", true, { Owner = Player.GetPlayer("Neutral"), Location = CPos.New(16, 22) })
    local worker = Actor.Create("primitive-buildman", true, { Owner = me, Location = CPos.New(16, 24) })
    Later(2, function()
        local earned = PwTest.Earned(me)
        PwTest.Gather(worker, bush)
        Until("buildman first berries", 400, function() return PwTest.Carried(worker) > 0 end)
        Until("buildman first delivery", 1500, function() return PwTest.Earned(me) > earned end)
        Later(140, function() worker.Stop() end)
    end)
end

-- Recreate the measured skirmish geometry after the approach through the starting workers.
-- The bush is ten cells east and five cells south of the Sanctuary origin.
BerryRoute = function()
    -- Spawn after the other tests. A map-placed worker would change the Unicorn's slot and cast phase.
    local worker = Actor.Create("primitive-buildman", true, { Owner = me, Location = CPos.New(9, 25) })
    Actor.Create("primitive-sanctuary", true, { Owner = me, Location = CPos.New(3, 21) })
    local bush = Actor.Create("berry-bush-1", true, { Owner = Player.GetPlayer("Neutral"), Location = CPos.New(13, 26) })
    Later(2, function()
        local previous, loaded, trips = nil, nil, 0
        local earned = PwTest.Earned(me)
        PwTest.Gather(worker, bush)
        WaitFor("initial delivery and three settled berry deliveries", 500, function()
            local carried = PwTest.Carried(worker)
            if carried > 0 and not loaded then
                loaded = DateTime.GameTime
            elseif carried == 0 and loaded then
                trips = trips + 1
                local tick = DateTime.GameTime
                Check(PwTest.Earned(me) == earned + 12 * trips, "each delivery earns 12 berries")
                -- The lone worker starts at the cell center. The first return takes
                -- five diagonal and seventeen horizontal strides, then settles one
                -- pixel below the exit corner. Subsequent trips use seven and sixteen.
                if previous then
                    Check(tick - loaded == PwTime.Ticks(28), "28 ticks from loading to credit")
                    Check(tick - previous == PwTime.Ticks(103), "103 ticks between berry deliveries")
                else
                    Check(tick - loaded == PwTime.Ticks(5 + 17 + 5), "22 strides and 5 transition ticks from the first load")
                end
                previous, loaded = tick, nil
            end
            return trips == 4
        end)
    end)
end

-- A Pteras flies 8 cells.
Fly = function()
    local flyer = Actor.Create("tyrano-pteras", true, { Owner = me, Location = CPos.New(2, 20) })
    flyer.Stance = "HoldFire"
    Later(20, function()
        flyer.Move(CPos.New(10, 20))
        Until("pteras flies 8 cells", 400, function() return flyer.Location == CPos.New(10, 20) end)
    end)
end

-- A BuildMan repairs 100 HP of a House.
Repair = function()
    local house = Actor.Create("primitive-house", true, { Owner = me, Location = CPos.New(26, 10) })
    local worker = Actor.Create("primitive-buildman", true, { Owner = me, Location = CPos.New(26, 13) })
    Later(2, function()
        house.Health = house.MaxHealth / 2
        local from = house.Health
        local first, steps = nil, 0
        Trigger.OnDamaged(house, function(_, by, amount)
            if by ~= worker or amount >= 0 or steps >= 20 then return end
            first = first or DateTime.GameTime
            steps = steps + 1
            Check(amount == -5 and DateTime.GameTime == first + PwTime.Ticks(4 * (steps - 1)),
                "buildman repair step " .. steps .. " restores 5 HP on the four-tick schedule")
        end)
        PwTest.OrderOn(worker, "PwRepairBuilding", house)
        Until("buildman repairs 100 hp", 1200, function() return house.Health >= from + 100 end)
    end)
end
