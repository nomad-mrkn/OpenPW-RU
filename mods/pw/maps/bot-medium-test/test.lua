-- Test: Medium AI (ai.yaml @medium). Two sections with separate players.
-- The map enables expansion after 600 ticks and attack escorts after 200.
-- Top: MedPrim, a Medium Primitive AI, has a Sanctuary with two berry bushes beside it, a PowerHouse, a BlackSmith,
-- a LandIncreaser, a SkyHouse, houses and six BuildMen, and plenty of berries; three more bushes stand ~33 cells
-- east. Its enemy's House is far to the south-east.
-- 1. It builds a Trap by the berry bushes nearest its base (BushDefenses).
-- 2. It trains Revolvers (its detector) and posts one between the Sanctuary and those bushes, one at the base's edge
--    toward the enemy.
-- 3. It builds a second Sanctuary by the far bushes (ExpansionDelay).
-- Bottom: MedElf, a Medium Elf AI, has a Heaven, the halls (a ManaHall trains Pixies, its detector), trees, 14
-- idle RedElves and two Pixies, which take the home and edge posts; its enemy's House is far to the south-east.
-- 4. The RedElves attack, and the Pixie it trains next goes with them (more than 20 cells from the Heaven, near an
--    attacking RedElf). Without the two at the start it would be the third Pixie, about 3400 ticks of training (one
--    at a time), and the attack can be back home before it is out.
local function Near(a, cell, cells)
    local dx, dy = a.Location.X - cell.X, a.Location.Y - cell.Y
    return dx * dx + dy * dy <= cells * cells
end

local function Any(list, cond)
    for _, a in ipairs(list) do
        if not a.IsDead and a.IsInWorld and cond(a) then return true end
    end
    return false
end

WorldLoaded = function()
    Check(PwTest.AssemblyWaiting(7, 8, 8) and not PwTest.AssemblyWaiting(7, 8, 9),
        "A missing member holds the squad through update eight only")
    Check(not PwTest.AssemblyWaiting(8, 8, 1), "Full arrival releases the squad immediately")
    Check(PwTest.AssemblyStep(100, true) == 61 and PwTest.AssemblyStep(10, true) == 1,
        "Equal positive scores keep the first step of the clamped 70 percent window")
    Check(PwTest.AssemblyStep(100, false) == 100, "Zero clearance falls back to the target")
    local prim = Player.GetPlayer("MedPrim")
    local elf = Player.GetPlayer("MedElf")
    prim.Cash = 30000
    elf.Cash = 5000

    -- Four enemy MudMen call for two Revolvers. Ten call for three Pixies including the escort.
    for i = 1, 4 do
        Actor.Create("demon-mudman", true, { Owner = Player.GetPlayer("MedPrimTarget"), Location = CPos.New(74 + i, 43) })
    end
    -- Keep the enemy House closer to the squad than the detector test's MudMen.
    for i = 0, 9 do
        Actor.Create("demon-mudman", true, { Owner = Player.GetPlayer("MedElfTarget"), Location = CPos.New(82 + i % 5, 85 + math.floor(i / 5)) })
    end

    -- The posts, as PwDetectorBotModule finds them: the Sanctuary's centre (7,6), its nearest bush (14,5); the enemy
    -- House (80,40) gives the edge 10 cells toward it.
    local home = CPos.New(10, 5)
    local edge = CPos.New(16, 10)
    local bush = CPos.New(14, 5)
    local far = CPos.New(41, 6)

    WaitFor("MedPrim builds a Trap by its berry bushes", 4000, function()
        return Any(prim.GetActorsByType("primitive-trap"), function(t) return Near(t, bush, 5) end)
    end)
    WaitFor("MedPrim posts a Revolver between the Sanctuary and the bushes, another at the base's edge", 7000, function()
        local revolvers = prim.GetActorsByType("primitive-revolver")
        return Any(revolvers, function(r) return Near(r, home, 4) end) and Any(revolvers, function(r) return Near(r, edge, 4) end)
    end)
    WaitFor("MedPrim builds a second Sanctuary by the far bushes", 7000, function()
        return Any(prim.GetActorsByType("primitive-sanctuary"), function(s) return Near(s, far, 10) end)
    end)

    local heaven = CPos.New(7, 50)
    Check(PwTest.GroundAttacks(elf) == 0, "No attack at map load")
    Check(PwTest.ArmyRequest(elf, "elf-redelf") == 10 and PwTest.ArmyRequest(elf, "elf-whiteelf") == 5
        and PwTest.ArmyRequest(elf, "elf-dragon") == 5, "The opening requests all three tiers")
    Check(PwTest.ArmyRequest(prim, "primitive-soldier") == 10 and PwTest.ArmyRequest(prim, "primitive-bowmachine") == 5
        and PwTest.ArmyRequest(prim, "primitive-chief") == 5, "Primitive opening requests use the Primitive roster")
    Check(PwTest.ArmyRequest(prim, "elf-redelf") == 0 and PwTest.ArmyRequest(elf, "elf-pixie") == 0,
        "Opening tiers exclude other factions and detectors")
    WaitFor("The Red Hall trains a missing WhiteElf before surplus RedElves", 3000, function()
        return PwTest.QueueLength(MedElfRedHall) > 0
    end, function(ok)
        if ok then Check(PwTest.Training(MedElfRedHall, "elf-whiteelf"), "First Red Hall training fills an army request") end
    end)
    WaitFor("MedElf gathers its first ground squad between its base and the enemy", 2500, function()
        local point = PwTest.AssemblyPoint(elf)
        if point.X <= 30 or point.X >= 70 or PwTest.GroundAttacks(elf) ~= 1 then return false end
        local arrived = 0
        for _, r in ipairs(elf.GetActorsByType("elf-redelf")) do
            if not r.IsDead and r.IsInWorld and Near(r, point, 4) then arrived = arrived + 1 end
        end
        return arrived >= 2
    end, function(ok)
        if not ok then return end
        Check(PwTest.ArmyRequest(elf, "elf-redelf") == 0 and PwTest.ArmyRequest(elf, "elf-dragon") == 0
            and PwTest.ArmyRequest(elf, "elf-whiteelf") == 6, "First attack replaces tiers with 50 + 10 percent for ten MudMen")
        WaitFor("MedElf departs without counting the wait as another attack", 1800, function()
            return PwTest.Departed(elf) and PwTest.AssemblyPoint(elf).X == 0 and PwTest.GroundAttacks(elf) == 1
        end, function(departed)
            if departed then
                Check(PwTest.ArmyRequest(elf, "elf-whiteelf") == 6,
                    "Assembly updates do not add another counter bonus")
            end
        end)
    end)
    Actor.Create("elf-pixie", true, { Owner = elf, Location = CPos.New(10, 47) })
    Actor.Create("elf-pixie", true, { Owner = elf, Location = CPos.New(12, 47) })
    WaitFor("MedElf's attack has a Pixie with it", 8000, function()
        local out = { }
        for _, r in ipairs(elf.GetActorsByType("elf-redelf")) do
            if not r.IsDead and r.IsInWorld and not Near(r, heaven, 20) then out[#out + 1] = r end
        end
        return Any(elf.GetActorsByType("elf-pixie"), function(p)
            return not Near(p, heaven, 20) and Any(out, function(r) return Near(p, r.Location, 8) end)
        end)
    end)
    FinishWhenDone("BOT MEDIUM", 8500)
end
