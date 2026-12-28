-- Test: Crowds. How groups of units move and fight together, against regressions in the melee attack (MeleeAttack)
-- and the locomotors' blocked wait (Locomotor WaitAverage, rules/world.yaml). Times are original ticks; each limit
-- has a margin over what the current rules give.
-- 1. Brawl: 30 Powermen sent with the Attack command at one of 30 enemy Powermen (which fight back) deal at least
--    BrawlDamage to them by tick 150: they engage instead of queuing behind each other. By tick 1000 no unit stands idle near an enemy.
-- 2. Bottleneck: 12 Powermen walk through a 2-cell gap in a wall of Houses, all through by tick 250.
-- 4. Siege: 20 Powermen ordered at an enemy main building (a 6x4 Demon Den) all hit it by tick SiegeTicks: they take
--    the cells all around it (MeleeAttack), not only the few within reach of its centre. Runs on 2026-11-29: the
--    last first hit at tick 340-364; before the fix, never all 20 by tick 3000.
-- 5. Group move: 12 Soldiers sent to one place together (PwGroupMove, PwMoveFinish) each stand in a cell of their own
--    within 3 cells of it by tick GroupMoveTicks, and stay there. All sent to the same cell, they ended up to 9 cells off.
-- 6. Chase: Twin Velocis after a Buildman on the run stand still for each bite and show it (PwStandToStrike): from its
--    start until it lands they don't move and their attack animation plays; and they keep biting.
-- 3. Head-on jam: 40 Powermen each way through one 2-cell gap; at least JamThrough of the 80 get through by tick
--    3000 (a short blocked wait makes them re-route back and forth instead of waiting their turn).

-- The limits, from runs on 2026-11-28 with the real Attack order (PwTest.AttackMove, as the command panel and the AIs
-- give it) and a scan of 6 cells (^Melee AutoTarget): the brawl dealt 842-1256 by tick 150 with the current rules,
-- 876-1036 with the old blocked wait of 80 and 914-1052 without the cap of three attackers per enemy (MeleeAttack). Through the Attack command automatic targeting
-- already spreads the units, so the ranges overlap; the limit has a margin under the current rules and catches worse
-- regressions. The jam let 57-70 through with a blocked wait of 40, 51-56 with 24 or 16, 35-38 with 8 and 22-25 with 4.
local BrawlDamage = 760
local JamThrough = 50
local SiegeTicks = 450

-- All in place by tick 145-185 in the runs of 2026-12-24.
local GroupMoveTicks = 260

local me, foe

local function Siege(y)
    local den = Actor.Create("demon-demonden", true, { Owner = foe, Location = CPos.New(30, y) })
    local attackers, hit, order = { }, { }, 0
    for i = 0, 19 do attackers[#attackers + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = CPos.New(12 + i % 4, y - 3 + math.floor(i / 4)) }) end
    Trigger.OnDamaged(den, function(_, by)
        for i, a in ipairs(attackers) do if a == by then hit[i] = true end end
    end)
    Later(1, function()
        order = DateTime.GameTime
        for _, a in ipairs(attackers) do a.Attack(den) end
    end)
    WaitFor("Siege: all 20 Powermen ordered at a Demon Den hit it by tick " .. SiegeTicks, SiegeTicks, function()
        for i = 1, #attackers do if not hit[i] then return false end end
        print("crowd: siege, the last first hit at tick " .. math.floor((DateTime.GameTime - order) / PwTime.TicksPerOriginal))
        return true
    end)
end

local function Brawl(y)
    local us, them = { }, { }
    for i = 0, 29 do
        us[#us + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = CPos.New(10 + i % 3, y + math.floor(i / 3)) })
        them[#them + 1] = Actor.Create("primitive-powerman", true, { Owner = foe, Location = CPos.New(24 + i % 3, y + math.floor(i / 3)) })
    end
    local full = them[1].MaxHealth
    Later(1, function() for _, a in ipairs(us) do PwTest.AttackMove(a, them[1].Location) end end)
    Later(150, function()
        local lost = 0
        for _, e in ipairs(them) do lost = lost + (e.IsDead and full or (full - e.Health)) end
        print("crowd: brawl damage by tick 150: " .. lost)
        Check(lost >= BrawlDamage, "Brawl: 30 Powermen sent at 30 deal at least " .. BrawlDamage .. " damage by tick 150 (dealt " .. lost .. ")")
    end)
    -- Every unit left near an enemy is still fighting: none stands idle within 6 cells (automatic targeting's reach) of
    -- an enemy. One left further away may stand, as any unit out of reach of the enemy does.
    Later(1000, function()
        local stood
        for _, pair in ipairs({ { us, them }, { them, us } }) do
            for _, u in ipairs(pair[1]) do
                if not u.IsDead and u.IsIdle then
                    for _, e in ipairs(pair[2]) do
                        if not e.IsDead then
                            local d = u.Location - e.Location
                            if d.X * d.X + d.Y * d.Y <= 36 then stood = stood or (u.Location.X .. "," .. u.Location.Y) end
                        end
                    end
                end
            end
        end
        Check(stood == nil, "Brawl: by tick 1000 no unit stands idle within 6 cells of an enemy" .. (stood and " (one at " .. stood .. ")" or ""))
    end)
end

-- A wall of Houses at x from y to y + 21, with a gap of two cells in the middle.
local function Wall(x, y, length)
    local gap = y + math.floor(length / 2) - 1
    for wy = y, y + length - 1 do
        if wy ~= gap and wy ~= gap + 1 then Actor.Create("primitive-house", true, { Owner = me, Location = CPos.New(x, wy) }) end
    end
end

local function Bottleneck(y)
    Wall(40, y, 22)
    local units = { }
    for i = 0, 11 do
        units[#units + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = CPos.New(30 + i % 2, y + 5 + math.floor(i / 2)) })
    end
    Later(1, function()
        for i, u in ipairs(units) do u.Move(CPos.New(52 + (i - 1) % 2, y + 5 + math.floor((i - 1) / 2))) end
    end)
    WaitFor("Bottleneck: 12 Powermen through a 2-cell gap by tick 250", 250, function()
        for _, u in ipairs(units) do if u.Location.X < 50 then return false end end
        return true
    end)
end

local function Jam(y)
    Wall(60, y, 32)
    local east, west = { }, { }
    for i = 0, 39 do
        east[#east + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = CPos.New(46 + i % 4, y + 6 + math.floor(i / 4)) })
        west[#west + 1] = Actor.Create("primitive-powerman", true, { Owner = me, Location = CPos.New(72 + i % 4, y + 6 + math.floor(i / 4)) })
    end
    Later(1, function()
        for i, u in ipairs(east) do u.Move(CPos.New(72 + (i - 1) % 4, y + 6 + math.floor((i - 1) / 4))) end
        for i, u in ipairs(west) do u.Move(CPos.New(46 + (i - 1) % 4, y + 6 + math.floor((i - 1) / 4))) end
    end)
    Later(3000, function()
        local through = 0
        for _, u in ipairs(east) do if u.Location.X > 61 then through = through + 1 end end
        for _, u in ipairs(west) do if u.Location.X < 60 then through = through + 1 end end
        print("crowd: jam through by tick 3000: " .. through)
        Check(through >= JamThrough, "Head-on jam: at least " .. JamThrough .. " of 80 Powermen through a 2-cell gap by tick 3000 (" .. through .. ")")
    end)
end

local function GroupMove(y)
    local units = { }
    for i = 0, 11 do units[#units + 1] = Actor.Create("primitive-soldier", true, { Owner = me, Location = CPos.New(5 + i % 4, y + math.floor(i / 4)) }) end
    local goal = CPos.New(32, y + 2)
    local function InPlace()
        local taken = { }
        for _, u in ipairs(units) do
            local d = u.Location - goal
            local key = u.Location.X .. "," .. u.Location.Y
            if taken[key] or d.X * d.X + d.Y * d.Y > 9 then return false end
            taken[key] = true
        end
        return true
    end
    Later(3, function() PwTest.GroupMove(units, goal) end)
    Later(GroupMoveTicks, function()
        local off = { }
        for _, u in ipairs(units) do off[#off + 1] = (u.Location.X - goal.X) .. "," .. (u.Location.Y - goal.Y) end
        Check(InPlace(), "Group move: 12 Soldiers each in a cell of their own within 3 cells by tick " .. GroupMoveTicks .. " (" .. table.concat(off, " ") .. ")")
    end)
    Later(GroupMoveTicks + 10, function()
        local at = { }
        for i, u in ipairs(units) do at[i] = u.CenterPosition end
        Later(100, function()
            local still = true
            for i, u in ipairs(units) do if u.CenterPosition ~= at[i] then still = false end end
            Check(still, "Group move: they stay there")
        end)
    end)
end

local function Chase(y)
    local kind = "tyrano-twinvelocis"
    local windUp = PwTest.Rule(kind, "Armament", "FireDelay")
    local prey = Actor.Create("primitive-buildman", true, { Owner = foe, Location = CPos.New(12, y) })
    local hunters, seen = { }, { }
    for i = 1, 2 do hunters[i] = Actor.Create(kind, true, { Owner = me, Location = CPos.New(4, y - 1 + i) }); seen[i] = { } end
    local bites, moved, unseen, healing = 0, 0, 0, false
    Trigger.OnDamaged(prey, function(_, by)
        if healing then return end
        healing = true; prey.Health = prey.MaxHealth; healing = false
        for i, h in ipairs(hunters) do
            if h == by then
                bites = bites + 1
                -- The wind-up but for its first and last two ticks, whose order within the tick isn't known here.
                for t = #seen[i] - windUp + 3, #seen[i] - 2 do
                    if seen[i][t].at ~= seen[i][t - 1].at then moved = moved + 1 end
                    if seen[i][t].shows ~= "attack" then unseen = unseen + 1 end
                end
            end
        end
    end)
    Later(3, function()
        prey.Stance = "HoldFire"
        prey.Move(CPos.New(80, y))
        for _, h in ipairs(hunters) do h.Attack(prey) end
        local function Watch()
            for i, h in ipairs(hunters) do seen[i][#seen[i] + 1] = { at = h.CenterPosition, shows = PwTest.BodySequence(h) } end
            if #seen[1] < 340 * PwTime.TicksPerOriginal then Trigger.AfterDelay(1, Watch) end
        end
        Watch()
    end)
    Later(345, function()
        Check(bites >= 6, "Chase: two Twin Velocis keep biting a Buildman on the run (" .. bites .. " bites)")
        Check(moved == 0, "Chase: they stand still for each bite (" .. moved .. " ticks moving)")
        Check(unseen == 0, "Chase: each bite shows (" .. unseen .. " ticks without the attack animation)")
    end)
end

WorldLoaded = function()
    me = Player.GetPlayer("Crowd")
    foe = Player.GetPlayer("CrowdFoe")
    Brawl(5)
    Jam(20)
    Bottleneck(100)
    Siege(75)
    GroupMove(130)
    Chase(60)
    FinishWhenDone("CROWD", 3100)
end
