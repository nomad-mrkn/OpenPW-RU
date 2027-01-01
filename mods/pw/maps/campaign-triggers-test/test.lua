-- Headless campaign trigger fixture: runs campaign.lua over mission.lua and checks every implemented condition/action
-- handler, the reveal/camera split, action 16 repeat, one-message-at-a-time timing, victory latch, outro order and
-- fallback timer. Hold wins for inspection, but propagate any unexpected loss immediately.
local CampaignWorldLoaded, CampaignTick = WorldLoaded, Tick
local RealTest = Test
local PassLine, PassAt

Test = {
    Headless = true,
    Pass = function(line)
        PassLine = line
        PassAt = DateTime.GameTime
        print("campaign outcome: " .. tostring(line))
    end,
    Fail = function(line)
        RealTest.Fail(line)
    end,
}

local Checks, Failures = 0, { }
local Function, Waiters, Schedules = { }, { }, { }
local Finished = false
local Human, Primitive, Elf, Tyrano, Demon
local Secondary, EnemiesKilled = nil, false
local CheckReturn

local function Check(ok, message)
    Checks = Checks + 1
    if ok then
        print("ok - " .. message)
    else
        Failures[#Failures + 1] = message
        print("check failed - " .. message)
    end
end

local function WaitFor(message, timeout, condition, andThen)
    Waiters[#Waiters + 1] = {
        message = message,
        deadline = DateTime.GameTime + PwTime.Ticks(timeout),
        cond = condition,
        andThen = andThen,
    }
end

local function At(tick, fn)
    Schedules[tick] = Schedules[tick] or { }
    Schedules[tick][#Schedules[tick] + 1] = fn
end

local function CameraCell()
    return math.floor(Camera.Position.X / 1024), math.floor(Camera.Position.Y / 1024)
end

-- Headless viewports can offset the camera from the requested center (e.g. a UI
-- bar in PwCampaignGlobal.CenterView), so absolute camera cells vary per runner.
-- Capture the tick-0 position and anchor every check on action 0's first target:
-- later checks assert the delta from that anchor, which the offset cancels out.
local CamBaseX, CamBaseY
local CamAnchor

local function CameraAt(x, y)
    if not CamAnchor then
        return false
    end
    local cx, cy = CameraCell()
    return math.abs(cx - CamAnchor.x - (x - 40)) <= 1 and math.abs(cy - CamAnchor.y - (y - 40)) <= 2
end

local function StoryItem()
    for _, actor in ipairs(Map.ActorsInWorld) do
        if actor.Type == "story-item-22" then
            return actor
        end
    end
end

local function DevilsClear(a, b)
    -- Devil.chr +0x370 defines a 43 by 41 pixel rectangle. Touching edges are clear.
    local delta = a.CenterPosition - b.CenterPosition
    return math.abs(delta.X) >= 43 * 32 or math.abs(delta.Y) >= 41 * 32
end

local function CheckIdleReturn()
    local cell = CPos.New(64, 64)
    local returning, blocker, alone, occupied, vacant
    At(4, function()
        returning = Actor.Create("demon-devil", true, { Owner = Human, Location = cell })
        alone = Actor.Create("demon-devil", true, { Owner = Human, Location = CPos.New(72, 64) })
    end)
    At(6, function()
        occupied, vacant = returning.CenterPosition, alone.CenterPosition
        PwCampaign.SetHidden(returning, true)
        PwCampaign.SetHidden(alone, true)
    end)
    At(8, function()
        Check(not returning.IsInWorld and not alone.IsInWorld, "both Devils leave before an ally takes one position")
        blocker = Actor.Create("demon-devil", true, { Owner = Human, Location = cell })
    end)
    At(10, function()
        PwCampaign.SetHidden(returning, false)
        PwCampaign.SetHidden(alone, false)
        Trigger.AfterDelay(1, function()
            Check(returning.IsInWorld and blocker.IsInWorld and returning.IsIdle and blocker.IsIdle
                and returning.CenterPosition == occupied and blocker.CenterPosition == occupied,
                "the idle pair shares the occupied position on return")
            Check(alone.IsInWorld and alone.CenterPosition == vacant, "the unoccupied return keeps its exact position")
        end)
        Trigger.AfterDelay(81, function()
            Check(returning.IsInWorld and blocker.IsInWorld and not returning.IsDead and not blocker.IsDead
                and DevilsClear(returning, blocker),
                "the living Devils separate without orders within 80 world ticks of return")
            Check(alone.IsInWorld and not alone.IsDead and alone.CenterPosition == vacant,
                "the Devil without a blocker stays at its original position")
        end)
    end)
end

local function CheckInterruptedReturn()
    local cell = CPos.New(24, 64)
    local first, second
    At(430, function() first = Actor.Create("demon-devil", true, { Owner = Human, Location = cell }) end)
    At(432, function() PwCampaign.SetHidden(first, true) end)
    At(434, function() second = Actor.Create("demon-devil", true, { Owner = Human, Location = cell }) end)
    At(436, function()
        PwCampaign.SetHidden(first, false)
        WaitFor("the Devils cross a cell edge while still touching", 60, function()
            return first.IsInWorld and first.Location ~= second.Location and not DevilsClear(first, second)
        end, function(ok)
            if not ok then return end
            PwCampaign.SetHidden(first, true)
            Trigger.AfterDelay(4, function()
                Check(not first.IsInWorld and second.IsInWorld, "only the returning Devil leaves again")
                PwCampaign.SetHidden(first, false)
            end)
            Trigger.AfterDelay(150, function()
                Check(first.IsInWorld and second.IsInWorld and first.IsIdle and second.IsIdle and DevilsClear(first, second),
                    "the idle Devils finish separating after a second return across the cell edge")
            end)
        end)
    end)
end

local function CheckInterruptedTriple(start, row, delayThird)
    local interrupted, resumed = 0, 0
    -- Stagger the idle phases to exercise different separation headings.
    for i = 1, (delayThird and 7 or 4) do
        local cell = CPos.New(4 + 10 * i, row)
        local group = { }
        local function Devil()
            return Actor.Create("demon-devil", true, { Owner = Human, Location = cell })
        end

        At(start, function() group[1] = Devil() end)
        At(start + 2, function() PwCampaign.SetHidden(group[1], true) end)
        At(start + 2 + 2 * ((i - 1) % 4 + 1), function() group[2] = Devil() end)
        At(start + 16, function() PwCampaign.SetHidden(group[2], true) end)
        At(start + 18 + i, function() group[3] = Devil() end)
        At(start + 30, function()
            PwCampaign.SetHidden(group[1], false)
            PwCampaign.SetHidden(group[2], false)
        end)

        -- Interrupt on the first world tick with just one overlapping pair.
        local function Interrupt()
            if DateTime.GameTime > PwTime.Ticks(start + 120) then return end
            for j, a in ipairs(group) do
                local b, c = group[j % 3 + 1], group[(j + 1) % 3 + 1]
                if a.Location ~= b.Location and not DevilsClear(a, b) and DevilsClear(a, c) and DevilsClear(b, c) then
                    interrupted = interrupted + 1
                    PwCampaign.SetHidden(a, true)
                    Trigger.AfterDelay(4, function() PwCampaign.SetHidden(a, false) end)
                    if delayThird then
                        PwCampaign.SetHidden(c, true)
                        Trigger.AfterDelay(5, function()
                            Check(a.IsInWorld and b.IsInWorld and not c.IsInWorld
                                and DevilsClear(a, c) and DevilsClear(b, c),
                                "the clear third Devil returns one world tick after the pair at " .. tostring(cell))
                            PwCampaign.SetHidden(c, false)
                        end)
                    end
                    Trigger.AfterDelay(300, function()
                        if a.IsInWorld and b.IsInWorld and c.IsInWorld and a.IsIdle and b.IsIdle and c.IsIdle
                            and DevilsClear(a, b) and DevilsClear(a, c) and DevilsClear(b, c) then
                            resumed = resumed + 1
                        end
                    end)
                    return
                end
            end
            Trigger.AfterDelay(1, Interrupt)
        end
        At(start + 32, Interrupt)
    end

    At(start + 300, function()
        Check(interrupted > 0, "one pair in a returning trio still touches across a cell edge")
        Check(resumed == interrupted, delayThird and "all three Devils separate after the clear third Devil returns late"
            or "all three Devils finish separating after interrupting the last touching pair")
    end)
end

local function CheckStaggeredReturn(x, leftLast, scenario)
    local cell = CPos.New(x, 74)
    local leftCell, rightCell = CPos.New(x - 1, 74), CPos.New(x + 1, 74)
    local lastCell = leftLast and leftCell or rightCell
    local function Devil(location)
        return Actor.Create("demon-devil", true, { Owner = Human, Location = location or cell })
    end

    local left, middle, right, replacement
    if scenario == "replace last" then
        At(916, function() replacement = Devil(lastCell) end)
        At(918, function() PwCampaign.SetHidden(replacement, true) end)
    end
    At(920, function() left = Devil() end)
    At(922, function() PwCampaign.SetHidden(left, true) end)
    At(924, function() middle = Devil() end)
    At(926, function() PwCampaign.SetHidden(middle, true) end)
    At(928, function() right = Devil() end)
    At(930, function()
        PwCampaign.SetHidden(left, false)
        PwCampaign.SetHidden(middle, false)
        -- Place the idle group in three adjacent cells before the second hide.
        Trigger.AfterDelay(1, function()
            left.Teleport(leftCell)
            right.Teleport(rightCell)
        end)
    end)
    At(932, function()
        Check(left.IsIdle and middle.IsIdle and right.IsIdle and left.Location ~= middle.Location
            and right.Location ~= middle.Location and DevilsClear(left, right)
            and not DevilsClear(left, middle) and not DevilsClear(middle, right),
            "the middle Devil touches both neighbours at " .. tostring(cell))
        PwCampaign.SetHidden(middle, true)
        PwCampaign.SetHidden(left, true)
        PwCampaign.SetHidden(right, true)
    end)
    At(934, function()
        if scenario == "move right" then
            PwCampaign.SetHidden(left, false)
            PwCampaign.SetHidden(right, false)
            Trigger.AfterDelay(1, function()
                right.Move(CPos.New(x + 6, 74))
                Check(not right.IsIdle and not middle.IsInWorld, "the right Devil starts moving before the middle returns")
                PwCampaign.SetHidden(middle, false)
            end)
            return
        end
        local early, late = leftLast and right or left, leftLast and left or right
        PwCampaign.SetHidden(middle, false)
        PwCampaign.SetHidden(early, false)
        Trigger.AfterDelay(1, function()
            Check(middle.IsInWorld and early.IsInWorld and not late.IsInWorld,
                "the third Devil waits one world tick at " .. tostring(cell))
            PwCampaign.SetHidden(replacement or late, false)
        end)
    end)
    At(1100, function()
        if replacement then
            local early, late = leftLast and right or left, leftLast and left or right
            Check(not late.IsInWorld and PwCampaign.TeamMemberPresent(late, true) and replacement.IsInWorld and replacement.IsIdle
                and replacement.CenterPosition == Map.CenterOfCell(lastCell)
                and middle.IsInWorld and early.IsInWorld and DevilsClear(middle, early),
                "the replacement stays in place while the two returning Devils separate at " .. tostring(cell))
            return
        end
        if scenario == "move right" then
            Check(right.Location == CPos.New(x + 6, 74), "the right Devil reaches its destination")
            Check(left.IsInWorld and middle.IsInWorld and left.IsIdle and middle.IsIdle and DevilsClear(left, middle),
                "the two idle Devils separate after their neighbour receives a move order")
            return
        end
        Check(left.IsInWorld and middle.IsInWorld and right.IsInWorld and left.IsIdle and middle.IsIdle and right.IsIdle
            and DevilsClear(left, middle) and DevilsClear(middle, right) and DevilsClear(left, right),
            "all three Devils separate after staggered returns at " .. tostring(cell))
    end)
end

local function ScheduleReturnGroup(cell, count, position)
    local group = { }
    for i = count, 1, -1 do
        local start = 1600 + 4 * (count - i)
        At(start, function()
            group[i] = Actor.Create("demon-devil", true, { Owner = Human, Location = cell })
        end)
        if i > 1 then At(start + 2, function() PwCampaign.SetHidden(group[i], true) end) end
    end
    At(1614, function()
        for i = count, 2, -1 do PwCampaign.SetHidden(group[i], false) end
        Trigger.AfterDelay(1, function()
            for i, unit in ipairs(group) do unit.Teleport(position(i)) end
        end)
    end)
    return group
end

-- Hiding the first member leaves three neighbours that still touch each other.
local function CheckPartialSquare()
    local group = ScheduleReturnGroup(CPos.New(34, 38), 4, function(i)
        return CPos.New(34 + (4 - i) % 2, 38 + math.floor((4 - i) / 2))
    end)
    At(1616, function()
        for i = 4, 1, -1 do PwCampaign.SetHidden(group[i], true) end
    end)
    At(1618, function()
        PwCampaign.SetHidden(group[4], false)
        PwCampaign.SetHidden(group[3], false)
        Trigger.AfterDelay(1, function()
            Check(group[4].IsInWorld and group[3].IsInWorld and group[4].Location ~= group[3].Location
                and not DevilsClear(group[4], group[3]),
                "the first two Devils return touching in adjacent cells")
        end)
    end)
    At(1900, function()
        Check(not group[1].IsInWorld and not group[2].IsInWorld and group[3].IsInWorld and group[4].IsInWorld
            and group[3].IsIdle and group[4].IsIdle
            and DevilsClear(group[3], group[4]), "the pair separates while the other two Devils remain hidden")
    end)
end

-- A second interruption can happen before the last member of the original chain returns.
local function CheckRepeatedHide(x, count)
    local cell = CPos.New(x, 38)
    local group = ScheduleReturnGroup(cell, count, function(i) return CPos.New(x + 2 - i, 38) end)
    At(1616, function()
        for i = 2, count do
            Check(not DevilsClear(group[i - 1], group[i]), "neighbours touch in the chain at " .. tostring(cell))
        end
        PwCampaign.SetHidden(group[2], true)
        PwCampaign.SetHidden(group[1], true)
        for i = 3, count do PwCampaign.SetHidden(group[i], true) end
    end)
    At(1618, function()
        PwCampaign.SetHidden(group[2], false)
        PwCampaign.SetHidden(group[1], false)
        if count == 4 then Trigger.AfterDelay(1, function() PwCampaign.SetHidden(group[3], false) end) end
        Trigger.AfterDelay(2, function()
            Check(group[count - 1].IsInWorld and not group[count].IsInWorld and not DevilsClear(group[1], group[2]),
                "only the last Devil is hidden before the second interruption at " .. tostring(cell))
            PwCampaign.SetHidden(group[2], true)
        end)
        Trigger.AfterDelay(4, function() PwCampaign.SetHidden(group[2], false) end)
        Trigger.AfterDelay(5, function() PwCampaign.SetHidden(group[count], false) end)
    end)
    At(1900, function()
        for i, unit in ipairs(group) do
            local clear = unit.IsInWorld and unit.IsIdle
            for j = 1, i - 1 do clear = clear and DevilsClear(unit, group[j]) end
            Check(clear, "Devil " .. i .. " separates after a second hide at " .. tostring(cell))
        end
    end)
end

local function CheckSharedReturn(cell, order)
    local function Devil()
        return Actor.Create("demon-devil", true, { Owner = Human, Location = cell })
    end

    local first, second, blocker
    At(2, function() first = Devil() end)
    At(4, function() PwCampaign.SetHidden(first, true) end)
    At(6, function() second = Devil() end)
    At(8, function() PwCampaign.SetHidden(second, true) end)
    At(10, function() blocker = Devil() end)
    At(12, function() PwCampaign.SetHidden(first, false) end)
    At(14, function()
        Check(first.IsInWorld and not second.IsInWorld and first.CenterPosition == blocker.CenterPosition,
            order .. " starts with an overlapping pair")
        if order == "hide then return" then PwCampaign.SetHidden(first, true) end
        PwCampaign.SetHidden(second, false)
        if order == "return then hide" then PwCampaign.SetHidden(first, true) end
    end)
    At(110, function()
        local clear = second.IsInWorld and blocker.IsInWorld and DevilsClear(second, blocker)
        if order == "return both" then
            Check(clear and first.IsInWorld and DevilsClear(first, second) and DevilsClear(first, blocker),
                "all three Devils separate after both returns")
        else
            Check(clear and not first.IsInWorld, order .. " separates the new pair")
        end
    end)
end

local function CheckSingleExit(cell, exit, delayed, initialExit)
    local first, second, gate
    local guards = {}
    local function Devil(location)
        return Actor.Create("demon-devil", true, { Owner = Human, Location = location })
    end

    At(120, function() first = Devil(cell) end)
    At(122, function() PwCampaign.SetHidden(first, true) end)
    At(initialExit and 126 or 124, function()
        second = Devil(cell)
        if delayed then gate = Devil(exit) end
        for dx = -1, 1 do
            for dy = -1, 1 do
                local location = CPos.New(cell.X + dx, cell.Y + dy)
                if location ~= cell and location ~= exit and location ~= initialExit then
                    guards[#guards + 1] = { actor = Devil(location), cell = location }
                end
            end
        end
    end)
    At(initialExit and 130 or 126, function() PwCampaign.SetHidden(first, false) end)
    if initialExit then
        At(153, function()
            Check(first.CenterPosition ~= second.CenterPosition and first.Location == cell and second.Location == cell,
                "the first gate closes after a partial step inside the return cell")
            guards[#guards + 1] = { actor = Devil(initialExit), cell = initialExit }
        end)
    end
    if delayed then
        At(251, function()
            Check(first.IsInWorld and second.IsInWorld and first.Location == cell and second.Location == cell
                and gate.IsInWorld and gate.Location == exit, "the pair stays inside the ring until the gate opens")
            PwCampaign.SetHidden(gate, true)
        end)
    end
    At(425, function()
        local intact = #guards == 7
        for _, guard in ipairs(guards) do
            local unit = guard.actor
            intact = intact and unit.IsInWorld and unit.Health == unit.MaxHealth
                and unit.CenterPosition == Map.CenterOfCell(guard.cell)
                and first.Location ~= guard.cell and second.Location ~= guard.cell
        end
        Check(intact, "the seven allies guarding " .. tostring(exit) .. " keep their positions and health")
        Check(first.IsInWorld and second.IsInWorld and DevilsClear(first, second)
            and (first.Location == exit or second.Location == exit),
            "the returning pair separates through the only exit " .. tostring(exit))
    end)
end

-- Exercise campaign targeting with the same contact geometry as combat-test.
local function CheckStationaryContact(x, stance)
    local function Spawn(kind, owner, dx, dy)
        local actor = Actor.Create(kind, true, { Owner = owner, Location = CPos.New(x + dx, 35 + dy) })
        actor.Stance = "HoldFire"
        return actor
    end

    local fighter = Spawn("primitive-powerman", Human, 0, 0)
    local near = Spawn("primitive-buildman", Elf, 0, 1)
    local far = Spawn("primitive-buildman", Elf, 1, -1)
    local origin = fighter.CenterPosition
    At(1, function()
        if stance == "PwHold" then
            PwTest.OrderOn(fighter, stance, fighter)
        else
            fighter.Stance = stance
        end
        if stance == "ReturnFire" then PwTest.Damage(fighter, 5, near) end
    end)
    At(23, function()
        Check(fighter.CenterPosition == origin and near.Health == near.MaxHealth,
            stance .. " holds position without hitting the closer worker outside contact")
        if stance == "ReturnFire" then
            Check(far.Health == far.MaxHealth, "ReturnFire ignores the reachable bystander")
            PwTest.Damage(fighter, 5, near)
            PwTest.Damage(fighter, 5, far)
        else
            Check(far.Health == far.MaxHealth - 25, stance .. " hits the reachable worker")
        end
    end)
    if stance == "ReturnFire" then
        At(45, function()
            Check(fighter.CenterPosition == origin and near.Health == near.MaxHealth and far.Health == far.MaxHealth - 25,
                "ReturnFire hits only the reachable attacker when both strike together")
        end)
    end
end

local function CheckPursuit(x, attackMove)
    local label = attackMove and "AttackMove" or "automatic pursuit"
    local fighter = Actor.Create("primitive-powerman", true, { Owner = Human, Location = CPos.New(x, 20) })
    local worker = Actor.Create("primitive-buildman", true, { Owner = Elf, Location = CPos.New(x, 21) })
    fighter.Stance, worker.Stance = "HoldFire", "HoldFire"
    At(1, function()
        fighter.Stance = "AttackAnything"
        if attackMove then PwTest.AttackMove(fighter, CPos.New(x, 24)) end
    end)
    WaitFor(label .. " prepares a swing", 35, function()
        return PwTest.IsReloading(fighter)
    end, function(ok)
        if not ok then return end
        -- The worker starts in weapon range, six pixels beyond the southern contact edge.
        local gap = worker.CenterPosition - fighter.CenterPosition
        Check(gap.X == 0 and gap.Y >= 0 and gap.Y <= 26 * 32,
            label .. " closes the gap before swinging (gap " .. tostring(gap) .. ")")
    end)
    WaitFor(label .. " hits the worker", 45, function() return worker.Health < worker.MaxHealth end)
end

local function Surround(x, y, radius, gate)
    for dx = -radius, radius do
        for dy = -radius, radius do
            if math.max(math.abs(dx), math.abs(dy)) == radius and not (gate and dx == radius and dy == 0) then
                local blocker = Actor.Create("primitive-powerman", true, {
                    Owner = Player.GetPlayer("Neutral"), Location = CPos.New(x + dx, y + dy) })
                blocker.Stance = "HoldFire"
            end
        end
    end
end

local function CheckBlockedPursuit()
    local function Ranger(x, y)
        local unit = Actor.Create("elf-ranger", true, { Owner = Human, Location = CPos.New(x, y) })
        unit.Stance = "HoldFire"
        return unit
    end
    local fighter, scripted, ordered = Ranger(50, 20), Ranger(50, 24), Ranger(48, 22)
    local worker = Actor.Create("primitive-buildman", true, { Owner = Elf, Location = CPos.New(50, 22) })
    local destination = CPos.New(55, 14)
    local retreat = CPos.New(55, 30)
    local callbacks = 0
    worker.Stance = "HoldFire"
    Surround(50, 22, 1)
    At(1, function()
        fighter.Stance, scripted.Stance = "AttackAnything", "AttackAnything"
        PwTest.OrderOn(ordered, "Attack", worker)
    end)
    At(15, function()
        Check(not fighter.IsIdle and not scripted.IsIdle and not ordered.IsIdle,
            "all three Rangers have acquired the surrounded worker")
        fighter.Move(destination)
        scripted.CallFunc(function() callbacks = callbacks + 1 end)
        scripted.Move(retreat)
        ordered.Move(CPos.New(42, 22))
    end)
    -- The campaign removes the worker on tick 90. The move must start before then.
    At(85, function()
        Check(fighter.Location == destination and worker.Health == worker.MaxHealth,
            "a blocked automatic attack yields to a queued move without hitting the worker")
        Check(callbacks == 1 and scripted.Location == retreat,
            "a blocked automatic attack releases the script callback and its following move")
        Check(ordered.Location == CPos.New(48, 22) and not ordered.IsIdle,
            "a direct attack still waits for an opening ahead of a queued move")
    end)
end

local function CheckFallbackPath(x, gate)
    local fighter = Actor.Create("elf-ranger", true, { Owner = Human, Location = CPos.New(x, 10) })
    local first = Actor.Create("primitive-buildman", true, { Owner = Elf, Location = CPos.New(x, 12) })
    local other = Actor.Create("primitive-buildman", true, { Owner = Elf, Location = CPos.New(x - 4, 10) })
    fighter.Stance, first.Stance, other.Stance = "HoldFire", "HoldFire", "HoldFire"
    Surround(x, 12, 1)
    -- The spare attack cells are inside this second ring.
    Surround(x - 4, 10, 2, gate)
    local destination = CPos.New(x + 5, 4)
    At(1, function() fighter.Stance = "AttackAnything" end)
    At(15, function()
        Check(not fighter.IsIdle and other.Health == other.MaxHealth,
            "the Ranger starts pursuit before the queued move with the gate " .. (gate and "open" or "closed"))
        fighter.Move(destination)
    end)
    At(85, function()
        if gate then
            Check(other.Health < other.MaxHealth and first.Health == first.MaxHealth,
                "the Ranger takes the open path to a fallback target before moving on")
        else
            Check(fighter.Location == destination and other.Health == other.MaxHealth and first.Health == first.MaxHealth,
                "a free attack cell behind a closed ring does not trap a queued move")
        end
    end)
    if gate then
        At(165, function()
            Check(fighter.Location == destination and fighter.IsIdle,
                "the Ranger completes the queued move after the fallback target disappears")
        end)
    end
end

local function Finish()
    if Finished then
        return
    end

    Finished = true
    if #Failures == 0 then
        print("CAMPAIGN TRIGGERS TEST PASS (" .. Checks .. " checks)")
        RealTest.Pass("CAMPAIGN TRIGGERS TEST PASS")
    else
        print("CAMPAIGN TRIGGERS TEST FAIL: " .. table.concat(Failures, "; "))
        RealTest.Fail("CAMPAIGN TRIGGERS TEST FAIL")
    end
end

WorldLoaded = function()
    CampaignWorldLoaded()
    Human = Player.GetPlayer("Primitive")
    Primitive, Elf, Tyrano, Demon = Human, Player.GetPlayer("Elf"), Player.GetPlayer("Tyrano"), Player.GetPlayer("Demon")
    CheckStationaryContact(64, "Defend")
    CheckStationaryContact(72, "PwHold")
    CheckStationaryContact(80, "ReturnFire")
    CheckPursuit(64, false)
    CheckPursuit(76, true)
    CheckBlockedPursuit()
    CheckFallbackPath(48, false)
    CheckFallbackPath(72, true)
    CheckIdleReturn()
    CheckInterruptedReturn()
    CheckInterruptedTriple(600, 54, false)
    CheckInterruptedTriple(1200, 47, true)
    CheckStaggeredReturn(14, true)
    CheckStaggeredReturn(24, false)
    CheckStaggeredReturn(34, true, "replace last")
    CheckStaggeredReturn(44, false, "replace last")
    CheckStaggeredReturn(5, false, "move right")
    CheckRepeatedHide(14, 3)
    CheckRepeatedHide(24, 4)
    CheckPartialSquare()
    CheckSharedReturn(CPos.New(64, 74), "hide then return")
    CheckSharedReturn(CPos.New(74, 74), "return then hide")
    CheckSharedReturn(CPos.New(54, 74), "return both")
    CheckSingleExit(CPos.New(54, 64), CPos.New(55, 64))
    CheckSingleExit(CPos.New(44, 64), CPos.New(45, 63), true)
    CheckSingleExit(CPos.New(34, 64), CPos.New(33, 65), true, CPos.New(33, 63))

    CamBaseX, CamBaseY = CameraCell()

    Check(Mission.Players[1] == "Elf" and Elf.Faction == "elf"
        and Mission.Players[2] == "Tyrano" and Tyrano.Faction == "tyrano"
        and Mission.Players[3] == "Demon" and Demon.Faction == "demon",
        "fixture carries all four races")

    Secondary = Human.AddSecondaryObjective("Outro handshake")
    PwCampaign.BeginOutro(Human, Secondary)
    PwCampaign.OutroFinished(Human)
    WaitFor("the outro order completes the armed objective", 20, function()
        return Human.IsObjectiveCompleted(Secondary)
    end, function(ok)
        Check(ok, "PwCampaignOutro arms one objective and completes it from the local order")
    end)

    At(21, function()
        -- Older recordings can acknowledge during the victory cue, before BeginOutro.
        local early = Human.AddSecondaryObjective("Early outro acknowledgement")
        PwCampaign.ArmOutro(Human, early)
        PwCampaign.OutroFinished(Human)
        WaitFor("an early acknowledgement resolves the next armed objective", 20, function()
            return Human.IsObjectiveCompleted(early)
        end, function(ok)
            Check(ok and not Human.IsObjectiveCompleted(0), "the early order completes only the second armed objective")
        end)
    end)

    At(2, function()
        Check(Demon.Cash == 1234, "action 15 sets a player's berries")
        Check(StoryItem() == nil, "a transmission keeps its trigger running for its duration")
        local ax, ay = CameraCell()
        CamAnchor = { x = ax, y = ay }
        Check(CamBaseX ~= CamAnchor.x or CamBaseY ~= CamAnchor.y,
            "action 0 moves the camera from its start position")
        Check(CameraAt(40, 40), "action 0 centers the camera on a location")
    end)

    At(4, function()
        local item = StoryItem()
        Check(item ~= nil, "action 1 completes after its duration and releases condition 20")
        Check(item ~= nil and item.Location.X == 18 and item.Location.Y == 4,
            "action 2 places the story item at the location centre")
    end)

    local first, speaker = Map.NamedActor("Unit1"), Map.NamedActor("Unit14")
    local position, health, origin, center, blocker
    At(24, function()
        position, health = speaker.CenterPosition, speaker.Health
        origin, center = first.Location, first.CenterPosition
        Check(first.IsInWorld and speaker.IsInWorld, "both actors are present before the scene")
    end)

    At(30, function()
        Check(not first.IsInWorld and not speaker.IsInWorld and not first.IsDead and not speaker.IsDead,
            "action 23 removes the living team without killing it")
        Check(CameraAt(20, 26), "action 25 can frame a hidden speaker before action 22")
        Check(not Human.IsObjectiveFailed(0), "a hidden speaker does not trigger condition 17")
        blocker = Actor.Create("primitive-soldier", true, { Owner = Human, Location = origin })
    end)

    At(31, function()
        Check(not first.IsInWorld and blocker.IsInWorld and blocker.CenterPosition == center,
            "an ally occupies the hidden soldier's position before action 22")
        CheckReturn = function()
            if not first.IsInWorld then
                return
            end

            CheckReturn = nil
            Check(not first.IsDead and first.CenterPosition == center
                and blocker.IsInWorld and not blocker.IsDead and blocker.CenterPosition == center,
                "action 22 restores the living soldier at the occupied position on the first frame")
            local left, right = CPos.New(3, 5), CPos.New(7, 5)
            first.Move(left)
            blocker.Move(right)
            WaitFor("both allies reach separate destinations after the occupied return", 80, function()
                return first.IsInWorld and blocker.IsInWorld and first.Location == left and blocker.Location == right
            end)
        end
    end)

    At(36, function()
        Check(first.IsInWorld and not CheckReturn and speaker.IsInWorld and speaker.CenterPosition == position and speaker.Health == health,
            "action 22 returns the same actors at their previous position and health")
        local dead = Map.NamedActor("Unit5")
        Check(not dead or dead.IsDead, "action 22 does not resurrect a dead team member")
    end)

    At(61, function()
        Check(Demon.Cash == 2222, "action 18 marks a trigger done and skips its later condition")
    end)

    local enemy = Map.NamedActor("Unit4")
    At(101, function()
        Check(not enemy.IsInWorld and not enemy.IsDead and Elf.HasNoRequiredUnits()
            and Tyrano.HasNoRequiredUnits() and Demon.HasNoRequiredUnits(),
            "the only remaining enemy is hidden")
        Check(Human.Cash ~= 4321, "a hidden enemy prevents early victory")
    end)
    At(108, function()
        Check(enemy.IsInWorld and PwTest.IsVisible(Human, enemy.Location),
            "action 20 reveals a team shown in the same tick")
        enemy.Kill()
    end)

    WaitFor("action 19 changes type and owner", 10, function()
        return #Demon.GetActorsByType("demon-skeleton") == 1
    end, function(ok)
        Check(ok, "action 19 changes a team member to the destination type and owner")
    end)

    WaitFor("action 6 gives location units to a player", 10, function()
        return Map.NamedActor("Unit10").Owner == Demon
    end, function(ok)
        Check(ok, "action 6 gives the units in a location to the named player")
    end)

    WaitFor("action 7 destroys location units", 10, function()
        local actor = Map.NamedActor("Unit11")
        return actor.IsDead or not actor.IsInWorld
    end, function(ok)
        Check(ok, "action 7 destroys the units in a location")
    end)

    WaitFor("action 9 moves location units", 10, function()
        local location = Map.NamedActor("Unit12").Location
        return location.X == 16 and location.Y == 20
    end, function(ok)
        Check(ok, "action 9 moves the units in one location to another")
    end)

    WaitFor("action 24 moves a team to a location", 10, function()
        local location = Map.NamedActor("Unit14").Location
        return location.X == 20 and location.Y == 26
    end, function(ok)
        Check(ok, "action 24 translates a team to a location centre")
    end)

    WaitFor("action 10 orders a team to a location", 400, function()
        local location = Map.NamedActor("Unit15").Location
        return math.abs(location.X - 4) <= 2 and math.abs(location.Y - 12) <= 2
    end, function(ok)
        Check(ok, "action 10 orders a team to a location")
    end)

    WaitFor("action 21 kills a team and conditions 17/18 see it empty", 20, function()
        return Tyrano.Cash == 666
    end, function(ok)
        Check(ok, "conditions 17 and 18 pass when a team has no living members")
    end)

    WaitFor("condition 16 counts a team inside a location", 20, function()
        return Elf.Cash == 777
    end, function(ok)
        Check(ok, "condition 16 counts team members in a location")
    end)

    WaitFor("action 16 keeps running until the team centroid is inside", 600, function()
        return Human.Cash == 888
    end, function(ok)
        Check(ok, "action 16 completes only after the team reaches the location")
        local location = Map.NamedActor("Unit9").Location
        Check(location.X >= 14 and location.X <= 18 and location.Y >= 9 and location.Y <= 11,
            "action 16's team stands inside the destination rectangle")
    end)

    WaitFor("action 20 reveals terrain without moving the camera", 20, function()
        return CameraAt(40, 40) and PwTest.IsVisible(Human, CPos.New(30, 30))
    end, function(ok)
        Check(ok, "action 20 reveals the first team member's sight and leaves the camera alone")
        WaitFor("the next camera action clears the scripted reveal", 60, function()
            return CameraAt(42, 40) and not PwTest.IsVisible(Human, CPos.New(30, 30))
        end, function(cleared)
            Check(cleared, "a later camera cut clears the scripted reveal")
            Check(PwTest.IsExplored(Human, CPos.New(30, 30)), "the revealed terrain stays explored")
        end)
    end)

    WaitFor("action 17 resets a done trigger and condition 21 waits for the counter", 120, function()
        return Demon.Cash == 2222
    end, function(ok)
        Check(ok, "action 17 lets a trigger run again; action 26 counts and condition 21 matches")
    end)

    WaitFor("action 25 centers on a team", 100, function()
        return CameraAt(41, 40)
    end, function(ok)
        Check(ok, "action 25 centers the camera on a team")
    end)

    WaitFor("victory latch and outro fallback timer complete the mission", 3600, function()
        return PassLine ~= nil
    end, function(ok)
        Check(ok, "the fallback outro timer completes the objective and reports the win")
        Check(PassLine == "campaign: won at tick 125", "the win line carries the victory tick")
        Check(Human.IsObjectiveCompleted(0), "the primary objective is completed")
        Check(not Human.IsObjectiveFailed(0), "the win does not fail the objective")
        Check(PwTest.WinState(Human) == "Won", "the win state drives the victory end screen")
        Check(Human.Cash == 4321, "condition 19 and its action chain ran before the win")
        Check(PassAt ~= nil and PassAt - PwTime.Ticks(125) == 6615,
            "the five-second cue and four-minute fallback take 6,615 world ticks (got " .. tostring(PassAt and PassAt - PwTime.Ticks(125)) .. ")")
        Finish()
    end)
end

Tick = function()
    CampaignTick()
    if CheckReturn then
        CheckReturn()
    end
    if DateTime.GameTime % PwTime.TicksPerOriginal ~= 0 then
        return
    end

    local now = PwTime.Now
    for _, fn in ipairs(Schedules[now] or { }) do
        fn()
    end

    if not EnemiesKilled and now >= 90 then
        EnemiesKilled = true
        for _, actor in ipairs(Map.ActorsInWorld) do
            if not actor.IsDead and actor.HasProperty("Health") and (actor.Owner == Elf or actor.Owner == Tyrano or actor.Owner == Demon) then
                actor.Kill()
            end
        end
    end


    for index = #Waiters, 1, -1 do
        local waiter = Waiters[index]
        if waiter then
            local ok = waiter.cond()
            if ok or DateTime.GameTime >= waiter.deadline then
                table.remove(Waiters, index)
                Check(ok, waiter.message)
                if waiter.andThen then
                    waiter.andThen(ok)
                end
            end
        end
    end
end
