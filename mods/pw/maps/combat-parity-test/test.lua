-- Focused combat parity checks (OPW-47s): damage formula, armour floor, levels, range, shield soak,
-- target masks, projectile modes, splash, lightning and the Devil's direct range comparator.
local me, enemy

local function Hit(weapon, bonus, targetType)
    return math.max(1, PwTest.Weapon(weapon, "Damage") + bonus - PwTest.RuleOr(targetType, "PwArmor", "Value", 0))
end

local function At(x, y) return CPos.New(x, y) end

local function SamePosition(actor, position)
    local current = actor.CenterPosition
    return current.X == position.X and current.Y == position.Y and current.Z == position.Z
end

local function FirstHit(label, attacker, target, damage, timeout)
    local full = target.MaxHealth
    WaitFor(label, timeout or 400, function() return target.IsDead or target.Health < full end, function(ok)
        if ok and not target.IsDead then
            Check(full - target.Health == damage,
                label .. " for " .. damage .. " (did " .. (full - target.Health) .. ")")
        end
    end)
end

local function AttackLater(delay, attacker, target)
    Later(delay, function()
        target.Stance = "HoldFire"
        PwTest.OrderOn(attacker, "Attack", target)
    end)
end

local function HiddenAttack(unit, weapon, row, distance)
    local source = Actor.Create(unit, true, { Owner = me, Location = At(60, row) })
    local target = Actor.Create("demon-devil", true, { Owner = enemy, Location = At(60 + distance, row) })
    source.Stance, target.Stance = "HoldFire", "HoldFire"
    if unit == "demon-devil" then source.GrantCondition("deca") end
    local damage = Hit(weapon, 0, target.Type)
    local hits = 0
    Trigger.OnDamaged(target, function(_, attacker, amount)
        if amount <= 0 then return end
        hits = hits + 1
        Check(attacker == source and amount == damage, weapon .. " keeps its source and damage")
        Check(not source.IsDead and source.IsInWorld == (hits > 1),
            weapon .. " hits first while hidden and again after return")
    end)

    -- Remove on the order frame, before the armament starts reloading.
    Later(2, function()
        PwTest.OrderOn(source, "Attack", target)
        PwCampaign.SetHidden(source, true)
    end)
    Later(50, function()
        Check(not source.IsInWorld and not PwTest.IsReloading(source) and hits == 0,
            weapon .. " does not fire when hidden before preparation")
        PwCampaign.SetHidden(source, false)
        Later(2, function() PwTest.OrderOn(source, "Attack", target) end)
        WaitFor(weapon .. " starts preparing", 20, function()
            return source.IsInWorld and PwTest.IsReloading(source)
        end, function(ok)
            if not ok then return end
            Check(hits == 0, weapon .. " prepares before damage")
            PwCampaign.SetHidden(source, true)
            WaitFor(weapon .. " completes the prepared hit while hidden", 40, function()
                return hits == 1 and not source.IsInWorld
            end, function(hit)
                if not hit then return end
                PwCampaign.SetHidden(source, false)
                Later(2, function() PwTest.OrderOn(source, "Attack", target) end)
                WaitFor(weapon .. " attacks after return", 100, function() return hits >= 2 end,
                    function() source.Stop() end)
            end)
        end)
    end)
end

local function HiddenTarget(unit, weapon, row, distance, inFlight)
    local label = weapon .. (inFlight and " in flight" or " during preparation")
    local source = Actor.Create(unit, true, { Owner = me, Location = At(60, row) })
    local target = Actor.Create("demon-devil", true, { Owner = enemy, Location = At(60 + distance, row) })
    source.Stance, target.Stance = "HoldFire", "HoldFire"
    if unit == "demon-devil" then source.GrantCondition("deca") end
    local expected = target.Health - Hit(weapon, 0, target.Type)
    local hits = 0
    Trigger.OnDamaged(target, function(_, attacker, amount)
        if amount <= 0 then return end
        hits = hits + 1
        Check(attacker == source and not target.IsInWorld, label .. " damages the absent target")
    end)
    Later(2, function() PwTest.OrderOn(source, "Attack", target) end)
    WaitFor(label .. " starts attack", 20, function()
        return PwTest.IsReloading(source)
    end, function(ok)
        if not ok then return end
        local function Hide()
            Check(target.IsInWorld and hits == 0, label .. " hides before impact")
            PwCampaign.SetHidden(target, true)
        end
        -- At four cells the arrow hits 19 world ticks after the reload starts.
        if inFlight then Trigger.AfterDelay(17, Hide) else Hide() end
        local bystander
        if weapon == "Apocalypse" then
            Later(1, function()
                bystander = Actor.Create("demon-devil", true, { Owner = enemy, Location = target.Location })
                bystander.Stance = "HoldFire"
            end)
        end
        Later(22, function()
            source.Stop()
            Check(not target.IsInWorld and not target.IsDead and hits == 1 and target.Health == expected,
                label .. " hits the hidden target once")
            if weapon == "Apocalypse" then
                Check(bystander.IsInWorld and SamePosition(bystander, target.CenterPosition) and bystander.Health == bystander.MaxHealth,
                    "Apocalypse spares the unit on the hidden target's cell")
            end
            PwCampaign.SetHidden(target, false)
            Later(2, function()
                Check(target.IsInWorld and target.Health == expected and hits == 1,
                    label .. " preserves damage on return")
            end)
        end)
    end)
end

local function LethalHiddenArrow()
    local source = Actor.Create("demon-skeleton", true, { Owner = me, Location = At(60, 76) })
    local target = Actor.Create("demon-devil", true, { Owner = enemy, Location = At(64, 76) })
    source.Stance, target.Stance = "HoldFire", "HoldFire"
    target.Health = 1
    local kills, returned = 0, false
    Trigger.OnKilled(target, function(self, killer)
        kills = kills + 1
        Check(killer == source and not PwCampaign.TeamMemberPresent(self, true),
            "the hidden arrow victim leaves the living team on death")
        PwCampaign.SetHidden(self, false)
    end)
    Later(2, function() PwTest.OrderOn(source, "Attack", target) end)
    WaitFor("the lethal arrow starts preparing", 20, function()
        return PwTest.IsReloading(source)
    end, function(ok)
        if not ok then return end
        Trigger.OnAddedToWorld(target, function() returned = true end)
        PwCampaign.SetHidden(target, true)
        Later(1, function()
            Check(not target.IsInWorld and PwCampaign.TeamMemberPresent(target, true),
                "the hidden arrow victim counts as alive before impact")
        end)
        Later(22, function()
            source.Stop()
            Check(kills == 1 and not returned, "the arrow kills once and a scene return cannot revive the victim")
        end)
    end)
end

-- Both attacks prepare while the target is alive. The first kills it during
-- the scene, before the second releases. A new occupant must not inherit the hit.
local function HiddenFollowUp(unit, weapon, row, distance)
    local cell = At(78, row)
    local first = Actor.Create(unit, true, { Owner = me, Location = At(78 - distance, row) })
    local second = Actor.Create(unit, true, { Owner = me, Location = At(78 + distance, row) })
    -- Buildman's arrow aim point is only (2,-3) pixels from the cell center.
    local target = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = cell })
    first.Stance, second.Stance, target.Stance = "HoldFire", "HoldFire", "HoldFire"
    if unit == "demon-devil" then
        first.GrantCondition("deca")
        second.GrantCondition("deca")
    end
    target.Health = 1
    local killed, replacement = false, nil
    Trigger.OnKilled(target, function(self, killer)
        killed = killer == first and not self.IsInWorld
    end)
    AttackLater(2, first, target)
    AttackLater(8, second, target)
    WaitFor(weapon .. " prepares both attacks before hiding", 20, function()
        return PwTest.IsReloading(first) and PwTest.IsReloading(second)
    end, function(ok)
        if not ok then return end
        PwCampaign.SetHidden(target, true)
        Later(1, function()
            Check(not target.IsInWorld and not target.IsDead, weapon .. " hides the living victim before both hits")
            replacement = Actor.Create("demon-devil", true, { Owner = enemy, Location = cell })
            replacement.Stance = "HoldFire"
        end)
        Later(22, function()
            Check(killed, weapon .. " first attack kills the hidden victim")
            Check(replacement.IsInWorld and SamePosition(replacement, Map.CenterOfCell(cell))
                and replacement.Health == replacement.MaxHealth, weapon .. " follow-up spares the replacement")
        end)
    end)
end

local function DirectPoison(unit, weapon, row, mode)
    local label = weapon .. " " .. mode
    local source = Actor.Create(unit, true, { Owner = me, Location = At(74, row) })
    local target = Actor.Create("demon-devil", true, { Owner = enemy, Location = At(78, row) })
    -- Devil's aim offset (+3,-27 pixels) puts the northern neighbor inside the terrain stun radius.
    local neighbor = Actor.Create("demon-devil", true, { Owner = enemy, Location = At(78, row - 1) })
    source.Stance, target.Stance, neighbor.Stance = "HoldFire", "HoldFire", "HoldFire"
    Later(2, function()
        PwTest.OrderOn(source, "Attack", target)
        -- Kill during the 14-world-tick windup. The other changes happen in flight.
        Later(mode == "killed" and 4 or 9, function()
            Check(target.Health == target.MaxHealth, label .. " before impact")
            if mode == "killed" then target.Kill() end
            if mode == "hidden" then PwCampaign.SetHidden(target, true) end
            if mode == "captured" then target.Owner = me end
        end)
        Later(15, function()
            source.Stop()
            if mode == "killed" then
                Check(target.IsDead, label .. " died before release")
            elseif mode == "captured" then
                Check(target.Owner == me and target.Health == target.MaxHealth and not PwTest.HasCondition(target, "stunned"),
                    label .. " spares the new owner")
            else
                Check(target.IsInWorld == (mode == "visible") and target.Health == target.MaxHealth - Hit(weapon, 0, target.Type),
                    label .. " damages the original target")
                Check(PwTest.HasCondition(target, "stunned"), label .. " stuns the original target")
            end
            Check(neighbor.Health == neighbor.MaxHealth and not PwTest.HasCondition(neighbor, "stunned"),
                label .. " spares the neighbor")
        end)
    end)
end

WorldLoaded = function()
    me = Player.GetPlayer("Combat")
    enemy = Player.GetPlayer("CombatFoe")

    -- These flyers need pixel range bonuses from PwArmament, not rounded percentages.
    Check(PwTest.RuleOr("elf-phoenix", "PwArmament", "FireDelay", -1) == 22, "Phoenix uses PwArmament on attack step 11")
    Check(PwTest.RuleOr("elf-dragon", "PwArmament", "FireDelay", -1) == 24, "Dragon uses PwArmament on attack step 12")
    Check(PwTest.RuleOr("elf-angelelf", "PwArmament", "FireDelay", -1) == 16, "AngelElf uses PwArmament on attack step 8")

    -- 1. Damage formula and armour floor.
    Later(5, function()
        local buildman = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(4, 4) })
        local powerman = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(5, 4) })
        AttackLater(1, buildman, powerman)
        FirstHit("a melee hit subtracts the target's armour", buildman, powerman, Hit("BuildManHit", 0, "primitive-powerman"))

        local weak = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(4, 8) })
        local armoured = Actor.Create("primitive-powerman-shield-of-peace", true, { Owner = enemy, Location = At(5, 8) })
        AttackLater(1, weak, armoured)
        FirstHit("a hit below the target's armour still deals 1", weak, armoured, 1)

        -- Morale: +50% attack rounded down before armour. Kept far from the other sections.
        local chief = Actor.Create("primitive-chief", true, { Owner = me, Location = At(60, 4) })
        local fighter = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(62, 4) })
        local target = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(63, 4) })
        local raised = math.floor(PwTest.Weapon("PowerManHit", "Damage")
            * PwTest.Rule("primitive-powerman", "FirepowerMultiplier@MORALE", "Modifier") / 100)
        AttackLater(1, fighter, target)
        FirstHit("morale raises attack before armour", fighter, target,
            math.max(1, raised - PwTest.RuleOr("primitive-buildman", "PwArmor", "Value", 0)))
    end)

    -- 2. Level attack and armour gains.
    Later(5, function()
        local man = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(4, 20) })
        local target = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(5, 20) })
        PwTest.GiveLevels(man, PwTest.Rule("primitive-powerman", "PwLevels", "MaxLevel"))
        local bonus = PwTest.Rule("primitive-powerman", "PwLevels", "AttackGain")
        AttackLater(1, man, target)
        FirstHit("a level 9 Powerman gains its attack bonus", man, target,
            Hit("PowerManHit", bonus, "primitive-buildman"))
    end)

    -- 3. Level range bonus is exact: a level 9 Soldier reaches 256 + 160 = 416 px (13 cells), not 14.
    Later(5, function()
        local maxLevel = PwTest.Rule("primitive-soldier", "PwLevels", "MaxLevel")
        local inside = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(4, 28) })
        local insideTarget = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(17, 28) })
        local outside = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(4, 32) })
        local outsideTarget = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(18, 32) })
        PwTest.GiveLevels(inside, maxLevel)
        PwTest.GiveLevels(outside, maxLevel)
        inside.Stance = "HoldFire"
        outside.Stance = "HoldFire"
        insideTarget.Stance = "HoldFire"
        outsideTarget.Stance = "HoldFire"
        local insideOrigin = inside.CenterPosition
        local outsideOrigin = outside.CenterPosition
        Later(1, function()
            PwTest.OrderOn(inside, "Attack", insideTarget)
            PwTest.OrderOn(outside, "Attack", outsideTarget)
        end)
        Later(5, function()
            Check(SamePosition(inside, insideOrigin), "a level 9 Soldier fires from 13 cells without moving")
            Check(not SamePosition(outside, outsideOrigin), "a level 9 Soldier moves toward a target 14 cells away")
            inside.Stop()
            outside.Stop()
        end)
        WaitFor("the 13-cell target is hit", 120, function()
            return insideTarget.IsDead or insideTarget.Health < insideTarget.MaxHealth
        end, function(ok)
            if ok and not insideTarget.IsDead then
                local bonus = PwTest.Rule("primitive-soldier", "PwLevels", "AttackGain")
                Check(insideTarget.MaxHealth - insideTarget.Health == Hit("SoldierArrow", bonus, "primitive-buildman"),
                    "the 13-cell shot deals its normal damage")
            end
        end)
    end)

    -- 4. Level delay reduction shortens the attack cycle exactly: Powerman's 22-tick delay is 0 at level 9.
    Later(5, function()
        local man = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(4, 38) })
        local target = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(5, 38) })
        PwTest.GiveLevels(man, PwTest.Rule("primitive-powerman", "PwLevels", "MaxLevel"))
        man.Stance = "HoldFire"
        target.Stance = "HoldFire"
        local hits = { }
        Trigger.OnDamaged(target, function(_, attacker)
            if attacker == man then hits[#hits + 1] = DateTime.GameTime end
        end)
        Later(1, function() PwTest.OrderOn(man, "Attack", target) end)
        WaitFor("a level 9 Powerman lands three blows", 80, function() return #hits >= 3 end, function(ok)
            if not ok then return end
            man.Stop()
            local expected = PwTime.Ticks(8)
            Check(hits[2] - hits[1] == expected and hits[3] - hits[2] == expected,
                "level 9 Powerman hits every 8 original ticks (" .. (hits[2] - hits[1]) .. ", " .. (hits[3] - hits[2]) .. " world ticks)")
        end)
    end)

    -- 5. Tracking arrow and path-piercing sword.
    Later(5, function()
        local archer = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(4, 46) })
        local mover = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(10, 46) })
        mover.Stance = "HoldFire"
        local before
        Later(1, function()
            PwTest.OrderOn(archer, "Attack", mover)
            Later(2, function()
                before = mover.Health
                PwTest.MoveOrder(mover, At(10, 49))
            end)
        end)
        WaitFor("a tracking arrow follows its moved target", 60, function()
            return before ~= nil and mover.Health < before
        end, function(ok)
            if ok then
                Check(before - mover.Health == Hit("SoldierArrow", 0, "primitive-powerman"),
                    "the tracking arrow hits the moved target once")
            end
            archer.Stop()
        end)

        local knight = Actor.Create("primitive-knight", true, { Owner = me, Location = At(4, 52) })
        local first = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(7, 52) })
        local second = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(9, 52) })
        first.Stance = "HoldFire"
        second.Stance = "HoldFire"
        Later(1, function() PwTest.OrderOn(knight, "Attack", first) end)
        WaitFor("a path-piercing sword hits two giants in a line", 120, function()
            return first.Health < first.MaxHealth and second.Health < second.MaxHealth
        end, function(ok)
            if not ok then return end
            knight.Stop()
            local damage = Hit("ShootSword", 0, "primitive-giant")
            Check(first.MaxHealth - first.Health == damage and second.MaxHealth - second.Health == damage,
                "the piercing sword hits each actor on its path once for " .. damage)
        end)
    end)

    -- 6. Lightning and splash: Red Eye hits air at once, ground at the centre and by distance.
    Later(5, function()
        local gargoyle = Actor.Create("demon-gargoyle", true, { Owner = me, Location = At(30, 6) })
        local center = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(33, 6) })
        local side = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(34, 6) })
        local diagonal = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(34, 7) })
        local flyer = Actor.Create("wild-pteranodon", true, { Owner = enemy, Location = At(33, 9) })
        for _, unit in ipairs({ gargoyle, center, side, diagonal }) do unit.Stance = "HoldFire" end
        flyer.Stance = "HoldFire"
        Later(2, function() PwTest.OrderOn(gargoyle, "Attack", center) end)
        WaitFor("Red Eye hits its ground target", 80, function()
            return center.Health < center.MaxHealth
        end, function(ok)
            if not ok then return end
            local full = Hit("RedEye", 0, "primitive-powerman")
            Check(center.MaxHealth - center.Health == full, "Red Eye deals " .. full .. " at the centre")
            Check(side.MaxHealth - side.Health == full - math.floor(full * 32 / 60),
                "Red Eye splash falls off at 32 px")
            Check(diagonal.MaxHealth - diagonal.Health == full - math.floor(full * 40 / 60),
                "Red Eye splash uses the original diagonal distance")
        end)
        Later(20, function()
            PwTest.OrderOn(gargoyle, "Attack", flyer)
        end)
        FirstHit("Red Eye hits an air target", gargoyle, flyer, Hit("RedEye", 0, "wild-pteranodon"), 100)
    end)

    -- 7. Shield soak: the pool absorbs damage and the unit keeps its health.
    Later(5, function()
        local white = Actor.Create("elf-whiteelf", true, { Owner = me, Location = At(30, 46) })
        local friend = Actor.Create("elf-blueelf", true, { Owner = me, Location = At(32, 46) })
        local attacker = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(33, 46) })
        white.Stance = "HoldFire"
        friend.Stance = "HoldFire"
        attacker.Stance = "HoldFire"
        Later(2, function()
            PwTest.GiveLevels(white, PwTest.Rule("elf-whiteelf", "PwSpell@SHIELD", "MinLevel"))
            PwTest.CastOn(white, "shield", friend)
        end)
        WaitFor("the shield is granted", 60, function() return PwTest.Shield(friend) > 0 end, function(ok)
            if not ok then return end
            local pool = PwTest.Shield(friend)
            local expected = Hit("PowerManHit", 0, "elf-blueelf")
            Later(1, function() PwTest.OrderOn(attacker, "Attack", friend) end)
            WaitFor("the shield absorbs the hit", 80, function() return PwTest.Shield(friend) < pool end, function(hit)
                if hit then
                    Check(friend.Health == friend.MaxHealth, "the shielded unit keeps its HP")
                    Check(pool - PwTest.Shield(friend) == expected,
                        "the shield pool drops by the post-armour hit (" .. (pool - PwTest.Shield(friend)) .. ")")
                end
                attacker.Stop()
            end)
        end)
    end)

    -- 8. Target masks: Trap hits ground only, not buildings or hoverers.
    Later(5, function()
        local trap = Actor.Create("primitive-trap", true, { Owner = me, Location = At(4, 60) })
        local ground = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(5, 60) })
        local trapBuilding = Actor.Create("primitive-trap", true, { Owner = me, Location = At(4, 64) })
        local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = At(5, 64) })
        local trapHover = Actor.Create("primitive-trap", true, { Owner = me, Location = At(4, 68) })
        local pixie = Actor.Create("elf-pixie", true, { Owner = enemy, Location = At(5, 68) })
        ground.Stance = "HoldFire"
        house.Stance = "HoldFire"
        pixie.Stance = "HoldFire"
        FirstHit("the Trap snaps at a ground unit beside it", trap, ground, Hit("TrapSnap", 0, "primitive-powerman"), 100)
        Later(80, function()
            Check(house.Health == house.MaxHealth, "the Trap does not strike a building")
            Check(pixie.Health == pixie.MaxHealth, "the Trap does not strike a hovering unit")
            trap.Stop()
            trapBuilding.Stop()
            trapHover.Stop()
        end)
    end)

    -- 9. Devil direct range comparator: longer axis + quarter of the shorter, in original pixels.
    Later(5, function()
        local cases = {
            { name = "axial", x = 224, y = 0, admitted = true, at = At(30, 24), targetAt = At(37, 24) },
            { name = "diagonal", x = 160, y = 160, admitted = true, at = At(30, 28), targetAt = At(35, 33) },
            { name = "outside", x = 224, y = 32, admitted = false, at = At(30, 34), targetAt = At(37, 35) },
        }
        for _, case in ipairs(cases) do
            local source = Actor.Create("demon-devil", true, { Owner = me, Location = case.at })
            local target = Actor.Create("wild-tyranosaurus", true, { Owner = enemy, Location = case.targetAt })
            source.Stance = "HoldFire"
            target.Stance = "HoldFire"
            local origin = source.CenterPosition
            local moved = false
            local hits, lastHit = 0, nil
            Trigger.OnDamaged(target, function(_, attacker, damage)
                if attacker ~= source or damage <= 0 then return end
                Check(damage == Hit("Apocalypse", 0, "wild-tyranosaurus"),
                    case.name .. " Devil impact deals its attack")
                local nowMoved = not SamePosition(source, origin)
                Check(nowMoved == not case.admitted, case.name .. " Devil fires from its start only when admitted")
                if lastHit then
                    Check(DateTime.GameTime - lastHit == PwTime.Ticks(41),
                        case.name .. " Devil impacts are 41 original ticks apart")
                end
                lastHit = DateTime.GameTime
                hits = hits + 1
            end)
            Later(2, function() PwTest.OrderOn(source, "Attack", target) end)
            WaitFor(case.name .. " Devil records its ordered impacts", 140, function()
                return hits >= (case.admitted and 3 or 1)
            end)
        end
    end)

    -- 10. A campaign hide preserves a living attacker's prepared hit.
    Later(5, function()
        HiddenAttack("demon-devil", "Apocalypse", 52, 3)
        HiddenAttack("demon-skeleton", "SkeletonArrow", 64, 4)
        HiddenTarget("demon-devil", "Apocalypse", 16, 3, false)
        HiddenTarget("demon-skeleton", "SkeletonArrow", 28, 4, false)
        HiddenTarget("demon-skeleton", "SkeletonArrow", 40, 4, true)
        LethalHiddenArrow()
        HiddenFollowUp("demon-devil", "Apocalypse", 16, 3)
        HiddenFollowUp("demon-skeleton", "SkeletonArrow", 28, 4)
        DirectPoison("tyrano-dilophos", "PoisonSpit", 8, "killed")
        for i, mode in ipairs({ "visible", "hidden", "captured" }) do
            DirectPoison("tyrano-dilophos", "PoisonSpit", 30 + 8 * i, mode)
            DirectPoison("wild-dilophosaurus", "DilophosaurusSpit", 54 + 8 * i, mode)
        end
    end)

    -- OPW-46i 4-group, ticks 1681-1710. Both workers received the same actor and click point.
    Later(5, function()
        local near = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(53, 53) })
        local target = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(54, 54) })
        local helper = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(50, 53) })
        near.Stance, target.Stance, helper.Stance = "HoldFire", "HoldFire", "HoldFire"
        Later(2, function()
            local origin, destination, rear = near.CenterPosition, target.CenterPosition, helper.CenterPosition
            local point = destination + WVec.New(0, -10 * 32, 0)
            local start = DateTime.GameTime
            local hit = false
            Trigger.OnDamaged(target, function(_, attacker, damage)
                if hit or damage <= 0 then return end
                hit = true
                Check(attacker == near and damage == 10 and target.Health == 90,
                    "The nearer worker lands the first hit for 10 HP")
                Check(SamePosition(near, origin + WVec.New(3 * 32, 3 * 32, 0)) and SamePosition(target, destination),
                    "The nearer worker takes one diagonal step and the victim stays put")
                local pos = helper.CenterPosition
                Check(pos.X > rear.X and pos.X < origin.X and pos.Y == rear.Y,
                    "The second worker is still approaching from the west at first damage")
                Check(DateTime.GameTime - start + 1 == PwTime.Ticks(10),
                    "The first hit takes 10 original ticks including the order update")
            end)
            PwTest.AttackAt(near, target, point)
            PwTest.AttackAt(helper, target, point)
            WaitFor("The group hits its own worker", 30, function() return hit end)
            -- Damage occurs on W19. Sample the completed tenth original tick on W20.
            WaitFor("The group reaches the tenth tick boundary", 12, function()
                return DateTime.GameTime - start >= PwTime.Ticks(10)
            end, function(ok)
                if not ok then return end
                Check(DateTime.GameTime - start == PwTime.Ticks(10) and target.Health == 90
                    and SamePosition(target, destination) and SamePosition(near, origin + WVec.New(3 * 32, 3 * 32, 0))
                    and SamePosition(helper, rear + WVec.New(50 * 32, 0, 0)),
                    "Both workers and their victim match the recorded positions at tick 1691")
            end)

            -- Pixel offsets from each worker's start, near X/Y then helper X/Y.
            -- The original switches orders on 1711, after four stationary samples.
            local contact = {
                { 4, 3, 80, 0 }, { 5, 3, 85, 0 }, { 6, 3, 89, 0 }, { 7, 3, 93, 0 },
                { 8, 4, 97, 0 }, { 9, 5, 101, -1 }, { 9, 6, 105, -2 }, { 8, 7, 110, -3 },
                { 7, 8, 114, -1 }, { 6, 8, 118, 1 }, { 6, 8, 122, 4 }
            }
            -- Delayed effects run after contact pushes. The Lua Tick observer runs before them.
            for tick = 1692, 1710 do
                Later(tick - 1681, function()
                    local offsets = tick < 1697 and { 3, 3, 5 * (tick - 1681), 0 }
                        or contact[math.min(tick - 1696, #contact)]
                    Check(DateTime.GameTime - start == PwTime.Ticks(tick - 1681)
                        and target.Health == 90 and SamePosition(target, destination)
                        and SamePosition(near, origin + WVec.New(offsets[1] * 32, offsets[2] * 32, 0))
                        and SamePosition(helper, rear + WVec.New(offsets[3] * 32, offsets[4] * 32, 0)),
                        "Worker positions and victim health match tick " .. tick)
                end)
            end
        end)
    end)

    FinishWhenDone("COMBAT_PARITY", 600)
end
