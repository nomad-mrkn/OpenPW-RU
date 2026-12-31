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

    FinishWhenDone("COMBAT_PARITY", 600)
end
