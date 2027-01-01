-- Test: Combat. Merged from combat-test, defence-test, levels-test (research/tools/merge_tests.py): each is a section of
-- this map, 54 cells from the next, with its own players; At(x, y) is a cell of the section. A
-- section's checks carry its name.

-- What a hit does (SubtractArmorDamage): the weapon's damage plus the attacker's attack bonus, minus the target type's
-- armour, at least 1; the numbers come from the rules, so a balance change doesn't break the checks.
local function Hit(weapon, bonus, targetType)
    return math.max(1, PwTest.Weapon(weapon, "Damage") + bonus - PwTest.RuleOr(targetType, "PwArmor", "Value", 0))
end

local BaseCheck, BaseWaitFor, BaseFinish = Check, WaitFor, FinishWhenDone
local Sections, Deadline = { }, 0

-- Recheck at each callback so a resumed game tests its visible player interface.
local function PlayerUI(probe)
    if not PwTest.IsReplay and not PwTest.IsLoadingGameSave then return true end
    local reason = PwTest.IsReplay and "observer replay" or "save catch-up"
    print("skipped - " .. probe .. " (" .. reason .. ")")
    return false
end

-- combat-test
do
    local function At(x, y) return CPos.New(x + 0, y + 0) end
    local function Check(ok, message) return BaseCheck(ok, "Combat: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Combat: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local AttackMove, ControlGroups, Exposure, Holding, FirstHit, RangedStandOff, GroupAttack, GroupEngage, GroupFocus, MeleeAround, Patrolling, MeleeBlocked, MissileModes, Repairing, Voices, WorldLoaded, enemy, me
    -- Combat. Damage is the original rule: attack minus the target's armour, at least 1 (docs/game/rules.md).
    -- 1. A melee hit (Powerman, attack 25) takes 25 from a Buildman (armour 0).
    -- 2. An arrow (Soldier, attack 20) takes 17 from a Powerman (armour 3).
    -- 4. A melee unit can hit a large building (Buildman, attack 10, on a PowerHouse, armour 0).
    -- 3. A weak hit still does 1 (Buildman, attack 10, on a Powerman with Shield of Peace, armour 10).
    -- 5. A worker repairs a damaged friendly building for a price (Builder), in the map's spare corner; not without
    --    the berries for the next step, not a whole one, not an enemy's.
    -- 6. Missiles (PwBullet): a tracking arrow hits a target that moved, and only it; a piercing sword hits each enemy
    --    on its path once, to full range, and passes allies; a fixed-endpoint arrow ignores its path and splashes.
    -- 7. Attack (attack-move): a Soldier sent past an enemy House attacks it on the way.
    -- 8. Patrol: a Soldier goes to the place and back, attacking an enemy beside its way, and goes on.
    -- 9. Exposure (PwExposure, its delay 100 ticks here): a player without a main building is exposed after the
    --    delay; its enemy then sees a marker on its invisible MudMan, not on the Soldier it already sees; a finished
    --    main building hides the player again.
    -- 10. All eight Powermen around a Giant can hit it. Buildmen can hit a House from a side or a corner.
    --    A defending Powerman cannot hit from two cells away.
    -- 11. A group sent with Attack at one of an enemy group spreads over it: six Powermen 12 cells away all hit within
    --    135 ticks. Right-clicked onto one, they stay on it: none of its neighbours is hit before it dies; then each hits
    --    one of them within 50 ticks (automatic targeting).
    -- 12. A ranged unit sent at an enemy building out of its reach shoots from range: a Soldier 12 cells from a House
    --    first hits it from more than 3 cells away (a melee unit walks next to it).
    -- 13. Control groups, with the keys: Ctrl+1 makes a group of the selected Powerman, Ctrl+2 of two others; 1 and 2
    --    then select each group again, whatever is selected before.
    -- 14. Hold (the command panel's Orders, key H): a selected Powerman on its way stops where it is and stays, and the
    --    next order ends the hold. The logical slots list Hold before Guard. The grid draws Guard first. A building
    --    selected alone has none, only what it trains.
    -- 15. Direct melee orders use attack rectangles for Buildman, Kelpa, Velocis, Triceratops, Picatyrano and Tyranos.
    WorldLoaded = function()
        me = Player.GetPlayer("Combat")
        enemy = Player.GetPlayer("Creeps")

        Later(5, function() FirstHit("primitive-powerman", "primitive-buildman", Hit("PowerManHit", 0, "primitive-buildman"), At(4, 4), At(5, 4)) end)
        Later(5, function() FirstHit("primitive-soldier", "primitive-powerman", Hit("SoldierArrow", 0, "primitive-powerman"), At(4, 12), At(10, 12)) end)
        Later(5, function() FirstHit("primitive-buildman", "primitive-powerman-shield-of-peace", Hit("BuildManHit", 0, "primitive-powerman-shield-of-peace"), At(4, 20), At(5, 20)) end)
        Later(5, function() FirstHit("primitive-buildman", "primitive-powerhouse", Hit("BuildManHit", 0, "primitive-powerhouse"), At(20, 20), At(22, 14), Player.GetPlayer("Melee"), Player.GetPlayer("MeleeFoe")) end)
        -- CHR 2, 64 and 81 use weapons with the air bit set in JW2_12. CHR 13 uses ShootSword.
        -- Reuse the Guard corner after its movement and observation window.
        Later(800, function()
            -- Stationary stock pairs, 96 px apart and facing east. The two-pixel
            -- projectile step leaves a different remainder for the two hit rectangles.
            FirstHit("primitive-flattop", "wild-galimimus", 75, At(5, 82), At(8, 82))
            FirstHit("primitive-flattop", "wild-pteranodon", 74, At(24, 82), At(27, 82))
            FirstHit("tyrano-mutant", "wild-galimimus", 99, At(5, 65), At(8, 65))
            FirstHit("tyrano-mutant", "wild-pteranodon", 100, At(24, 65), At(27, 65))
            -- Mutant still fires east at these offsets. The first is the nearest
            -- cell to the observed (+94,-64) shot. The second tests Dir08's 2:1 boundary.
            FirstHit("tyrano-mutant", "wild-galimimus", 99, At(40, 65), At(43, 63))
            FirstHit("tyrano-mutant", "wild-pteranodon", 100, At(60, 44), At(64, 41))
            FirstHit("tyrano-eggthrower", "wild-galimimus", 98, At(40, 82), At(43, 82))
            FirstHit("elf-dragon", "wild-galimimus", 69, At(40, 54), At(43, 54))
            FirstHit("primitive-soldier-venom-arrow", "wild-pteranodon", 34, At(40, 36), At(43, 36))
            FirstHit("primitive-giant", "wild-pteranodon", 45, At(60, 60), At(63, 60))
            FirstHit("wild-tyranosaurus", "wild-pteranodon", 100, At(76, 60), At(79, 60))
            FirstHit("wild-picatyrano", "wild-pteranodon", 100, At(60, 76), At(63, 76))

            -- Direct orders use the doubled CHR attack rectangle against the victim's single rectangle.
            -- Mirroring the Triceratops pair across the horizontal axis changes the result.
            local function Reach(kind, victim, x, y, dx, dy, inPlace, owner, opponent)
                local source = Actor.Create(kind, true, { Owner = owner or me, Location = At(x, y) })
                local target = Actor.Create(victim, true, { Owner = opponent or enemy, Location = At(x + dx, y + dy) })
                local label = kind .. " attacks " .. victim .. " at " .. dx .. "," .. dy
                source.Stance = "HoldFire"
                target.Stance = "HoldFire"
                -- A single CHR stride can close the gap without changing the occupied cell.
                local start, goal, hit
                Trigger.OnDamaged(target, function(_, attacker)
                    if attacker == source and not hit then
                        hit = source.CenterPosition
                        Check(goal.X == target.CenterPosition.X and goal.Y == target.CenterPosition.Y, label .. " against a stationary target")
                    end
                end)
                Later(1, function()
                    start = source.CenterPosition
                    goal = target.CenterPosition
                    PwTest.OrderOn(source, "Attack", target)
                end)
                WaitFor(label, 100, function() return hit ~= nil end, function(ok)
                    if ok then Check((hit == start) == inPlace, label .. (inPlace and " in place" or " after approaching")) end
                end)
            end
            -- Buildman against Buildman reaches 33 px east and 27 px west (CHR 0x370).
            Reach("primitive-buildman", "primitive-buildman", 8, 48, 1, 0, true)
            Reach("primitive-buildman", "primitive-buildman", 16, 48, -1, 0, false)
            Reach("primitive-buildman", "primitive-buildman", 24, 48, 1, 1, false)
            -- Velocis reaches 28 px south. A Galimimus one cell south starts at 30 px (CHR 0x370).
            Reach("tyrano-velocis", "wild-galimimus", 8, 56, 0, -1, true)
            Reach("tyrano-velocis", "wild-galimimus", 8, 64, 0, 1, false)
            Reach("tyrano-velocis", "wild-galimimus", 16, 56, 1, -1, true)
            Reach("tyrano-velocis", "wild-galimimus", 16, 64, 1, 1, false)
            Reach("wild-triceratops", "wild-galimimus", 54, 10, 1, -2, true)
            Reach("wild-triceratops", "wild-galimimus", 54, 22, 1, 2, false)
            Reach("wild-picatyrano", "wild-pteranodon", 66, 10, 2, -3, true)
            Reach("wild-picatyrano", "wild-pteranodon", 66, 22, 3, 0, false)
            Reach("tyrano-tyranos", "wild-pteranodon", 78, 10, 3, -1, true)
            Reach("tyrano-tyranos", "wild-pteranodon", 78, 22, 4, 0, false)

            -- Static direct orders from the melee observations. Offsets are cells from the
            -- target anchor (top left for House), travel is signed pixels, 32 world units each.
            -- Separate owners keep other tests' roaming troops and towers out of these fights.
            local melee, foe = Player.GetPlayer("Melee"), Player.GetPlayer("MeleeFoe")
            -- Kelpa against Powerman reaches 68 px east, 60 west and 58 south.
            Reach("demon-kelpa", "primitive-powerman", 24, 56, 2, 1, true, melee, foe)
            Reach("demon-kelpa", "primitive-powerman", 32, 56, -2, 0, false, melee, foe)
            -- At (4,0) and (-3,2) the original scores both targets 128. The earlier one wins.
            -- At (-2,2) the score drops to 96 and takes precedence over creation order.
            local function HoldChoice(x, firstX, firstY, secondX, secondY, preferFirst)
                local function Spawn(owner, dx, dy)
                    local unit = Actor.Create("tyrano-tyranos", true, { Owner = owner, Location = At(x + dx, 74 + dy) })
                    unit.Stance = "HoldFire"
                    return unit
                end
                local source = Spawn(melee, 0, 0)
                local first = Spawn(foe, firstX, firstY)
                local second = Spawn(foe, secondX, secondY)
                local chosen = nil
                local function Record(victim, attacker)
                    if attacker == source and not chosen then chosen = victim end
                end
                Trigger.OnDamaged(first, Record)
                Trigger.OnDamaged(second, Record)
                Later(1, function()
                    PwTest.OrderOn(source, "PwHold", source)
                    Later(65, function()
                        Check(chosen == (preferFirst and first or second), "Tyranos on Hold ranks targets at x=" .. x)
                    end)
                end)
            end
            HoldChoice(25, 4, 0, -3, 2, true)
            HoldChoice(45, -3, 2, 4, 0, true)
            HoldChoice(65, 4, 0, -2, 2, false)
            -- The two-cell weapon circle includes both targets, but only the eastern one touches.
            local function HoldContact(kind, victim, x, dx, dy, hits)
                local source = Actor.Create(kind, true, { Owner = melee, Location = At(x, 64) })
                local target = Actor.Create(victim, true, { Owner = foe, Location = At(x + dx, 64 + dy) })
                source.Stance = "HoldFire"
                if victim ~= "primitive-house" then target.Stance = "HoldFire" end
                local hit = false
                Trigger.OnDamaged(target, function(_, attacker)
                    if attacker == source then hit = true end
                end)
                Later(1, function()
                    local origin = source.CenterPosition
                    PwTest.OrderOn(source, "PwHold", source)
                    Later(65, function()
                        Check(source.CenterPosition == origin and hit == hits,
                            kind .. " on Hold respects contact at offset " .. dx .. "," .. dy)
                    end)
                end)
            end
            HoldContact("demon-kelpa", "primitive-powerman", 24, 2, 0, true)
            HoldContact("demon-kelpa", "primitive-powerman", 32, -2, 0, false)
            HoldContact("demon-kelpa", "primitive-powerman", 48, 2, 1, true)
            -- House top-left relative to Kelpa is (48,48) or (-16,-80) pixels.
            HoldContact("demon-kelpa", "primitive-house", 40, 2, 2, true)
            HoldContact("demon-kelpa", "primitive-house", 70, 0, -2, false)
            HoldContact("demon-kelpa", "primitive-house", 12, 3, 0, false)
            -- Both pairs are in the Tyranos scan. Only the second reaches its target.
            HoldContact("tyrano-tyranos", "tyrano-tyranos", 76, 4, -5, false)
            local tyranos = Actor.Create("tyrano-tyranos", true, { Owner = melee, Location = At(60, 64) })
            local contact = Actor.Create("tyrano-tyranos", true, { Owner = foe, Location = At(64, 58) })
            tyranos.Stance, contact.Stance = "HoldFire", "HoldFire"
            local landed = false
            Trigger.OnDamaged(contact, function(_, attacker)
                if attacker == tyranos then landed = true end
            end)
            Later(1, function()
                local origin = tyranos.CenterPosition
                -- The last southward CHR stride stops two pixels short of the click.
                local goal = origin + WVec.New(128 * 32, -148 * 32, 0)
                PwTest.MoveToPosition(contact, origin + WVec.New(128 * 32, -146 * 32, 0))
                Later(25, function()
                    Check(contact.CenterPosition == goal and not landed, "Tyranos reaches contact beyond six cells before Hold")
                    PwTest.OrderOn(tyranos, "PwHold", tyranos)
                    Later(65, function()
                        Check(tyranos.CenterPosition == origin and contact.CenterPosition == goal and landed,
                            "Tyranos on Hold hits beyond six cells without moving")
                    end)
                end)
            end)
            -- Guard may pursue. The eastern diagonal already touches, while the west side needs a step.
            local function GuardKelpa(y, dx, dy, inPlace)
                local source = Actor.Create("demon-kelpa", true, { Owner = melee, Location = At(16, y) })
                local target = Actor.Create("primitive-powerman", true, { Owner = foe, Location = At(16 + dx, y + dy) })
                source.Stance, target.Stance = "HoldFire", "HoldFire"
                Later(1, function()
                    local origin = source.CenterPosition
                    PwTest.OrderOn(source, "PwGuard", source)
                    WaitFor("guarding Kelpa hits at offset " .. dx .. "," .. dy, 150, function()
                        return target.Health < target.MaxHealth
                    end, function(ok)
                        if ok then Check((source.CenterPosition == origin) == inPlace,
                            "guarding Kelpa uses rectangle contact at " .. dx .. "," .. dy) end
                    end)
                end)
            end
            GuardKelpa(72, 2, 1, true)
            GuardKelpa(81, -2, 0, false)
            -- OPW-46i original ticks from mouse down to the first state 29.
            local preparation = {
                [0] = 1, [2] = 2, [3] = 4, [4] = 2, [6] = 6, [11] = 3, [14] = 4, [24] = 1,
                [27] = 2, [30] = 3, [31] = 3, [32] = 2, [36] = 3, [40] = 7, [51] = 2, [54] = 3
            }
            local function Contact(row, kind, victim, x, y, ox, oy, dx, dy, loss)
                local label = kind .. " vs " .. victim .. " (row " .. row .. ")"
                local source = Actor.Create(kind, true, { Owner = melee, Location = At(x + ox, y + oy) })
                local target = Actor.Create(victim, true, { Owner = foe, Location = At(x, y) })
                source.Stance = "HoldFire"
                if victim ~= "primitive-house" then target.Stance = "HoldFire" end
                Later(1, function()
                    local start, goal, hp = source.CenterPosition, target.CenterPosition, target.Health
                    local hits, moved, before = 0, false, start
                    local prepared, lastHit, lastHP
                    local issued = DateTime.GameTime
                    local windup = kind == "primitive-buildman" and 8 or 5
                    local interval = kind == "primitive-buildman" and 29 or 30
                    -- In OPW-46i the two workers start moving at t1711. Row 54
                    -- has two stationary hits and row 51 has three.
                    local recorded = row == 54 and 2 or 3
                    if row == 51 or row == 54 then
                        local leave = row == 51 and 78 or 55
                        local cycleEnd = PwTime.Ticks(preparation[row] + recorded * interval)
                        local origin, firstStep, followUp
                        Later(leave, function()
                            origin = source.CenterPosition
                            PwTest.MoveOrder(target, At(x + 7, y - 3))
                        end)
                        Trigger.OnDamaged(target, function(_, attacker)
                            if origin and followUp == nil then
                                followUp = attacker == source and target.Health == hp - (recorded + 1) * loss
                                Check(target.CenterPosition.X - source.CenterPosition.X > 39 * 32,
                                    label .. " lands the prepared blow beyond east contact")
                            end
                        end)
                        WaitFor(label .. " pursues the same worker and lands the next blow", 160, function()
                            if origin and not firstStep and source.CenterPosition ~= origin then
                                firstStep = DateTime.GameTime - issued
                                Check(firstStep > cycleEnd and firstStep <= cycleEnd + PwTime.Ticks(1),
                                    label .. " takes its first step after the attack cycle at W" .. cycleEnd .. " (got W" .. firstStep .. ")")
                                Check(source.CenterPosition == origin + WVec.New(7 * 32, 0, 0),
                                    label .. " starts pursuit seven pixels east of the last strike")
                            end
                            return firstStep and followUp
                        end)
                    end
                    local function SamplePreparation()
                        if not prepared and PwTest.IsReloading(source) then
                            prepared = DateTime.GameTime
                            Check(prepared - issued == PwTime.Ticks(preparation[row]),
                                label .. " starts preparation after " .. preparation[row]
                                .. " original ticks (got " .. (prepared - issued) .. " world ticks)")
                        end
                    end
                    Trigger.OnDamaged(target, function(_, attacker)
                        if hits >= recorded then return end
                        hits = hits + 1
                        local now = DateTime.GameTime
                        if lastHit then
                            Check(attacker == source and now - lastHit == PwTime.Ticks(interval),
                                label .. " hit " .. hits .. " follows after " .. interval .. " ticks (got " .. (now - lastHit) .. " world ticks)")
                            Check(target.CenterPosition == goal and lastHP - target.Health == loss,
                                label .. " hit " .. hits .. " costs " .. loss .. " HP on the stationary target")
                            lastHit, lastHP = now, target.Health
                            return
                        end
                        lastHit, lastHP = now, target.Health
                        -- Armament counts the preparation frame as the first world tick.
                        local elapsed = prepared and now - prepared + 1
                        Check(elapsed == PwTime.Ticks(windup),
                            label .. " first hit after " .. windup .. " ticks of preparation (got " .. tostring(elapsed) .. " world ticks)")
                        local p = source.CenterPosition
                        local tx, ty = (before.X - start.X) / 32, (before.Y - start.Y) / 32
                        Check(attacker == source and target.CenterPosition == goal, label .. " hits the stationary target")
                        Check(hp - target.Health == loss, label .. " first hit costs " .. loss .. " HP (did " .. (hp - target.Health) .. ")")
                        Check(moved == (dx ~= 0 or dy ~= 0) and tx == dx and ty == dy and p == before,
                            label .. " travel before damage expected " .. dx .. "," .. dy .. " px, got " .. tx .. "," .. ty
                            .. " px, moved=" .. tostring(moved) .. ", stable at hit=" .. tostring(p == before))
                    end)
                    -- Sample before the damage callback so a correction on the hit tick cannot pass.
                    WaitFor(label .. " lands " .. recorded .. " recorded hits", 100, function()
                        if hits == 0 then
                            before = source.CenterPosition
                            moved = moved or before ~= start
                            if not prepared then Trigger.AfterDelay(1, SamplePreparation) end
                        end
                        return hits == recorded
                    end)
                    PwTest.OrderOn(source, "Attack", target)
                    -- Include the first world tick so an early swing cannot escape observation.
                    Trigger.AfterDelay(1, SamplePreparation)
                end)
            end
            local builder, house, power = "primitive-buildman", "primitive-house", "primitive-powerman"
            Contact(0, builder, builder, 50, 82, -1, 0, 0, 0, 10)
            Contact(2, builder, builder, 34, 80, 1, 0, -5, 0, 10)
            Contact(3, builder, builder, 56, 82, 0, 1, 0, -15, 10)
            Contact(4, builder, builder, 64, 82, -1, -1, 3, 3, 10)
            Contact(6, builder, builder, 72, 82, 1, 1, -15, -15, 10)
            Contact(11, builder, "primitive-giant", 60, 68, 0, 1, 0, -10, 5)
            Contact(14, builder, "primitive-giant", 66, 68, 1, 1, -9, -9, 5)
            Contact(24, builder, house, 34, 72, -1, 0, 0, 0, 10)
            Contact(27, builder, house, 40, 72, 0, 1, 0, -5, 10)
            -- Keep this House out of the Hold ranking pair at (45,74).
            Contact(30, builder, house, 80, 82, 2, 1, -6, -6, 10)
            Contact(31, builder, house, 52, 72, -1, 1, 6, -6, 10)
            Contact(32, builder, house, 52, 64, 1, 1, 0, -5, 10)
            Contact(36, builder, "demon-insect", 72, 68, 1, 0, -10, 0, 10)
            Contact(40, builder, "demon-insect", 80, 68, 1, 1, -18, -18, 10)
            Contact(51, power, builder, 38, 60, 0, -1, 0, 7, 25)
            Contact(54, power, builder, 46, 60, -1, -1, 8, 8, 25)

            -- Isolate the Buildman's 29-tick cycle from the approach in OPW-46i 3-cross0.
            local function WorkerChase(y, interrupt)
                local source = Actor.Create(builder, true, { Owner = melee, Location = At(40, y) })
                local target = Actor.Create(builder, true, { Owner = foe, Location = At(41, y) })
                source.Stance, target.Stance = "HoldFire", "HoldFire"
                Later(1, function()
                    local issued, origin = DateTime.GameTime, source.CenterPosition
                    local hits, firstStep = 0, nil
                    Trigger.OnDamaged(target, function(_, attacker)
                        if attacker ~= source then return end
                        hits = hits + 1
                        if hits == 1 then PwTest.MoveOrder(target, At(43, y)) end
                    end)
                    PwTest.OrderOn(source, "Attack", target)
                    if interrupt then Later(15, function() PwTest.MoveOrder(source, At(36, y)) end) end
                    WaitFor(interrupt and "Move interrupts the worker's recovery" or "worker pursues and hits again", 110, function()
                        if not firstStep and source.CenterPosition ~= origin then
                            firstStep = DateTime.GameTime - issued
                            local cycleEnd = PwTime.Ticks(1 + 29)
                            if interrupt then
                                Check(firstStep > PwTime.Ticks(15) and firstStep < cycleEnd and source.CenterPosition.X < origin.X,
                                    "worker turns west before recovery ends (W" .. firstStep .. ")")
                            else
                                Check(firstStep > cycleEnd and firstStep <= cycleEnd + PwTime.Ticks(1),
                                    "worker waits for the full cycle before pursuit (W" .. firstStep .. ")")
                            end
                        end
                        if interrupt then return source.Location == At(36, y) and source.IsIdle and hits == 1 end
                        return firstStep and hits >= 2
                    end)
                end)
            end
            WorkerChase(20, false)
            WorkerChase(40, true)

            -- OPW-46i motion/3-cross0 and diagonal/6-cross0. Both targets start
            -- walking west 20 ticks before a friendly attack ten pixels above centre.
            local function Crossing(y, diagonal, friendly)
                local label = diagonal and "6-cross0" or friendly and "3-cross0" or "3-cross0 hostile control"
                local x = diagonal and 39 or 40
                local source = Actor.Create(builder, true, { Owner = melee, Location = At(40, y + 1) })
                local runner = Actor.Create(builder, true, { Owner = friendly and melee or foe, Location = At(x + 5, y) })
                source.Stance, runner.Stance = "HoldFire", "HoldFire"
                Later(1, function()
                    local origin, center = source.CenterPosition, Map.CenterOfCell(At(x, y))
                    PwTest.MoveToPosition(runner, center + WVec.New(100 * 32, 0, 0))
                    Later(20, function() PwTest.MoveToPosition(runner, center + WVec.New(-65 * 32, 0, 0)) end)
                    Later(40, function()
                        local issued, mismatch, samples = DateTime.GameTime, nil, 0
                        if friendly then
                            PwTest.AttackAt(source, runner, runner.CenterPosition + WVec.New(0, -10 * 32, 0))
                        else
                            PwTest.OrderOn(source, "Attack", runner)
                        end
                        local function SampleCrossing()
                            local elapsed = DateTime.GameTime - issued
                            if elapsed % PwTime.Ticks(1) ~= 0 then return false end
                            local t = elapsed / PwTime.Ticks(1)
                            local west, north, hp
                            if diagonal then
                                local nw = math.min(10, t) * 3
                                west = nw + math.min(8, math.max(0, t - 12)) * 5
                                north = nw + math.min(2, math.max(0, t - 10)) * 5
                                hp = t < 29 and 100 or 90
                            else
                                west = math.min(8, math.max(0, t - 33)) * 5
                                north = math.min(3, t) * 5
                                hp = t < 12 and 100 or t < 50 and 90 or 80
                            end
                            if source.CenterPosition ~= origin + WVec.New(-west * 32, -north * 32, 0) or runner.Health ~= hp
                                or runner.CenterPosition ~= center + WVec.New(-math.min(65, 5 * t) * 32, 0, 0) then
                                mismatch = mismatch or (t .. " source " .. tostring(source.CenterPosition - origin)
                                    .. " target " .. tostring(runner.CenterPosition - center) .. " HP " .. runner.Health)
                            end
                            samples = samples + 1
                            return t == 50
                        end
                        SampleCrossing()
                        WaitFor(label .. " completes the recorded chase", 52, SampleCrossing, function()
                            Check(not mismatch and samples == 51, label .. " positions and HP at 51 ticks (first mismatch "
                                .. tostring(mismatch) .. ", samples " .. samples .. ")")
                        end)
                    end)
                end)
            end
            Crossing(12, false, false)
            Crossing(30, false, true)
            Crossing(27, true, true)

            -- OPW-46i pilot, slots 21-24. Both workers receive Move on tick 1710.
            -- End position checks before other actors in the recording push the runners.
            local function PowerChase(row, y, start, last, dx, dy)
                local label = "Powerman pursuit " .. row
                -- Move the worker first. The recorded pursuit goal already includes
                -- the worker's step on ticks 1718, 1724 and 1731.
                local runner = Actor.Create(builder, true, { Owner = melee, Location = At(row == 51 and 56 or 57, y + 1) })
                local source = Actor.Create(power, true, { Owner = melee, Location = At(56, y) })
                source.Stance, runner.Stance = "HoldFire", "HoldFire"
                Later(1, function()
                    local issued, origin, center = DateTime.GameTime, source.CenterPosition, runner.CenterPosition
                    local mismatch, samples = nil, 0
                    PwTest.AttackAt(source, runner, center + WVec.New(0, -10 * 32, 0))
                    Later(1710 - start, function()
                        PwTest.MoveToPosition(runner, center + WVec.New(dx * 32, dy * 32, 0))
                    end)
                    local function Sample()
                        local elapsed = DateTime.GameTime - issued
                        if elapsed % PwTime.Ticks(1) ~= 0 then return false end
                        local t = start + elapsed / PwTime.Ticks(1)
                        local function steps(first, final)
                            return math.max(0, math.min(t, final) - first + 1)
                        end
                        local east, south, run, north, hp, attacking
                        if row == 51 then
                            local diagonal = 4 * steps(1731, 1737)
                            east = 7 * (steps(1725, 1730) + steps(1738, 1753)) + diagonal
                            south = 7 * steps(1633, 1633) + diagonal
                            north = 3 * steps(1758, 1758)
                            run = 5 * steps(1711, 1757) + north
                            hp = t < 1639 and 100 or t < 1669 and 75 or t < 1699 and 50 or 25
                            attacking = (t >= 1634 and t < 1724) or t >= 1754
                        else
                            south = 4 * (steps(1656, 1657) + steps(1724, 1730))
                            east = south + 7 * (steps(1719, 1723) + steps(1731, 1734))
                            north = 3 * (steps(1726, 1737) + steps(1744, 1747))
                            run = 5 * (steps(1711, 1725) + steps(1738, 1743)) + north
                            hp = t < 1663 and 100 or t < 1693 and 75 or t < 1740 and 50 or 25
                            attacking = (t >= 1658 and t < 1718) or t >= 1735
                        end
                        if runner.IsDead then
                            mismatch = mismatch or (t .. " runner dead")
                        elseif PwTest.IsReloading(source) ~= attacking or runner.Health ~= hp
                            or source.CenterPosition ~= origin + WVec.New(east * 32, south * 32, 0)
                            or runner.CenterPosition ~= center + WVec.New(run * 32, -north * 32, 0) then
                            mismatch = mismatch or (t .. " source " .. tostring(source.CenterPosition - origin)
                                .. " target " .. tostring(runner.CenterPosition - center) .. " HP " .. runner.Health
                                .. " reloading " .. tostring(PwTest.IsReloading(source)))
                        end
                        samples = samples + 1
                        return t == last
                    end
                    Sample()
                    WaitFor(label .. " reaches tick " .. last, last - start + 2, Sample, function()
                        Check(not mismatch and samples == last - start + 1, label .. " positions, HP and attack cycle (first mismatch "
                            .. tostring(mismatch) .. ", samples " .. samples .. ")")
                    end)
                    if row == 51 then
                        Later(1759 - start, function()
                            Check(runner.IsDead, label .. " kills the worker on tick 1759")
                        end)
                    end
                end)
            end
            PowerChase(51, 26, 1632, 1758, 351, -65)
            PowerChase(54, 34, 1655, 1747, 225, -83)

            -- Reissuing the order must neither skip nor restart the first walk frame.
            local worker = Actor.Create(builder, true, { Owner = melee, Location = At(79, 82) })
            local victim = Actor.Create(builder, true, { Owner = foe, Location = At(80, 82) })
            worker.Stance, victim.Stance = "HoldFire", "HoldFire"
            Later(1, function()
                local start, hits = DateTime.GameTime, 0
                Trigger.OnDamaged(victim, function(_, attacker)
                    if hits >= 2 then return end
                    local expected = PwTime.Ticks(1 + 8 + hits * 29) - 1
                    hits = hits + 1
                    Check(attacker == worker and DateTime.GameTime - start == expected,
                        "repeated worker orders keep hit " .. hits .. " at world tick " .. expected)
                end)
                local function RepeatAttack()
                    PwTest.OrderOn(worker, "Attack", victim)
                    if DateTime.GameTime - start < PwTime.Ticks(32) then Trigger.AfterDelay(1, RepeatAttack) end
                end
                PwTest.OrderOn(worker, "Attack", victim)
                RepeatAttack()
                WaitFor("the worker hits twice despite repeated orders", 40, function() return hits == 2 end)
            end)

            -- An order after an intervening wait needs its own first step.
            local queued = Actor.Create(builder, true, { Owner = melee, Location = At(74, 76) })
            local returning = Actor.Create(builder, true, { Owner = foe, Location = At(75, 76) })
            queued.Stance, returning.Stance = "HoldFire", "HoldFire"
            Later(2, function()
                local resumed, elapsed
                Trigger.OnDamaged(returning, function(_, attacker)
                    if resumed and not elapsed and attacker == queued then elapsed = DateTime.GameTime - resumed end
                end)
                queued.Attack(returning)
                Later(1, function()
                    queued.Wait(PwTime.Ticks(45))
                    queued.CallFunc(function() resumed = DateTime.GameTime end)
                    queued.Attack(returning)
                    PwCampaign.SetHidden(returning, true)
                end)
                Later(35, function() PwCampaign.SetHidden(returning, false) end)
                WaitFor("the queued worker hits the returned target", 65, function() return elapsed ~= nil end, function(ok)
                    if ok then
                        Check(elapsed == PwTime.Ticks(8),
                            "the queued worker takes a full step before preparation (hit after " .. elapsed .. " world ticks)")
                    end
                end)
            end)

            -- Target minus source in pixels. Double Powerman's bounds, then subtract
            -- Buildman's opposite edges: [-20 - 13, 32 + 7] on X and [-24 - 14, 24 + 2] on Y.
            local function CheckContact(origin, position, label)
                local dx = (position.X - origin.X) / 32
                local dy = (position.Y - origin.Y) / 32
                Check(dx >= -33 and dx <= 39 and dy >= -38 and dy <= 26 and dx * dx + dy * dy <= 48 * 48,
                    label .. " within contact (gap " .. dx .. "," .. dy .. " px)")
            end

            -- The attacker sees the target's position from the previous world tick.
            local function Pursue(x, delay, prepared, route)
                local source = Actor.Create(power, true, { Owner = melee, Location = At(x, 49) })
                local target = Actor.Create(builder, true, { Owner = foe, Location = At(x, 50) })
                source.Stance = "HoldFire"
                target.Stance = "HoldFire"
                local label = "Powerman in column " .. x .. " chasing Buildman from tick " .. delay
                local hits, starts, reloading = 0, 0, false
                local previous = target.CenterPosition
                local stopAt = route and previous.Y + (route == "step" and 5 or 15) * 32
                local function Sample()
                    if hits >= 2 or source.IsDead or target.IsDead then return end
                    local active = PwTest.IsReloading(source)
                    if active and not reloading then
                        starts = starts + 1
                        CheckContact(source.CenterPosition, previous, label .. " starts swing " .. starts)
                        if starts == 2 and (route == "detour" or route == "reopen") then
                            Check(source.Location == At(x, 51), label .. " reaches the only free approach from the south")
                        end
                    end
                    if stopAt and target.CenterPosition.Y >= stopAt then
                        target.Stop()
                        stopAt = nil
                    end
                    previous = target.CenterPosition
                    reloading = active
                    Trigger.AfterDelay(1, Sample)
                end
                Trigger.OnDamaged(target, function(_, attacker)
                    if attacker ~= source then return end
                    hits = hits + 1
                    if hits == 1 then
                        local gap = (target.CenterPosition.Y - source.CenterPosition.Y) / 32
                        Check((gap > 26) == prepared, label .. (prepared and " lands the prepared hit beyond contact" or " closes before hitting"))
                    end
                end)
                local indirect = route == "auto" or route == "attackMove"
                if indirect then
                    if route == "attackMove" then
                        Later(18, function()
                            source.Stance = "AttackAnything"
                            PwTest.AttackMove(source, At(x, 52))
                        end)
                        -- A cancelled stride can resume at the slower cell-move
                        -- speed. Wait for both steps to finish before reissuing.
                        Later(56, function()
                            Check(source.Location == At(x, 47) and source.IsIdle, label .. " accepts a move away during attack-move")
                            source.Stance = "AttackAnything"
                            PwTest.AttackMove(source, At(x, 52))
                        end)
                    end
                    Later(35, function()
                        PwTest.MoveOrder(source, At(x, 47))
                        source.Stance = route == "auto" and "AttackAnything" or "HoldFire"
                    end)
                    Later(route == "attackMove" and 80 or 62, function()
                        Check(source.Location == At(x, 49) and target.CenterPosition.Y == Map.CenterOfCell(At(x, 50)).Y + 15 * 32,
                            label .. " returns to the blocked approach on its own")
                        Check(starts == 0 and hits == 0, label .. " cannot start an automatic attack through the blockers")
                    end)
                else
                    Later(1, function() PwTest.OrderOn(source, "Attack", target) end)
                end
                Later(delay, function() PwTest.MoveOrder(target, At(x, 51)) end)
                Sample()
                if route == "reopen" or route == "blocked" then
                    Later(12, function() source.Stance = "AttackAnything" end)
                end
                if indirect then
                    WaitFor(label .. " attacks after the southwest exit opens", 144, function()
                        return hits == 1 and starts == 1 and source.Location.Y == 51
                    end)
                    return
                elseif route == "blocked" then
                    Later(45, function()
                        Check(starts == 1 and hits == 1, label .. " cannot reacquire through the blockers")
                        source.Stance = "HoldFire"
                        PwTest.OrderOn(source, "Attack", target)
                    end)
                    Later(80, function()
                        Check(starts == 1 and hits == 1, label .. " cannot strike through the blockers on a fresh order")
                        PwTest.MoveOrder(source, At(x, 47))
                    end)
                    WaitFor(label .. " accepts a move away from a blocked target", 110, function() return source.Location == At(x, 47) end)
                    return
                end
                WaitFor(label .. " prepares and lands two hits", 125, function() return hits >= 2 and starts == 2 end)
            end
            Pursue(60, 1, false)
            Pursue(66, 3, true)
            Pursue(78, 3, true, "step")

            -- Stop the worker three steps into its move. Neutral blockers keep
            -- their positions instead of yielding to an allied path request.
            local function Block(x, y)
                local actor = Actor.Create(power, true, { Owner = Player.GetPlayer("Neutral"), Location = At(x, y) })
                actor.Stance = "HoldFire"
                return actor
            end
            local function Corner(x, route)
                local rear = Block(x, 51)
                Pursue(x, 3, route ~= "auto" and route ~= "attackMove", route)
                if route == "side" then return end
                if route == "detour" then Later(7, function() rear.Destroy() end) end
                if route == "reopen" then Later(48, function() rear.Destroy() end) end
                Later(8, function()
                    for y = 49, 51 do
                        local west = Block(x - 1, y)
                        if (route == "auto" or route == "attackMove") and y == 51 then
                            Later(route == "attackMove" and 73 or 55, function() west.Destroy() end)
                        end
                        Block(x + 1, y)
                    end
                end)
            end
            Corner(36, "reopen")
            Corner(42, "side")
            Corner(48, "detour")
            Corner(54, "blocked")
            Corner(72, "auto")
            Corner(84, "attackMove")

            -- The closer worker is six pixels outside contact. The other is
            -- farther from the attacker's center but within both CHR bounds.
            local function Stationary(x, stance)
                local source = Actor.Create(power, true, { Owner = melee, Location = At(x, 35) })
                local near = Actor.Create(builder, true, { Owner = foe, Location = At(x, 36) })
                local far = Actor.Create(builder, true, { Owner = foe, Location = At(x + 1, 34) })
                source.Stance, near.Stance, far.Stance = "HoldFire", "HoldFire", "HoldFire"
                Later(1, function()
                    local origin = source.CenterPosition
                    if stance == "PwHold" then
                        PwTest.OrderOn(source, stance, source)
                    else
                        source.Stance = stance
                    end
                    if stance == "ReturnFire" then PwTest.Damage(source, 5, near) end
                    Later(22, function()
                        Check(source.CenterPosition == origin and near.Health == near.MaxHealth,
                            stance .. " keeps position and cannot hit the closer worker outside contact")
                        if stance == "ReturnFire" then
                            Check(far.Health == far.MaxHealth, "ReturnFire ignores a reachable bystander")
                            -- Both attack on this tick. The unreachable aggressor must not claim the response.
                            PwTest.Damage(source, 5, near)
                            PwTest.Damage(source, 5, far)
                            Later(22, function()
                                Check(source.CenterPosition == origin and near.Health == near.MaxHealth and far.Health == far.MaxHealth - 25,
                                    "ReturnFire strikes only the reachable attacker when both hit in the same tick")
                            end)
                        else
                            Check(far.Health == far.MaxHealth - 25, stance .. " selects the reachable worker")
                        end
                    end)
                end)
            end
            Stationary(64, "Defend")
            Stationary(72, "PwHold")
            Stationary(80, "ReturnFire")

            -- The side cell is one pixel too far from the worker. The shield
            -- bearer must finish the detour even if it crosses contact en route.
            local function ShieldAttack(x, y, force)
                local source = Actor.Create("primitive-powerman-shield-of-peace", true, { Owner = melee, Location = At(x, y) })
                local target = Actor.Create(builder, true, { Owner = foe, Location = At(x, y + 1) })
                source.Stance, target.Stance = "HoldFire", "HoldFire"
                Later(1, function()
                    if force then
                        PwTest.AttackAt(source, target, target.CenterPosition)
                    else
                        PwTest.OrderOn(source, "Attack", target)
                    end
                    WaitFor("shield bearer completes the approach in column " .. x, 80, function()
                        return target.Health < target.MaxHealth
                    end, function(ok)
                        if ok then
                            Check(source.Location == At(x, y + 2) and target.Health == target.MaxHealth - 25,
                                "shield bearer hits from the far side in column " .. x)
                        end
                    end)
                end)
            end
            ShieldAttack(12, 23, false)
            ShieldAttack(44, 35, true)

            -- The western cell is inside the attack rectangle, but its center
            -- is (47, 13) pixels from the Eggthrower, beyond a 48 px weapon.
            local shield = Actor.Create("primitive-powerman-shield-of-peace", true, { Owner = melee, Location = At(44, 23) })
            shield.Stance = "HoldFire"
            Block(45, 24)
            Later(1, function()
                local position = Map.CenterOfCell(At(44, 24)) + WVec.New(15 * 32, 13 * 32, 0)
                Check(OffsetEgg.Stance == "HoldFire" and OffsetEgg.CenterPosition == position,
                    "the Eggthrower keeps its map offset")
                PwTest.OrderOn(shield, "Attack", OffsetEgg)
                WaitFor("the shield bearer reaches the offset Eggthrower", 80, function()
                    return OffsetEgg.Health < OffsetEgg.MaxHealth
                end, function(ok)
                    if ok then
                        Check(shield.Location == At(44, 25) and OffsetEgg.Health == OffsetEgg.MaxHealth - 25,
                            "the shield bearer lands one hit from the far side")
                    end
                end)
            end)

            local function FixedAttack(x, contact, retreat)
                local source = Actor.Create(power, true, { Owner = melee, Location = At(x, 28) })
                local target = Actor.Create(builder, true, { Owner = foe, Location = At(x, contact and 27 or 29) })
                source.Stance, target.Stance = "HoldFire", "HoldFire"
                local label = "Lua Attack without movement in column " .. x
                Later(1, function()
                    local origin, started, moved = source.CenterPosition, false, false
                    Check(not PwTest.IsReloading(source), label .. " starts with a ready weapon")
                    source.Attack(target, false)
                    local function Sample(t)
                        moved = moved or source.CenterPosition ~= origin
                        if not started and PwTest.IsReloading(source) then
                            started = true
                            if retreat then PwTest.MoveOrder(target, At(x, 24)) end
                        end
                        if t < 45 then
                            Trigger.AfterDelay(1, function() Sample(t + 1) end)
                            return
                        end
                        Check(not moved and started == contact, label .. " stays put and swings only in contact")
                        Check(target.Health == target.MaxHealth - (contact and 25 or 0), label .. " resolves only a prepared hit")
                        if retreat then Check(target.Location.Y < 27, label .. " lets the worker leave contact") end
                        PwTest.MoveOrder(source, At(x + 2, 28))
                        Later(44, function() Check(source.Location == At(x + 2, 28), label .. " yields to Move") end)
                    end
                    Sample(0)
                end)
            end
            FixedAttack(64, false, false)
            FixedAttack(72, true, false)
            FixedAttack(80, true, true)

            -- Switching to a new member of the group must recheck its own rectangle.
            local function Retarget(x, attackMove)
                local source = Actor.Create(power, true, { Owner = melee, Location = At(x, 35) })
                local first = Actor.Create(builder, true, { Owner = foe, Location = At(x, 34) })
                source.Stance, first.Stance = "HoldFire", "HoldFire"
                Later(1, function()
                    source.Stance = "AttackAnything"
                    if attackMove then PwTest.AttackMove(source, At(x, 38)) end
                end)
                Later(16, function()
                    Check(first.Health == first.MaxHealth - 25, "the first worker takes a hit before the switch in column " .. x)
                    local nextWorker = Actor.Create(builder, true, { Owner = foe, Location = At(x, 36) })
                    nextWorker.Stance = "HoldFire"
                    first.Destroy()
                    -- Back-to-back swings keep IsReloading true. Look up the start
                    -- of the five-tick wind-up from the first hit on the new target.
                    local positions = { }
                    WaitFor("the next worker takes a hit in column " .. x, 60, function()
                        positions[DateTime.GameTime] = source.CenterPosition
                        return nextWorker.Health == nextWorker.MaxHealth - 25
                    end, function(ok)
                        if not ok then return end
                        local start = positions[DateTime.GameTime - PwTime.Ticks(5) + 1]
                        CheckContact(start, nextWorker.CenterPosition, "the new swing in column " .. x .. " starts")
                    end)
                end)
            end
            Retarget(20, false)
            Retarget(32, true)

            -- A blocked order can temporarily redirect the attacker to a nearby worker.
            local function Intercept(x, attackMove)
                local source = Actor.Create(power, true, { Owner = melee, Location = At(x, 23) })
                local target = Actor.Create(builder, true, { Owner = foe, Location = At(x + 3, 24) })
                source.Stance, target.Stance = "HoldFire", "HoldFire"
                local ring = { }
                for i = x + 2, x + 4 do
                    for j = 23, 25 do
                        if i ~= x + 3 or j ~= 24 then ring[#ring + 1] = Block(i, j) end
                    end
                end
                Later(1, function()
                    if attackMove then
                        source.Stance = "AttackAnything"
                        PwTest.AttackMove(source, target.Location)
                    else
                        source.Attack(target)
                    end
                end)
                Later(5, function()
                    local worker = Actor.Create(builder, true, { Owner = foe, Location = At(x, 24) })
                    worker.Stance = "HoldFire"
                    local label = " in column " .. x
                    WaitFor("the interceptor draws a swing" .. label, 90, function()
                        return PwTest.IsReloading(source)
                    end, function(ok)
                        if ok then CheckContact(source.CenterPosition, worker.CenterPosition, "the temporary swing" .. label .. " starts") end
                    end)
                    WaitFor("the interceptor takes damage" .. label, 105, function()
                        return worker.Health < worker.MaxHealth
                    end, function()
                        worker.Destroy()
                        for _, unit in ipairs(ring) do unit.Destroy() end
                    end)
                    WaitFor("the original target takes damage after the ring opens" .. label, 180, function()
                        return target.Health < target.MaxHealth
                    end)
                end)
            end
            Intercept(20, false)
            Intercept(32, true)

            -- A scan without pursuit must let the attack-move and queued move finish.
            local passing = Actor.Create(power, true, { Owner = melee, Location = At(52, 35) })
            local missed = Actor.Create(builder, true, { Owner = foe, Location = At(52, 36) })
            local reached = false
            passing.Stance, missed.Stance = "HoldFire", "HoldFire"
            Later(1, function()
                PwTest.AttackMove(passing, At(52, 32))
                passing.CallFunc(function() reached = passing.Location == At(52, 32) end)
                passing.Move(At(52, 30))
            end)
            Later(45, function()
                Check(missed.Health == missed.MaxHealth and not PwTest.IsReloading(passing),
                    "attack-move without pursuit skips the worker beyond contact")
                Check(reached and passing.Location == At(52, 30) and passing.IsIdle, "attack-move and the queued move finish in order")
            end)

            -- A native Move advances every world tick. Restarting the stride on each
            -- position change would let the slower Buildman finish the whole route.
            local chaser = Actor.Create(power, true, { Owner = melee, Location = At(15, 9) })
            local walker = Actor.Create(builder, true, { Owner = foe, Location = At(15, 10) })
            chaser.Stance = "HoldFire"
            walker.Stance = "HoldFire"
            local startY, travel = walker.CenterPosition.Y, nil
            Trigger.OnDamaged(walker, function(_, attacker)
                if attacker == chaser and not travel then travel = (walker.CenterPosition.Y - startY) / 32 end
            end)
            Later(1, function()
                PwTest.OrderOn(chaser, "Attack", walker)
                walker.Move(At(15, 15))
            end)
            WaitFor("Powerman catches a continuously moving Buildman", 80, function() return travel ~= nil end, function(ok)
                if ok then Check(travel > 32 and travel < 160, "first hit during the five-cell walk (travel " .. travel .. " px)") end
            end)

            -- A fixed shot takes aim after the wind-up. The Powerman moves one
            -- cell before release and takes the same 94 as a stationary target.
            local bow = Actor.Create("primitive-bowmachine", true, { Owner = me, Location = At(5, 72) })
            local runner = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(11, 72) })
            bow.Stance = "HoldFire"
            runner.Stance = "HoldFire"
            Later(1, function()
                PwTest.OrderOn(bow, "Attack", runner)
                Later(1, function() runner.Move(At(12, 72)) end)
                Later(16, function()
                    Check(runner.Location == At(12, 72) and runner.MaxHealth - runner.Health == 94,
                        "BowMachine aims at the target's position after the wind-up")
                end)
            end)

            -- Kelpa fires at two cells. Shift the target after launch and before
            -- impact. At 32 pixels the splash deals 37 - floor(37 * 32 / 48).
            local kelpa = Actor.Create("demon-kelpa", true, { Owner = me, Location = At(24, 72) })
            local dodger = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(26, 72) })
            kelpa.Stance = "HoldFire"
            dodger.Stance = "HoldFire"
            Later(1, function()
                PwTest.OrderOn(kelpa, "Attack", dodger)
                Later(9, function()
                    Check(dodger.Health == dodger.MaxHealth, "Kelpa's fire takes time to reach its target")
                    dodger.Teleport(At(27, 72))
                end)
                Later(16, function()
                    Check(dodger.Location == At(27, 72) and dodger.MaxHealth - dodger.Health == 13,
                        "Kelpa's fire splashes around the launch-time target position")
                end)
            end)

            local knight = Actor.Create("primitive-knight-spear-of-justice", true, { Owner = me, Location = At(76, 76) })
            local flyer = Actor.Create("wild-pteranodon", true, { Owner = enemy, Location = At(79, 76) })
            Later(1, function() knight.Attack(flyer) end)
            Later(100, function()
                Check(not flyer.IsDead and flyer.Health == flyer.MaxHealth, "Spear of Justice cannot hit air")
            end)
        end)
        Check(PwTest.Rule("tyrano-twinvelocis", "Health", "HP") == 350, "TwinVelocis starts with 350 HP")
        Check(PwTest.Weapon("TwinVelocisHit", "Damage") == 55, "TwinVelocis deals 55 base damage")
        Check(PwTest.Rule("tyrano-mutant", "Health", "HP") == 550, "Mutant starts with 550 HP")
        Later(5, MissileModes)
        Later(5, MeleeBlocked)
        Later(5, GroupAttack)
        Later(5, GroupEngage)
        Later(5, GroupFocus)
        Later(5, AttackMove)
        Later(5, MeleeAround)
        Later(5, Patrolling)
        Later(5, Voices)
        Later(5, RangedStandOff)
        Later(5, ControlGroups)
        Later(5, Holding)
        Exposure()
        Later(200, Repairing)
        FinishWhenDone("COMBAT", 2500)
    end

    -- The command panel's Attack: the unit walks to the place and attacks the enemies it meets, buildings included.
    AttackMove = function()
        local foe = Player.GetPlayer("CombatFoe")
        local house = Actor.Create("primitive-house", true, { Owner = foe, Location = At(14, 42) })
        local soldier = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(4, 44) })
        soldier.AttackMove(At(30, 44))
        WaitFor("an attack-moving Soldier attacks the enemy House on its way", 600, function()
            return house.IsDead or house.Health < house.MaxHealth
        end)
    end

    -- Groups hold only the local player's units (the map's playable Multi0).
    -- Groups, Hold's key and the panel answer only for the local player's units (the map's playable Multi0).
    Holding = function()
        local player = Player.GetPlayer("Multi0")
        local holder = Actor.Create("primitive-powerman", true, { Owner = player, Location = At(20, 32) })
        Later(1, function()
            if PlayerUI("unit command slots") then
                PwTest.Select(holder)
                local slots = PwTest.CommandSlots()
                local message = UserInterface.GetFluentMessage
                local orders = message("label-attack") .. " (A)," .. message("label-hunt-off") .. " (Z),"
                    .. message("label-patrol") .. " (P)," .. message("label-hold") .. " (H)," .. message("label-guard") .. " (G),-|"
                Check(string.find(slots, orders, 1, true) == 1,
                    "the Orders group keeps its places (" .. slots .. ")")
            end
            holder.Move(At(34, 32))
        end)
        -- Under way, H: it stops where it is (the order arrives a frame later) and stays.
        local stopped
        -- Other sections select their own units meanwhile: select it again first.
        Later(20, function()
            -- Playback and save catch-up already receive Hold from the recorded order stream.
            if PlayerUI("Hold hotkey") then
                PwTest.Select(holder)
                Check(PwTest.PressHotkey("Hold"), "H is handled")
            end
            Later(3, function()
                Check(PwTest.Holding(holder), "H puts the selected Powerman on hold")
                stopped = holder.Location
                Check(stopped.X < At(34, 32).X, "it stops short of where it was going (" .. tostring(stopped) .. ")")
            end)
        end)
        Later(120, function()
            Check(holder.Location == stopped, "the holding Powerman stays where it stopped (" .. tostring(holder.Location) .. ")")
            PwTest.MoveOrder(holder, At(20, 34))
            Later(2, function() Check(not PwTest.Holding(holder), "the next order ends the hold") end)
        end)
        local sanctuary = Actor.Create("primitive-sanctuary", true, { Owner = player, Location = At(30, 37) })
        Later(2, function()
            if not PlayerUI("building command slots") then return end
            PwTest.Select(sanctuary)
            local slots = PwTest.CommandSlots()
            Check(string.find(slots, "^%-,%-,%-,%-,%-,%-|.+") ~= nil, "a building alone has no Orders, only what it trains (" .. slots .. ")")
            -- Upstream's training-menu-left layout (its ActionsOffset checks) is not taken: our panel keeps its grid.
        end)
    end

    ControlGroups = function()
        local player = Player.GetPlayer("Multi0")
        local one = Actor.Create("primitive-powerman", true, { Owner = player, Location = At(36, 22) })
        local two = Actor.Create("primitive-powerman", true, { Owner = player, Location = At(38, 22) })
        local three = Actor.Create("primitive-powerman", true, { Owner = player, Location = At(40, 22) })
        Later(1, function()
            if not PlayerUI("control groups (4 checks)") then return end
            PwTest.Select(one)
            Check(PwTest.PressHotkey("ControlGroupCreate01"), "Ctrl+1 is handled")
            PwTest.SelectAll({ two, three })
            Check(PwTest.PressHotkey("ControlGroupCreate02"), "Ctrl+2 is handled")
            PwTest.Select(three)
            PwTest.PressHotkey("ControlGroupSelect01")
            Check(PwTest.SelectedExactly({ one }), "1 selects the first group")
            PwTest.PressHotkey("ControlGroupSelect02")
            Check(PwTest.SelectedExactly({ two, three }), "2 selects the second group")
        end)
    end

    RangedStandOff = function()
        local foe = Player.GetPlayer("CombatFoe")
        local house = Actor.Create("primitive-house", true, { Owner = foe, Location = At(46, 16) })
        local soldier = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(34, 17) })
        Later(1, function() soldier.Attack(house) end)
        local distance
        Trigger.OnDamaged(house, function()
            if not distance then
                local v = soldier.CenterPosition - house.CenterPosition
                distance = math.floor(math.sqrt(v.X * v.X + v.Y * v.Y))
            end
        end)
        WaitFor("a Soldier sent at a House 12 cells away hits it", 400, function() return distance ~= nil end, function(ok)
            if ok then Check(distance > 3 * 1024, "the Soldier shoots the House from more than 3 cells away (" .. distance .. ")") end
        end)
    end

    MeleeAround = function()
        Check(PwTest.Weapon("PowerManHit", "Range") == 1536 and PwTest.Weapon("BuildManHit", "Range") == 1536,
            "Powerman and Buildman inherit the 1c512 melee range")
        Check(PwTest.Weapon("SoldierArrow", "Range") == 8192, "the Soldier keeps its 8-cell arrow range")
        local foe = Player.GetPlayer("CombatFoe")
        local giant = Actor.Create("primitive-giant", true, { Owner = foe, Location = At(10, 36) })
        local attackers, hitBy, count = { }, { }, 0
        for dx = -1, 1 do
            for dy = -1, 1 do
                if dx ~= 0 or dy ~= 0 then
                    attackers[#attackers + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(10 + dx, 36 + dy) })
                end
            end
        end
        Trigger.OnDamaged(giant, function(_, attacker)
            if Contains(attackers, attacker) and not Contains(hitBy, attacker) then
                local d = attacker.Location - giant.Location
                Check(math.abs(d.X) <= 1 and math.abs(d.Y) <= 1, "Powerman first hits from an adjacent cell at " .. tostring(attacker.Location))
                count = count + 1
                hitBy[count] = attacker
            end
        end)

        local far = Actor.Create("primitive-buildman", true, { Owner = foe, Location = At(20, 36) })
        local holder = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(22, 36) })
        Later(1, function()
            giant.Stance = "HoldFire"
            far.Stance = "HoldFire"
            holder.Stance = "Defend"
            for _, a in ipairs(attackers) do a.Attack(giant) end
        end)
        -- The 1c512 reach covers all eight cells around the target, the diagonal ones too.
        Later(31, function()
            for _, a in ipairs(attackers) do
                Check(Contains(hitBy, a), "Powerman hits the Giant from " .. tostring(a.Location))
            end
        end)
        WaitFor("eight Powermen around an enemy all hit it, the diagonal ones too", 120, function() return count == 8 end)
        Later(150, function()
            Check(far.Health == far.MaxHealth, "a Powerman doesn't reach an enemy 2 cells away")
        end)

        -- The House occupies (30,50) and (31,50). Attack its opposite ends from a side and a corner.
        local house = Actor.Create("primitive-house", true, { Owner = foe, Location = At(30, 50) })
        local side = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(29, 50) })
        local corner = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(32, 49) })
        local sideHit, cornerHit
        Trigger.OnDamaged(house, function(_, a)
            if a == side then sideHit = sideHit or a.Location end
            if a == corner then cornerHit = cornerHit or a.Location end
        end)
        Later(1, function()
            side.Attack(house)
            corner.Attack(house)
        end)
        WaitFor("both Buildmen hit the House", 120, function() return sideHit ~= nil and cornerHit ~= nil end, function(ok)
            if not ok then return end
            Check(sideHit == At(29, 50), "a Buildman can hit beside the House footprint without moving")
            Check(cornerHit == At(32, 49), "a Buildman hits the House from the diagonal without moving")
        end)
    end

    -- No main building for the delay: the enemy sees the army as markers (Mod change).
    Exposure = function()
        local foe = Player.GetPlayer("CombatFoe")
        Later(50, function()
            Check(not PwTest.Exposed(me) and PwTest.ExposureTicksLeft(me) > 0, "a player without an HQ is not exposed before the delay")
        end)
        Later(110, function()
            Check(PwTest.Exposed(me) and PwTest.ExposureTicksLeft(me) == 0, "a player without an HQ is exposed after the delay")
            local mudman = Actor.Create("demon-mudman", true, { Owner = me, Location = At(46, 42) })
            local soldier = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(48, 42) })
            Later(2, function()
                Check(not PwTest.CanSee(foe, mudman) and PwTest.Marked(foe, mudman), "the enemy sees an exposed player's invisible unit as a marker")
                Check(not PwTest.Marked(foe, soldier), "no marker on a unit the enemy already sees")
                Check(not PwTest.Marked(me, mudman), "no marker for its owner")
                Actor.Create("primitive-sanctuary", true, { Owner = me, Location = At(40, 46) })
                Later(2, function()
                    Check(not PwTest.Exposed(me) and not PwTest.Marked(foe, mudman), "a main building hides the player again")
                end)
            end)
        end)
    end

    -- The command panel's Patrol: back and forth between where the unit stood and the place, attack-moving.
    Patrolling = function()
        local foe = Player.GetPlayer("CombatFoe")
        local start, far = At(4, 50), At(24, 50)
        local enemy = Actor.Create("primitive-powerman", true, { Owner = foe, Location = At(14, 52) })
        local soldier = Actor.Create("primitive-soldier", true, { Owner = me, Location = start })
        enemy.Stance = "HoldFire"
        PwTest.Patrol(soldier, far)
        WaitFor("a patrolling Soldier attacks an enemy beside its way", 600, function()
            return enemy.IsDead or enemy.Health < enemy.MaxHealth
        end)
        WaitFor("it reaches the far end", 1200, function() return (soldier.Location - far).Length <= 2 end, function(ok)
            if not ok then return end
            WaitFor("it comes back to where it started", 600, function() return (soldier.Location - start).Length <= 2 end, function(back)
                if back then
                    WaitFor("and sets out again", 600, function() return (soldier.Location - start).Length > 4 end)
                end
            end)
        end)
    end

    -- A melee unit whose target has others on every cell in reach fights another enemy near it (PwMeleeAttack), and goes
    -- back to its target once there is a cell free.
    MeleeBlocked = function()
        local foe = Player.GetPlayer("CombatFoe")
        local target = Actor.Create("primitive-powerman-shield-of-peace", true, { Owner = foe, Location = At(40, 30) })
        local other = Actor.Create("primitive-powerman-shield-of-peace", true, { Owner = foe, Location = At(49, 26) })
        local attacker = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(45, 30) })
        local blockers = { }
        -- Surround the target, then free a side cell for the attacker.
        for dx = -1, 1 do
            for dy = -1, 1 do
                if dx ~= 0 or dy ~= 0 then
                    blockers[#blockers + 1] = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(40 + dx, 30 + dy) })
                end
            end
        end

        Later(2, function()
            target.Stance = "HoldFire"
            other.Stance = "HoldFire"
            for _, blocker in ipairs(blockers) do blocker.Stance = "HoldFire" end
            attacker.Attack(target)
        end)

        -- A substitute in weapon range needs no direct-order contact step.
        local function Stationary(kind, owner, x, y)
            local unit = Actor.Create(kind, true, { Owner = owner, Location = At(x, y) })
            unit.Stance = "HoldFire"
            return unit
        end
        local worker = Stationary("primitive-buildman", me, 68, 51)
        local nearby = Stationary("primitive-powerman", foe, 68, 50)
        local blocked = Stationary("primitive-powerman", foe, 73, 51)
        local neutral = Player.GetPlayer("Neutral")
        for x = 72, 74 do
            for y = 50, 52 do
                if x ~= 73 or y ~= 51 then Stationary("primitive-powerman", neutral, x, y) end
            end
        end
        Later(2, function()
            local start, moved, hit = worker.CenterPosition, false, false
            Trigger.OnDamaged(nearby, function(_, source)
                if hit then return end
                hit = true
                Check(source == worker and not moved and worker.CenterPosition == start,
                    "the blocked worker hits the nearby enemy without moving")
            end)
            WaitFor("the substitute takes a first hit", 100, function()
                if not hit then moved = moved or worker.CenterPosition ~= start end
                return hit
            end)
            PwTest.OrderOn(worker, "Attack", blocked)
        end)
        WaitFor("a blocked melee unit fights another enemy", 400, function() return other.Health < other.MaxHealth end, function(ok)
            if not ok then return end
            Check(target.Health == target.MaxHealth, "the surrounded target was left alone meanwhile")
            other.Kill()
            blockers[2].Kill() -- West of the target (dx = -1, dy = 0).
            WaitFor("a blocked melee unit returns to its target", 400, function() return target.Health < target.MaxHealth end)
        end)
    end

    -- A group sent with Attack at one unit of an enemy group (MeleeAttack): 18 Powermen on the middle one of nine,
    -- which fight back. The ordered one dies long before the units at the back get there; they go on to the rest of
    -- the group instead of stopping where they are (some beyond automatic targeting's 6 cells, left standing).
    GroupAttack = function()
        local foe = Player.GetPlayer("CombatFoe")
        local enemies, attackers = { }, { }
        for _, y in ipairs({ 4, 6, 8 }) do
            for x = 44, 48, 2 do enemies[#enemies + 1] = Actor.Create("primitive-powerman", true, { Owner = foe, Location = At(x, y) }) end
        end
        for x = 20, 25 do
            for y = 5, 7 do attackers[#attackers + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(x, y) }) end
        end
        -- A unit idle for a moment between one fight and the next is fine (its automatic targeting looks every 6-16
        -- ticks); standing for longer is what goes wrong (without the fix, some stood for the whole fight).
        local ordered, stood
        local idle = { }
        Later(2, function()
            for _, a in ipairs(attackers) do PwTest.AttackMove(a, enemies[4].Location) end
            ordered = true
        end)
        local function Done()
            local alive = false
            for _, e in ipairs(enemies) do if not e.IsDead then alive = true end end
            if not alive then return true end
            for i, a in ipairs(attackers) do
                idle[i] = ordered and not a.IsDead and a.IsIdle and (idle[i] or 0) + 1 or 0
                if idle[i] > 60 and not stood then stood = i .. " at " .. a.Location.X .. "," .. a.Location.Y end
            end
            return false
        end
        WaitFor("a group sent at one of an enemy group kills them all", 900, Done, function()
            Check(stood == nil, "no unit of the group stands idle while the enemy group fights" .. (stood and " (" .. stood .. ")" or ""))
        end)
    end

    -- A group sent with Attack at one of an enemy group 12 cells away engages without queuing: six Powermen on one of six
    -- (holding fire). A melee unit reaches only the cells beside its target, so six on one enemy lined up and waited
    -- behind each other (the last hit about 150 ticks after the order, here). With the Attack command automatic
    -- targeting spreads them over the group (and at most three go for one enemy, MeleeAttack). The last first hit, in
    -- runs on 2026-11-28 with the real order (PwTest.AttackMove) and a scan of 6 cells: 113 ticks after it with the
    -- current rules (every run), 153 with the old blocked wait of 80, 113 without the cap.
    GroupEngage = function()
        local foe = Player.GetPlayer("CombatFoe")
        local enemies, attackers, hit = { }, { }, { }
        for i = 0, 5 do
            enemies[#enemies + 1] = Actor.Create("primitive-powerman", true, { Owner = foe, Location = At(34 + i % 2, 63 + math.floor(i / 2)) })
            attackers[#attackers + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(22, 62 + i) })
        end
        for _, e in ipairs(enemies) do
            Trigger.OnDamaged(e, function(_, attacker)
                for i, a in ipairs(attackers) do if a == attacker then hit[i] = true end end
            end)
        end
        Later(1, function()
            for _, e in ipairs(enemies) do e.Stance = "HoldFire" end
            for _, a in ipairs(attackers) do PwTest.AttackMove(a, enemies[1].Location) end
        end)
        WaitFor("all six of a group sent with Attack at one of an enemy group hit within 135 ticks", 135, function()
            for i = 1, #attackers do if not hit[i] then return false end end
            return true
        end)
    end

    -- A group right-clicked onto one unit of an enemy group stays on it: six Powermen on the middle one of five
    -- (holding fire, two cells apart, so the eight cells around it are free). The spreading over the group is for the
    -- Attack command and automatic targeting (MeleeAttack groupWise); none of its neighbours is hit before it dies. Then
    -- the unit's automatic targeting takes each on to a neighbour (the last hit 33 ticks after the death, 2026-11-28).
    GroupFocus = function()
        local foe = Player.GetPlayer("CombatFoe")
        local target = Actor.Create("primitive-powerman", true, { Owner = foe, Location = At(48, 77) })
        local others, attackers, stray, after = { }, { }, nil, { }
        for _, d in ipairs({ { -2, 0 }, { 2, 0 }, { 0, -2 }, { 0, 2 } }) do
            others[#others + 1] = Actor.Create("primitive-powerman", true, { Owner = foe, Location = At(48 + d[1], 77 + d[2]) })
        end
        for i = 0, 5 do attackers[#attackers + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(38, 74 + i) }) end
        for _, e in ipairs(others) do
            Trigger.OnDamaged(e, function(_, attacker)
                if not target.IsDead then stray = stray or (e.Location.X .. "," .. e.Location.Y) end
                for i, a in ipairs(attackers) do if a == attacker then after[i] = true end end
            end)
        end
        Later(1, function()
            target.Stance = "HoldFire"
            for _, e in ipairs(others) do e.Stance = "HoldFire" end
            for _, a in ipairs(attackers) do a.Attack(target) end
        end)
        WaitFor("a group right-clicked onto one of an enemy group kills it", 400, function() return target.IsDead end, function()
            Check(stray == nil, "no other enemy of the group is hit before the right-clicked one dies" .. (stray and " (one at " .. stray .. ")" or ""))
            WaitFor("each of the group hits another enemy within 50 ticks of the right-clicked one's death", 50, function()
                for i = 1, #attackers do if not after[i] then return false end end
                return true
            end)
        end)
    end

    -- The attacker attacks; the first change in the target's health must be exactly the expected damage.
    FirstHit = function(attackerType, targetType, damage, at, targetAt, owner, opponent)
        local attacker = Actor.Create(attackerType, true, { Owner = owner or me, Location = at })
        -- Takeoff moves a flyer forward by one flight step. Start it airborne so its speed
        -- cannot shift the hit rectangle in these stationary damage checks.
        local placement = { Owner = opponent or enemy, Location = targetAt }
        local altitude = PwTest.RuleOr(targetType, "Aircraft", "CruiseAltitude", 0)
        if altitude > 0 then
            placement.CenterPosition = Map.CenterOfCell(targetAt) + WVec.New(0, 0, altitude)
        end
        local target = Actor.Create(targetType, true, placement)
        local full = target.MaxHealth
        local label = attackerType .. " hits " .. targetType
        -- Created actors join the world at the end of the tick.
        Later(1, function()
            if altitude > 0 then
                Check(target.CenterPosition == placement.CenterPosition, label .. " with the flyer centered before the shot")
            end
            attacker.Attack(target)
        end)
        WaitFor(label, 400, function() return target.IsDead or target.Health < full end, function(ok)
            if ok and not target.IsDead then
                Check(full - target.Health == damage, label .. " for " .. damage .. " (did " .. (full - target.Health) .. ")")
            end
        end)
    end

    MissileModes = function()
        local tracker = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(4, 24) })
        local movingTarget = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(10, 24) })
        movingTarget.Stance = "HoldFire"
        local healthBeforeMove
        Later(1, function()
            tracker.Attack(movingTarget)
            Later(2, function()
                healthBeforeMove = movingTarget.Health
                movingTarget.Move(At(10, 27))
            end)
        end)
        WaitFor("the first mode-2 arrow hits after its target moves after launch", 32, function()
            return healthBeforeMove ~= nil and movingTarget.Health < healthBeforeMove
        end, function(ok)
            if ok then
                Check(healthBeforeMove - movingTarget.Health == Hit("SoldierArrow", 0, "primitive-powerman"),
                    "the first tracking arrow hits the moved target exactly once")
            end
        end)

        local wildShooter = Actor.Create("wild-dilophosaurus", true, { Owner = enemy, Location = At(4, 32) })
        local wildTarget = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(8, 32) })
        wildTarget.Stance = "HoldFire"
        Later(1, function() wildShooter.Attack(wildTarget) end)
        WaitFor("a wildlife missile damages its target", 300, function()
            return wildTarget.Health < wildTarget.MaxHealth
        end)

        local piercer = Actor.Create("primitive-knight", true, { Owner = me, Location = At(4, 28) })
        local aimedTarget = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(7, 28) })
        local fullRangeTarget = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(9, 28) })
        aimedTarget.Stance = "HoldFire"
        fullRangeTarget.Stance = "HoldFire"
        Later(1, function() piercer.Attack(aimedTarget) end)
        WaitFor("a mode-4 sword continues to full range after hitting its target", 300, function()
            return aimedTarget.Health < aimedTarget.MaxHealth and fullRangeTarget.Health < fullRangeTarget.MaxHealth
        end, function(ok)
            if not ok then return end
            piercer.Stop()
            local sword = Hit("ShootSword", 0, "primitive-giant")
            Check(aimedTarget.MaxHealth - aimedTarget.Health == sword, "a mode-4 sword hits its aimed target once")
            Check(fullRangeTarget.MaxHealth - fullRangeTarget.Health == sword,
                "a mode-4 sword hits an actor beyond its aimed target once")
        end)

        -- A tracking arrow without splash hurts only its target, not one standing in the same cell (the original hands
        -- the damage straight to the target).
        local archer = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(12, 16) })
        local marked = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(18, 16) })
        local bystander = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(18, 16) })
        marked.Stance = "HoldFire"
        bystander.Stance = "HoldFire"
        Later(1, function() archer.Attack(marked) end)
        WaitFor("a mode-2 arrow hits its target", 300, function() return marked.Health < marked.MaxHealth end, function(ok)
            if not ok then return end
            archer.Stop()
            Check(bystander.Health == bystander.MaxHealth, "a mode-2 arrow without splash spares the unit beside its target")
        end)

        -- A piercing sword passes through the thrower's allies (Pw.exe FUN_0047afc0 skips them).
        local thrower = Actor.Create("primitive-knight", true, { Owner = me, Location = At(10, 8) })
        local friend = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(12, 8) })
        local foe = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(14, 8) })
        friend.Stance = "HoldFire"
        foe.Stance = "HoldFire"
        Later(1, function() thrower.Attack(foe) end)
        WaitFor("a mode-4 sword thrown past an ally hits the enemy", 300, function() return foe.Health < foe.MaxHealth end,
            function(ok)
                if not ok then return end
                thrower.Stop()
                Check(friend.Health == friend.MaxHealth, "a mode-4 sword passes through an ally")
            end)

        local bowMachine = Actor.Create("primitive-bowmachine", true, { Owner = me, Location = At(20, 28) })
        local pathTarget = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(23, 28) })
        local splashTarget = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(26, 28) })
        local endpointTarget = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(27, 28) })
        local boundary = Actor.Create("primitive-soldier", true, { Owner = enemy, Location = At(28, 28) })
        local ally = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(27, 27) })
        bowMachine.Stance = "HoldFire"
        pathTarget.Stance = "HoldFire"
        splashTarget.Stance = "HoldFire"
        endpointTarget.Stance = "HoldFire"
        boundary.Stance = "HoldFire"
        ally.Stance = "HoldFire"
        Later(1, function() bowMachine.Attack(endpointTarget) end)
        WaitFor("a mode-0 arrow ignores actors along its path and splashes at its endpoint", 400, function()
            return endpointTarget.Health < endpointTarget.MaxHealth
        end, function(ok)
            if not ok then return end
            Check(pathTarget.Health == pathTarget.MaxHealth, "a mode-0 arrow does not hit an actor along its path")
            Check(splashTarget.Health < splashTarget.MaxHealth and splashTarget.Health > endpointTarget.Health,
                "mode-0 splash damage falls with distance from the endpoint")
            -- At (1, 1) and (31, 1) pixels from impact, first subtract 3 armour from 100 attack.
            Check(endpointTarget.MaxHealth - endpointTarget.Health == 94, "armour precedes splash falloff at one pixel")
            Check(splashTarget.MaxHealth - splashTarget.Health == 4, "the last pixel inside the radius takes four damage")
            Check(boundary.Health == boundary.MaxHealth, "a unit exactly 32 pixels from impact takes no damage")
            Check(ally.Health == ally.MaxHealth, "splash spares an ally inside the radius")
        end)

        -- Instant actor hits use the same area calculation. The diagonal is
        -- 32 + 32 / 4 pixels away. The House edge lies outside the impact point.
        local gargoyle = Actor.Create("demon-gargoyle", true, { Owner = me, Location = At(30, 36) })
        local center = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(33, 36) })
        local side = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(34, 36) })
        local diagonal = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(34, 37) })
        local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = At(33, 35) })
        for _, unit in ipairs({ gargoyle, center, side, diagonal }) do unit.Stance = "HoldFire" end
        Later(1, function() gargoyle.Attack(center) end)
        WaitFor("Red Eye hits its aimed unit", 100, function() return center.Health < center.MaxHealth end, function(ok)
            if not ok then return end
            Check(center.MaxHealth - center.Health == 47, "Red Eye deals full damage less armour at the centre")
            Check(side.MaxHealth - side.Health == 22, "Red Eye splashes a unit 32 pixels from the centre")
            Check(diagonal.MaxHealth - diagonal.Health == 16, "Red Eye uses the original diagonal distance")
            Check(house.Health == house.MaxHealth, "splash outside a building footprint leaves it intact")
        end)
    end

    -- 5. Units have their original voices (voices/units.yaml): a Buildman can be selected, ordered, work, finish a
    --    building and die with its own sounds; a Knight has attack sounds.
    Voices = function()
        local man = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(28, 4) })
        local knight = Actor.Create("primitive-knight", true, { Owner = me, Location = At(28, 8) })
        Later(1, function()
            local voices = { "Select", "Action", "Die", "Work", "Built" }
            local all = true
            for _, v in ipairs(voices) do if not PwTest.HasVoice(man, v) then all = false end end
            Check(all, "a Buildman has its select, order, death, work and built voices")
            Check(PwTest.HasVoice(knight, "Attack"), "a Knight has its attack sound")
        end)
    end

    Repairing = function()
        local function RepairAt(x, y) return CPos.New(x + 54, y + 54) end
        me.Cash = 20000
        local worker = Actor.Create("primitive-buildman", true, { Owner = me, Location = RepairAt(31, 10) })
        local tower = Actor.Create("primitive-stonetower", true, { Owner = me, Location = RepairAt(28, 10) })
        tower.Health = tower.MaxHealth - 10
        Later(1, function()
            Check(PwTest.CanOrder(worker, "PwRepairBuilding", tower), "a worker can target a damaged friendly building")
            PwTest.OrderOn(worker, "PwRepairBuilding", tower)
        end)

        WaitFor("a worker repairs a building", 400, function() return tower.Health == tower.MaxHealth end, function(ok)
            if ok then
                local price = PwTest.Rule("primitive-buildman", "Builder", "RepairCost")
                local step = PwTest.Rule("primitive-buildman", "Builder", "RepairStep")
                local interval = PwTest.Rule("primitive-buildman", "Builder", "RepairInterval")
                Check(price == 2 and step == 5 and interval == PwTime.Ticks(4), "a repair step restores 5 HP for 2 berries every 4 ticks")
                Check(me.Cash == 19996, "repairing 10 HP costs 4 berries (paid " .. 20000 - me.Cash .. ")")
                Check(not PwTest.CanOrder(worker, "PwRepairBuilding", tower), "a worker cannot target a fully repaired building")
            end

            local brokeWorker = Actor.Create("primitive-buildman", true, { Owner = me, Location = RepairAt(31, 20) })
            local brokeTower = Actor.Create("primitive-stonetower", true, { Owner = me, Location = RepairAt(28, 20) })
            brokeTower.Health = brokeTower.MaxHealth - 7
            me.Cash = 3
            Later(1, function() PwTest.OrderOn(brokeWorker, "PwRepairBuilding", brokeTower) end)
            Later(41, function()
                Check(brokeTower.Health == brokeTower.MaxHealth - 2 and me.Cash == 1,
                    "the worker stops before the last partial step when only one berry remains")
                me.Cash = 2
                PwTest.OrderOn(brokeWorker, "PwRepairBuilding", brokeTower)
                Later(12, function()
                    Check(brokeTower.Health == brokeTower.MaxHealth and me.Cash == 0, "the last 2 HP cost a full 2 berries")
                end)
            end)

            local enemyTower = Actor.Create("primitive-stonetower", true, { Owner = enemy, Location = RepairAt(20, 10) })
            enemyTower.Health = enemyTower.MaxHealth - 10
            Later(1, function()
                Check(not PwTest.CanOrder(worker, "PwRepairBuilding", enemyTower), "a worker cannot repair an enemy building")
            end)
        end)
    end
    Sections[#Sections + 1] = WorldLoaded
end

-- defence-test
do
    local function At(x, y) return CPos.New(x + 54, y + 0) end
    local function Check(ok, message) return BaseCheck(ok, "Defence: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Defence: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local Bubble, FirstHit, Stealth, Tower, Trap, Unfinished, WorldLoaded, enemy, me
    -- Defences. Enemies here belong to Creeps.
    -- 1. A StoneTower stones an enemy in range on its own: 40 damage minus armour.
    -- 2. A Trap snaps at an enemy beside it: 80 damage.
    -- 3. A StoneTower still under construction doesn't shoot, and doesn't count as a prerequisite yet.
    -- 4. Stealth: a Trap is invisible to the other players (not to its owner). Their Traps see it (over their sight,
    --    7 cells); their StoneTowers only once Improve StoneTower Detection is researched (then over 11 cells).
    -- 5. Bubble: the tower traps a flying Death Eye and a wild Velociraptor without damaging either one.
    WorldLoaded = function()
        me = Player.GetPlayer("Defence")
        enemy = Player.GetPlayer("Creeps")
        me.Cash = 20000

        Later(5, Tower)
        Later(5, Trap)
        Later(5, Unfinished)
        Later(5, Stealth)
        Later(5, Bubble)
        FinishWhenDone("DEFENCE", 2000)
    end

    Stealth = function()
        local hidden = Actor.Create("primitive-trap", true, { Owner = me, Location = At(14, 28) })
        -- 7 cells away: within the tower's sight, but it doesn't detect before the research.
        Actor.Create("primitive-stonetower", true, { Owner = enemy, Location = At(21, 28) })
        local spotted = Actor.Create("primitive-trap", true, { Owner = me, Location = At(4, 24) })
        Later(5, function()
            Check(not PwTest.CanSee(enemy, hidden), "a Trap is hidden from the other players")
            Check(PwTest.CanSee(me, hidden), "its owner sees it")
            Actor.Create("primitive-trap", true, { Owner = enemy, Location = At(8, 24) })
            Later(5, function()
                Check(PwTest.CanSee(enemy, spotted), "a Trap of theirs 4 cells away reveals it")
                PwTest.CompleteUpgrade(enemy, "primitive-upgrade-stonetower-detection-1")
                Later(5, function()
                    Check(PwTest.CanSee(enemy, hidden), "their StoneTower 7 cells away reveals it after Improve StoneTower Detection")
                end)
            end)
        end)
    end

    Bubble = function()
        Actor.Create("elf-bubble", true, { Owner = me, Location = At(18, 41) })
        local pixie = Actor.Create("elf-pixie", true, { Owner = me, Location = At(20, 43) })
        local eye = Actor.Create("demon-deatheye", true, { Owner = enemy, Location = At(24, 41) })
        Actor.Create("elf-bubble", true, { Owner = me, Location = At(18, 51) })
        local raptor = Actor.Create("wild-velociraptor", true, { Owner = enemy, Location = At(23, 51) })
        Later(1, function() pixie.Stance = "HoldFire" end)
        WaitFor("the Bubble stops a flying Death Eye", 300, function() return PwTest.FlightPaused(eye) end, function(ok)
            if ok then Check(eye.Health == eye.MaxHealth, "the Death Eye keeps its HP") end
        end)
        WaitFor("the Bubble traps a wild Velociraptor", 300, function() return not raptor.IsMobile end, function(ok)
            if ok then Check(raptor.Health == raptor.MaxHealth, "the Velociraptor keeps its HP") end
        end)
    end

    FirstHit = function(label, target, damage, timeout)
        local full = target.MaxHealth
        WaitFor(label, timeout, function() return target.IsDead or target.Health < full end, function(ok)
            if ok and not target.IsDead then
                Check(full - target.Health == damage, label .. " for " .. damage .. " (did " .. (full - target.Health) .. ")")
            end
        end)
    end

    Tower = function()
        Actor.Create("primitive-stonetower", true, { Owner = me, Location = At(4, 4) })
        -- A Powerman 6 cells away, inside the 9-cell range.
        local target = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(11, 5) })
        target.Stance = "HoldFire"
        FirstHit("a StoneTower stones an enemy in range", target, Hit("Stone", 0, "primitive-powerman"), 300)
    end

    Trap = function()
        Actor.Create("primitive-trap", true, { Owner = me, Location = At(4, 16) })
        local target = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(6, 16) })
        target.Stance = "HoldFire"
        FirstHit("a Trap snaps at an enemy beside it", target, Hit("TrapSnap", 0, "primitive-giant"), 300)
    end

    Unfinished = function()
        Check(not PwTest.Available(me, "primitive-trap"), "the Trap needs a LandIncreaser")
        local builder = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(20, 24) })
        -- Available here only once the PowerHouse is finished: built by a worker, it starts unfinished.
        Actor.Create("primitive-powerhouse", true, { Owner = me, Location = At(24, 2) })
        Later(2, function() PwTest.Construct(builder, "primitive-stonetower", At(20, 20)) end)
        local builder2 = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(14, 24) })
        Later(2, function() PwTest.Construct(builder2, "primitive-landincreaser", At(10, 22)) end)
        Later(10, function()
            Check(#me.GetActorsByType("primitive-landincreaser") == 1, "a Buildman starts a LandIncreaser")
            Check(not PwTest.Available(me, "primitive-trap"), "a LandIncreaser under construction doesn't unlock the Trap")
        end)
        local passer = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(24, 26) })
        passer.Stance = "HoldFire"
        Later(10, function()
            local tower = me.GetActorsByType("primitive-stonetower")
            local site
            for _, t in ipairs(tower) do if t.Location.X == At(20, 20).X then site = t end end
            Check(site ~= nil and not PwTest.Finished(site), "a Buildman starts a StoneTower")
            if site == nil then return end
            Later(100, function()
                Check(PwTest.Finished(site) or passer.Health == passer.MaxHealth, "an unfinished StoneTower doesn't shoot")
            end)
        end)
    end
    Sections[#Sections + 1] = WorldLoaded
end

-- levels-test
do
    local function At(x, y) return CPos.New(x + 0, y + 54) end
    local function Check(ok, message) return BaseCheck(ok, "Levels: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Levels: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local DinosaurKill, Kill, LevelNine, LevelUp, LongRange, MachineKill, WorldLoaded, enemy, me
    -- Levels (docs/game/rules.md). A kill gives the killer the victim's population as experience: units, machines and
    -- wild creatures alike. Every XpPerLevel is a level, up to 9; attack and armour grow to their caps, and Level.lvt
    -- adds range (Soldier +160 px at level 9). The selection panel shows levels from 1, on the Level line and as a badge on
    -- each portrait of a unit that gains levels (large and in a group), updated as it levels.
    -- In a group, a unit with mana has a mana bar on its portrait.
    WorldLoaded = function()
        me = Player.GetPlayer("Levels")
        enemy = Player.GetPlayer("Creeps")

        Later(5, MachineKill)
        Later(5, DinosaurKill)
        Later(5, LevelUp)
        Later(5, LevelNine)
        Later(5, LongRange)
        FinishWhenDone("LEVELS", 2500)
    end

    -- The attacker kills the victim; then its experience must be the victim's population.
    Kill = function(label, attackerType, at, victimType, victimAt, owner, experience)
        local attacker = Actor.Create(attackerType, true, { Owner = me, Location = at })
        local victim = Actor.Create(victimType, true, { Owner = owner, Location = victimAt })
        Later(1, function()
            victim.Stance = "HoldFire"
            -- Holding fire, it hits only its ordered victim: left free, a chaser could kill another check's victim.
            attacker.Stance = "HoldFire"
            attacker.Attack(victim)
        end)
        WaitFor(label, 2000, function() return victim.IsDead end, function(ok)
            if ok then
                Check(PwTest.Experience(attacker) == experience,
                    label .. " gives " .. experience .. " experience (got " .. PwTest.Experience(attacker) .. ")")
            end
        end)
    end

    MachineKill = function()
        Kill("killing a BowMachine", "primitive-soldier", At(3, 3), "primitive-bowmachine", At(8, 3), enemy, 4)
    end

    DinosaurKill = function()
        Kill("killing a Galimimus", "primitive-powerman", At(3, 12), "wild-galimimus", At(4, 12), enemy, 4)
    end

    LevelUp = function()
        local man = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(28, 3) })
        -- XpPerLevel per level: two levels' worth and 5 more is level 2 with 5 over.
        local xp = PwTest.Rule("primitive-buildman", "PwLevels", "XpPerLevel")
        local maxLevel = PwTest.Rule("primitive-buildman", "PwLevels", "MaxLevel")
        PwTest.GiveExperience(man, 2 * xp + 5)
        Check(PwTest.Level(man) == 2 and PwTest.Experience(man) == 5, (2 * xp + 5) .. " experience makes a Buildman level 2 with 5 over")
        -- Players see levels counted from 1, as the original's help file does (the data counts from 0). The panel shows
        -- the Buildman once it is in the world, the next tick.
        Later(1, function()
            local showUI = PlayerUI("level labels (2 checks)")
            local function levelText(level, experience)
                return UserInterface.GetFluentMessage("label-stat-level", { level = level, xp = experience, next = xp })
            end
            if showUI then
                PwTest.Select(man)
                local stats = PwTest.SelectionStats()
                Check(string.find(stats, levelText(3, 5), 1, true) ~= nil, "the selection panel shows data level 2 as Level 3 (" .. stats .. ")")
            end
            PwTest.GiveExperience(man, xp * maxLevel * 10)
            Check(PwTest.Level(man) == maxLevel and PwTest.Experience(man) == 0, "levels stop at " .. maxLevel .. ", with no experience left over")
            if showUI then
                local stats = PwTest.SelectionStats()
                Check(string.find(stats, levelText(maxLevel + 1, 0), 1, true) ~= nil, "the top level shows as Level " .. (maxLevel + 1) .. " (" .. stats .. ")")
            end
        end)

        -- The level badge on the portraits: a new unit shows 1; a level gained while selected shows at once; the top level
        -- shows 10 and stays there; in a group, each unit that gains levels has its own, a building none.
        local fresh = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(30, 3) })
        local house = Actor.Create("primitive-house", true, { Owner = me, Location = At(32, 6) })
        Later(1, function()
            local showUI = PlayerUI("portrait badges (4 checks)")
            if showUI then
                PwTest.Select(fresh)
                local badges = PwTest.LevelBadges()
                Check(badges == "1|", "a new unit's portrait shows level 1 (" .. badges .. ")")
            end
            PwTest.GiveExperience(fresh, PwTest.ExperiencePerLevel(fresh))
            if showUI then
                local badges = PwTest.LevelBadges()
                Check(badges == "2|", "a level gained while selected shows at once (" .. badges .. ")")
            end
            PwTest.GiveLevels(fresh, maxLevel)
            PwTest.GiveExperience(fresh, 10 * PwTest.ExperiencePerLevel(fresh))
            if showUI then
                local badges = PwTest.LevelBadges()
                Check(badges == (maxLevel + 1) .. "|", "the top level shows " .. (maxLevel + 1) .. " and stays (" .. badges .. ")")
                PwTest.SelectAll({ fresh, man, house })
                badges = PwTest.LevelBadges()
                Check(badges == "|" .. (maxLevel + 1) .. "," .. (maxLevel + 1) .. ",-", "in a group each unit shows its level, a building none (" .. badges .. ")")
            end

            -- A unit with mana has a mana bar on its group portrait, as full as its mana; the others none.
            local chief = Actor.Create("primitive-chief", true, { Owner = me, Location = At(30, 8) })
            Later(1, function()
                PwTest.SetMana(chief, PwTest.MaxMana(chief) / 2)
                if not PlayerUI("group mana") then return end
                PwTest.SelectAll({ chief, fresh })
                local bars = PwTest.GroupManaBars()
                Check(bars == "50,-", "a Chief at half mana has a half-full mana bar, a PowerMan none (" .. bars .. ")")
            end)
        end)
    end

    LevelNine = function()
        -- A Buildman at the top level has its whole AttackGain.
        local man = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(3, 20) })
        local target = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(4, 20) })
        PwTest.GiveLevels(man, PwTest.Rule("primitive-buildman", "PwLevels", "MaxLevel"))
        local hits = Hit("BuildManHit", PwTest.Rule("primitive-buildman", "PwLevels", "AttackGain"), "primitive-buildman")
        Later(1, function()
            target.Stance = "HoldFire"
            man.Attack(target)
        end)
        WaitFor("a level 9 Buildman hits", 300, function() return target.Health < target.MaxHealth end, function(ok)
            if ok then Check(target.MaxHealth - target.Health == hits, "a top-level Buildman hits for " .. hits .. " (did " .. (target.MaxHealth - target.Health) .. ")") end
        end)
    end

    LongRange = function()
        -- A level 9 Soldier reaches 256 + 160 = 416 px (13 cells); a new one only 8.
        local soldier = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(16, 28) })
        local target = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(16, 17) })
        PwTest.GiveLevels(soldier, PwTest.Rule("primitive-soldier", "PwLevels", "MaxLevel"))
        Later(1, function()
            target.Stance = "HoldFire"
            soldier.Attack(target, false)
        end)
        WaitFor("a level 9 Soldier hits from 11 cells without moving", 300, function() return target.Health < target.MaxHealth end)
    end
    Sections[#Sections + 1] = WorldLoaded
end

-- Guard interrupts a move, pursues a hostile and stays at the fight until ordered away.
Sections[#Sections + 1] = function()
    local me, foe = Player.GetPlayer("Combat"), Player.GetPlayer("CombatFoe")
    local unit = Actor.Create("primitive-chief", true, { Owner = me, Location = CPos.New(68, 72) })
    Later(1, function()
        unit.Stance = "Defend"
        PwTest.MoveOrder(unit, CPos.New(80, 72))
    end)
    Later(12, function()
        Check(unit.Location.X > 68 and not unit.IsIdle, "Guard starts during a move")
        PwTest.Guard(unit)
        Later(12, function()
            local origin = unit.Location
            Check(unit.IsIdle and origin.X < 80, "Guard cancels the unfinished move without an escort")
            local target = Actor.Create("primitive-buildman", true, { Owner = foe, Location = CPos.New(origin.X, origin.Y + 5) })
            target.Stance = "HoldFire"
            WaitFor("Guard pursues and defeats an out-of-reach enemy", 300, function() return target.IsDead end, function(ok)
                if not ok then return end
                local combat = unit.CenterPosition
                Check(unit.Location.Y > origin.Y + 2, "Guard leaves its starting point to fight")
                local untilTick = DateTime.GameTime + PwTime.Ticks(290)
                local stayed = true
                WaitFor("Guard stays at the combat position for 290 original ticks", 291, function()
                    stayed = stayed and not unit.IsDead and unit.CenterPosition == combat
                    return stayed and DateTime.GameTime >= untilTick
                end, function(still)
                    if not still then return end
                    PwTest.MoveOrder(unit, origin)
                    Check(unit.Stance == "Defend", "Move restores the stance from before Guard")
                    WaitFor("a later Move reaches the Guard origin", 150, function() return unit.Location == origin end)
                end)
            end)
        end)
    end)
end

WorldLoaded = function()
    -- D01 Unit19 has a 53% placed health modifier. A one-point arrow must still land.
    local placed = Map.NamedActor("PlacedPowerMan")
    local before = placed.Health
    PwTest.Damage(placed, 1)
    BaseCheck(placed.Health == before - 1, "Placed health scaling preserves minimum damage")
    before = placed.Health
    PwTest.Damage(placed, 10)
    BaseCheck(placed.Health == before - 5, "Placed health scaling still truncates larger hits")
    before = placed.Health
    PwTest.Damage(placed, 0)
    BaseCheck(placed.Health == before, "Zero damage remains zero")
    before = placed.Health
    PwTest.Damage(placed, -3)
    BaseCheck(placed.Health == before + 3, "Placed health scaling leaves healing unchanged")
    for _, start in ipairs(Sections) do start() end
    BaseFinish("COMBAT", Deadline)
end
