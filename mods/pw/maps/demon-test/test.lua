-- The Demon race (rules/demon, docs/game/demon.md).
-- 1. The DemonDen trains Insects; an Insect builds a Tomb, which adds 10 population.
-- 2. Kill points: a Demon's health is its KP. Killing a living unit gives back a quarter of the victim's full health;
--    a machine gives nothing.
-- 3. Stone curse (Kelpa, level 1): costs 85 KP; the enemy turns to stone and can't move, until it wears off.
-- 4. Noxious gas (Warlock): costs 120 KP; hurts every living thing in the cloud, friends too, but no buildings.
-- 5. Quake (Warlock, level 1): costs 150 KP; hurts enemy buildings.
-- 6. Suicide (Warlock): the Warlock dies, and the enemy beside it takes 150.
-- 7. Rise death (Devil): costs 100 KP; three zombies rise.
-- 8. Invisibility: the MudMan and the Pixie are invisible to the other players; attacking doesn't reveal the MudMan;
--    an enemy Revolver (a detector) sees it.
-- 9. The Kelpa's fire reaches only what stands right before it (2 cells, not its 160 px range).
-- 10. The KingDemon's fire sweeps on in a line to its full range: it burns the enemies standing in a row behind its
--     target, and passes its friends.
-- 11. The Insect builds but can't repair: it can't be ordered onto a damaged Tomb.
-- 12. A wounded RiseZombie1 recovers one HP on each global 32-tick boundary.
-- 13. Two landed Phantoms separate after a scripted return without taking off.
-- 14. A hovering AngelElf and a landed Phantom share the same movement class.
WorldLoaded = function()
    me = Player.GetPlayer("Multi0")
    enemy = Player.GetPlayer("Enemy")
    me.Cash = 20000
    -- Room for every unit of the test (the DemonDen provides 9).
    for x = 2, 14, 3 do Actor.Create("demon-tomb", true, { Owner = me, Location = CPos.New(x, 30) }) end

    Later(5, Production)
    Later(5, KillPoints)
    Later(5, StoneCurse)
    Later(5, NoxiousGas)
    Later(5, Quake)
    Later(5, Suicide)
    Later(5, RiseDeath)
    Later(5, Invisible)
    Later(5, KelpaReach)
    -- After the Warlock's Suicide nearby (its blast would reach the row).
    Later(200, KingDemonFire)
    Later(5, NoRepair)
    -- Wait until RiseDeath has counted its summons.
    Later(120, ZombieRecovery)
    Later(5, function()
        PhantomReturn(17, false)
        PhantomReturn(9, true)
    end)
    Later(176, PhantomRecross)
    Later(245, function()
        MixedReturn(12, true)
        MixedReturn(20, false)
    end)
    FinishWhenDone("DEMON", 4000)
end

MixedReturn = function(row, hideTransport)
    local cell = CPos.New(15, row)
    local center = Map.CenterOfCell(cell)
    local overhead = center + WVec.New(0, 0, 16)
    local transport = Actor.Create("demon-phantom", true, { Owner = me, CenterPosition = overhead })
    local flyer
    Later(30, function()
        Check(transport.IsIdle and transport.CenterPosition == center, "Phantom lands before the mixed return")
        if hideTransport then PwCampaign.SetHidden(transport, true) end
    end)
    Later(35, function()
        flyer = Actor.Create("elf-angelelf", true, { Owner = me, CenterPosition = overhead })
        flyer.Stance = "HoldFire"
    end)
    Later(45, function()
        if not hideTransport then PwCampaign.SetHidden(flyer, true) end
    end)
    Later(50, function()
        Check(transport.IsInWorld ~= hideTransport and flyer.IsInWorld == hideTransport
            and flyer.CenterPosition == overhead, "only the returning aircraft is off the map")
        PwCampaign.SetHidden(hideTransport and transport or flyer, false)
    end)
    Later(130, function()
        local gap = flyer.CenterPosition - transport.CenterPosition
        Check(transport.IsInWorld and transport.CenterPosition == center and flyer.IsInWorld and gap.Z == 16,
            "the Phantom keeps its landing site and the AngelElf keeps its flight height")
        -- AngelElf (-10,-35,20,28) against Phantom (-22,-20,47,31).
        Check(gap.X <= -32 * 32 or gap.X >= 35 * 32 or gap.Y <= -13 * 32 or gap.Y >= 46 * 32,
            "the mixed pair clears contact at " .. tostring(cell) .. " (gap " .. tostring(gap) .. ")")
    end)
end

PhantomRecross = function()
    local center = Map.CenterOfCell(CPos.New(5, 23))
    -- A delayed marker gives Land a precise target instead of the cell center.
    local function Land(dx)
        local spot = center + WVec.New(dx, 0, 0)
        local marker = Actor.Create("demon-phantom", true, { Owner = me,
            CenterPosition = spot, CreationActivityDelay = 12 })
        local craft = Actor.Create("demon-phantom", true, { Owner = me,
            CenterPosition = spot + WVec.New(0, 0, 16), CreationActivityDelay = 3 })
        Later(1, function() craft.Land(marker) end)
        Later(4, function() marker.Destroy() end)
        return craft
    end

    local first, second = Land(32), nil
    Later(10, function() PwCampaign.SetHidden(first, true) end)
    Later(12, function() second = Land(-32) end)
    Later(22, function()
        Check(first.CenterPosition == center + WVec.New(32, 0, 0)
            and second.CenterPosition == center - WVec.New(32, 0, 0) and second.IsIdle,
            "the Phantoms land two pixels apart in the same cell")
        PwCampaign.SetHidden(first, false)
    end)
    Later(37, function()
        local gap = first.CenterPosition - second.CenterPosition
        Check(gap.Y == 0 and gap.X == 32 * 32 and first.Location ~= second.Location, "the Phantoms straddle the east cell boundary")
        PwCampaign.SetHidden(first, true)
        PwCampaign.SetHidden(second, true)
    end)
    Later(38, function()
        Check(not first.IsInWorld and not second.IsInWorld, "both Phantoms leave the map")
        PwCampaign.SetHidden(second, false)
    end)
    Later(39, function() PwCampaign.SetHidden(first, false) end)
    Later(55, function()
        local gap = first.CenterPosition - second.CenterPosition
        Check(first.IsInWorld and second.IsInWorld and first.IsIdle and second.IsIdle
            and first.CenterPosition.Z == center.Z and second.CenterPosition.Z == center.Z
            and gap.X == 47 * 32,
            "the landed Phantoms finish separating after both return (gap " .. gap.X / 32 .. "," .. gap.Y / 32 .. " px)")
    end)
end

PhantomReturn = function(row, enclosed)
    local cell = CPos.New(10, row)
    local center = Map.CenterOfCell(cell)
    local function Land()
        local actor = Actor.Create("demon-phantom", true,
            { Owner = me, CenterPosition = Map.CenterOfCell(CPos.New(7, row)) + WVec.New(0, 0, 16) })
        PwTest.MoveOrder(actor, cell)
        return actor
    end
    local function Grounded(actor)
        return actor.IsInWorld and actor.IsIdle and actor.CenterPosition.Z == center.Z
            and Contains(Split(PwTest.TargetTypes(actor), ","), "Ground")
    end
    local first, second = Land(), nil
    Later(60, function()
        Check(Grounded(first) and first.CenterPosition == center, "the first Phantom lands before hiding")
        PwCampaign.SetHidden(first, true)
    end)
    Later(65, function()
        Check(not first.IsInWorld and not first.IsDead, "the hidden Phantom frees its landing cell")
        second = Land()
    end)
    if enclosed then
        Later(120, function()
            for x = 9, 11 do
                for y = row - 1, row + 1 do
                    local pos = CPos.New(x, y)
                    if pos ~= cell then
                        local blocker = Actor.Create("demon-devil", true, { Owner = me, Location = pos })
                        blocker.Stance = "HoldFire"
                    end
                end
            end
        end)
    end
    Later(125, function()
        Trigger.OnAddedToWorld(first, Expect("the Phantom returns in row " .. row, function()
            Check(Grounded(first) and Grounded(second) and first.CenterPosition == center and second.CenterPosition == center,
                "both landed Phantoms share the exact position on return")
        end))
        PwCampaign.SetHidden(first, false)
    end)
    Later(126, function()
        local a, b = first.CenterPosition - center, second.CenterPosition - center
        Check(Grounded(first) and Grounded(second) and a.X == -b.X and a.Y == -b.Y
            and math.max(math.abs(a.X), math.abs(a.Y)) == 32, "each Phantom moves one pixel in the first original tick")
    end)
    if enclosed then
        Later(175, function()
            local gap = first.CenterPosition - second.CenterPosition
            Check(Grounded(first) and Grounded(second) and first.Location == cell and second.Location == cell
                and math.abs(gap.Y) == 31 * 32, "the enclosed pair clears contact without occupying a blocker's cell")
        end)
        return
    end
    Later(155, function()
        local a, b = first.CenterPosition, second.CenterPosition
        local dx, dy = math.abs(a.X - b.X), math.abs(a.Y - b.Y)
        Check(Grounded(first) and Grounded(second) and first.Health == first.MaxHealth and second.Health == second.MaxHealth
            and (dx == 47 * 32 or dy == 31 * 32), "the Phantoms stop at the CHR contact edge on the ground")
        for _, actor in ipairs({ first, second }) do
            local present = false
            local trigger = Trigger.OnEnteredFootprint({ actor.Location }, function(unit)
                if unit == actor then present = true end
            end)
            Later(2, function()
                Trigger.RemoveFootprintTrigger(trigger)
                Check(present, "the landed Phantom occupies its new cell")
            end)
        end
        Later(5, function()
            Check(first.CenterPosition == a and second.CenterPosition == b, "neither Phantom drifts after separation")
            PwTest.MoveOrder(first, CPos.New(13, row))
            WaitFor("the returned Phantom flies to a new landing site", 100, function()
                return Grounded(first) and first.Location == CPos.New(13, row) and second.CenterPosition == b
            end)
        end)
    end)
end

ZombieRecovery = function()
    local zombie = Actor.Create("demon-risezombie1", true, { Owner = me, Location = CPos.New(2, 12) })
    zombie.Stance = "HoldFire"
    Check(zombie.Health == 99, "a RiseZombie1 starts at 99 HP")
    local gains = { }
    Trigger.OnDamaged(zombie, function(_, _, amount)
        if amount < 0 then gains[#gains + 1] = DateTime.GameTime end
    end)
    Later(1, function() zombie.Health = 9 end)
    Later(8, function()
        Check(zombie.Health == 10 and #gains == 1 and gains[1] == PwTime.Ticks(128),
            "the RiseZombie1 recovers from 9 to 10 HP at tick 128")
    end)
    Later(40, function()
        Check(zombie.Health == 11 and #gains == 2 and gains[2] == PwTime.Ticks(160),
            "the RiseZombie1 gains its next HP at tick 160")
    end)
end

Production = function()
    local den = Actor.Create("demon-demonden", true, { Owner = me, Location = CPos.New(2, 2) })
    PwTest.Train(den, "demon-insect")
    WaitFor("the DemonDen trains an Insect", 400, function()
        return #me.GetActorsByType("demon-insect") == 1
    end, function(ok)
        if not ok then return end
        local insect = me.GetActorsByType("demon-insect")[1]
        local limit = PwTest.PopulationLimit(me)
        local before = #me.GetActorsByType("demon-tomb")
        PwTest.Construct(insect, "demon-tomb", CPos.New(9, 2))
        WaitFor("the Insect builds a Tomb", 800, function()
            local tombs = me.GetActorsByType("demon-tomb")
            return #tombs == before + 1 and PwTest.Finished(tombs[#tombs])
        end, function(built)
            if built then
                local adds = PwTest.Rule("demon-tomb", "ProvidesPopulation", "Amount")
                Check(PwTest.PopulationLimit(me) == limit + adds, "the Tomb adds " .. adds .. " population (" .. limit .. " -> " .. PwTest.PopulationLimit(me) .. ")")
            end
        end)
    end)
end

KillPoints = function()
    -- Brachiosaurus carries the living flag. Leave enough room for the full gain.
    local devil = Actor.Create("demon-devil", true, { Owner = me, Location = CPos.New(3, 8) })
    local brachio = Actor.Create("wild-brachiosaurus", true, { Owner = enemy, Location = CPos.New(5, 8) })
    devil.Stance = "HoldFire"
    Later(2, function()
        devil.Health = 100
        local expected = devil.Health + math.floor(brachio.MaxHealth / 4)
        PwTest.Damage(brachio, brachio.MaxHealth, devil)
        Check(brachio.IsDead and devil.Health == expected,
            "Brachiosaurus grants a quarter of its full HP as KP (" .. devil.Health .. ", expected " .. expected .. ")")
        devil.Destroy()
    end)

    local skeleton = Actor.Create("demon-skeleton", true, { Owner = me, Location = CPos.New(4, 12) })
    local victim = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = CPos.New(6, 12) })
    skeleton.Stance = "HoldFire"
    victim.Stance = "HoldFire"
    Later(2, function()
        skeleton.Health = 30
        victim.Health = 1
        skeleton.Attack(victim)
    end)
    WaitFor("a Skeleton kills a BuildMan", 300, function() return victim.IsDead end, function(ok)
        if not ok then return end
        -- Its share (PwKillPoints) of the BuildMan's full health, up to its own full health.
        local share = PwTest.Rule("demon-skeleton", "PwKillPoints", "Share")
        local gain = math.floor(PwTest.Rule("primitive-buildman", "Health", "HP") * share / 100)
        local kp = math.min(30 + gain, skeleton.MaxHealth)
        Check(skeleton.Health == kp, "it gains " .. share .. "% of the BuildMan's health as KP (" .. skeleton.Health .. ", expected " .. kp .. ")")
        local machine = Actor.Create("primitive-bowmachine", true, { Owner = enemy, Location = CPos.New(6, 14) })
        machine.Stance = "HoldFire"
        Later(2, function()
            machine.Health = 1
            skeleton.Attack(machine)
        end)
        WaitFor("the Skeleton destroys a BowMachine", 300, function() return machine.IsDead end, function(destroyed)
            if destroyed then
                Check(skeleton.Health == kp, "a machine gives no KP (" .. skeleton.Health .. ")")
            end
        end)
    end)
end

StoneCurse = function()
    local kelpa = Actor.Create("demon-kelpa", true, { Owner = me, Location = CPos.New(14, 6) })
    local target = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = CPos.New(17, 6) })
    kelpa.Stance = "HoldFire"
    target.Stance = "HoldFire"
    PwTest.CastOn(kelpa, "stone-curse", target)
    Later(30, function()
        Check(kelpa.Health == kelpa.MaxHealth, "no Stone curse below its level (" .. kelpa.Health .. " KP)")
        PwTest.GiveLevels(kelpa, PwTest.Rule("demon-kelpa", "PwSpell@STONE-CURSE", "MinLevel"))
        PwTest.CastOn(kelpa, "stone-curse", target)
        Later(30, function()
            local cost = PwTest.Rule("demon-kelpa", "PwSpell@STONE-CURSE", "Cost")
            Check(kelpa.Health == kelpa.MaxHealth - cost, "Stone curse costs " .. cost .. " KP (" .. kelpa.Health .. ")")
            local at = target.Location
            target.Move(CPos.New(17, 14))
            -- The curse lasts 66 ticks from the cast.
            Later(20, function()
                Check(target.Location == at, "the cursed PowerMan can't move")
                WaitFor("the curse wears off and it walks", 500, function() return target.Location ~= at end)
            end)
        end)
    end)
end

NoxiousGas = function()
    local warlock = Actor.Create("demon-warlock", true, { Owner = me, Location = CPos.New(22, 4) })
    local foe = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = CPos.New(27, 7) })
    local friend = Actor.Create("demon-skeleton", true, { Owner = me, Location = CPos.New(28, 7) })
    local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = CPos.New(26, 9) })
    foe.Stance = "HoldFire"
    friend.Stance = "HoldFire"
    Later(10, function() PwTest.CastAt(warlock, "noxious-gas", CPos.New(27, 8)) end)
    WaitFor("the cloud hurts the enemy PowerMan", 300, function() return foe.Health < foe.MaxHealth end, function(ok)
        if not ok then return end
        local cost = PwTest.Rule("demon-warlock", "PwSpell@NOXIOUS-GAS", "Cost")
        Check(warlock.Health == warlock.MaxHealth - cost, "Noxious gas costs " .. cost .. " KP (" .. warlock.Health .. ")")
        Later(60, function()
            Check(friend.IsDead or friend.Health < friend.MaxHealth, "it hurts the Warlock's own Skeleton too")
            Check(house.Health == house.MaxHealth, "it doesn't hurt buildings")
        end)
    end)
end

Quake = function()
    local warlock = Actor.Create("demon-warlock", true, { Owner = me, Location = CPos.New(22, 16) })
    local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = CPos.New(27, 18) })
    Later(10, function() PwTest.CastAt(warlock, "quake", CPos.New(28, 18)) end)
    Later(60, function()
        Check(warlock.Health == warlock.MaxHealth and house.Health == house.MaxHealth, "no Quake below its level")
        PwTest.GiveLevels(warlock, PwTest.Rule("demon-warlock", "PwSpell@QUAKE", "MinLevel"))
        PwTest.CastAt(warlock, "quake", CPos.New(28, 18))
        WaitFor("Quake hurts an enemy House", 300, function() return house.Health < house.MaxHealth end, function(ok)
            if ok then
                local cost = PwTest.Rule("demon-warlock", "PwSpell@QUAKE", "Cost")
                Check(warlock.Health == warlock.MaxHealth - cost, "Quake costs " .. cost .. " KP (" .. warlock.Health .. ")")
            end
        end)
    end)
end

Suicide = function()
    local warlock = Actor.Create("demon-warlock", true, { Owner = me, Location = CPos.New(14, 24) })
    local foe = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = CPos.New(16, 24) })
    foe.Stance = "HoldFire"
    Later(10, function() PwTest.CastSelf(warlock, "suicide") end)
    WaitFor("a Warlock's Suicide kills it", 100, function() return warlock.IsDead end, function(ok)
        if ok then
            local damage = PwTest.Rule("demon-warlock", "PwSpell@SUICIDE", "Damage")
            Check(foe.Health == math.max(foe.MaxHealth - damage, 0), "the PowerMan beside it takes " .. damage .. " (" .. foe.Health .. " of " .. foe.MaxHealth .. ")")
        end
    end)
end

RiseDeath = function()
    local devil = Actor.Create("demon-devil", true, { Owner = me, Location = CPos.New(4, 22) })
    devil.Stance = "HoldFire"
    local wounded = devil.MaxHealth - 80
    devil.Health = wounded
    PwTest.CastSelf(devil, "rise-death")
    WaitFor("a Devil raises three zombies", 100, function()
        return #me.GetActorsByTypes({ "demon-risezombie1", "demon-risezombie2" }) == 3
    end, function(ok)
        if ok then
            local cost = PwTest.Rule("demon-devil", "PwSpell@RISE-DEATH", "Cost")
            Check(devil.Health == wounded - cost, "Rise death costs " .. cost .. " KP (" .. devil.Health .. ")")
        end
    end)
end

Invisible = function()
    local mud = Actor.Create("demon-mudman", true, { Owner = me, Location = CPos.New(26, 27) })
    local pixie = Actor.Create("elf-pixie", true, { Owner = me, Location = CPos.New(30, 24) })
    local victim = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = CPos.New(28, 27) })
    victim.Stance = "HoldFire"
    Later(5, function()
        Check(not PwTest.CanSee(enemy, mud) and PwTest.CanSee(me, mud), "a MudMan is invisible to the other players, not to its owner")
        Check(not PwTest.CanSee(enemy, pixie), "so is a Pixie")
        mud.Attack(victim)
        WaitFor("the MudMan attacks", 200, function() return victim.IsDead or victim.Health < victim.MaxHealth end, function(ok)
            if not ok then return end
            Check(not PwTest.CanSee(enemy, mud), "attacking doesn't reveal it")
            local revolver = Actor.Create("primitive-revolver", true, { Owner = enemy, Location = CPos.New(30, 31) })
            Later(5, function()
                Check(PwTest.CanSee(enemy, mud), "an enemy Revolver, a detector, sees it")
            end)
        end)
    end)
end

KelpaReach = function()
    -- A Kelpa ordered to attack an enemy Powerman 4 cells away has to walk up to it: its fire only reaches what
    -- stands right before it. Other sections' units may wander over and hit the Powerman; only the Kelpa's hit counts.
    local start = CPos.New(20, 30)
    local kelpa = Actor.Create("demon-kelpa", true, { Owner = me, Location = start })
    local foe = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = CPos.New(24, 30) })
    foe.Stance = "HoldFire"
    local firedFrom
    Trigger.OnDamaged(foe, function(_, attacker)
        if attacker == kelpa and not firedFrom then firedFrom = kelpa.Location end
    end)
    Later(1, function() kelpa.Attack(foe) end)
    WaitFor("the Kelpa breathes fire on the Powerman", 400, function() return firedFrom ~= nil end, function(ok)
        if ok then
            Check((firedFrom - foe.Location).Length <= 2, "the Kelpa had to come within 2 cells to reach it (fired from "
                .. firedFrom.X .. "," .. firedFrom.Y .. ")")
        end
    end)
end

KingDemonFire = function()
    -- A KingDemon fires at the first of three Buildmen in a row; a Skeleton of its own stands in the line too.
    local king = Actor.Create("demon-kingdemon", true, { Owner = me, Location = CPos.New(8, 27) })
    local row = { }
    for i, x in ipairs({ 10, 12, 13 }) do
        row[i] = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = CPos.New(x, 27) })
        row[i].Stance = "HoldFire"
    end
    local friend = Actor.Create("demon-skeleton", true, { Owner = me, Location = CPos.New(11, 27) })
    friend.Stance = "HoldFire"
    local burnt = { }
    for i, b in ipairs(row) do
        Trigger.OnDamaged(b, function(_, attacker) if attacker == king then burnt[i] = true end end)
    end
    local friendHurt = false
    Trigger.OnDamaged(friend, function(_, attacker) if attacker == king then friendHurt = true end end)
    Later(1, function() king.Attack(row[1]) end)
    WaitFor("the KingDemon's fire burns the three Buildmen in its line", 400, function()
        return burnt[1] and burnt[2] and burnt[3]
    end, function(ok)
        if ok then Check(not friendHurt, "the fire passes the KingDemon's own Skeleton") end
    end)
end

NoRepair = function()
    local tomb = Actor.Create("demon-tomb", true, { Owner = me, Location = CPos.New(2, 26) })
    local insect = Actor.Create("demon-insect", true, { Owner = me, Location = CPos.New(6, 27) })
    Later(2, function()
        tomb.Health = math.floor(tomb.MaxHealth / 2)
        Later(2, function()
            Check(not PwTest.CanOrder(insect, "PwRepairBuilding", tomb), "an Insect can't be ordered to repair a damaged Tomb")
        end)
    end)
end
