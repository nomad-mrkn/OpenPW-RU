local cases = {
    { name = "axial", x = 224, y = 0, admitted = true },
    { name = "diagonal", x = 160, y = 160, admitted = true },
    { name = "outside", x = 224, y = 32, admitted = false }
}
local tickTests = Tick

local function SamePosition(actor, position)
    local current = actor.CenterPosition
    return current.X == position.X and current.Y == position.Y and current.Z == position.Z
end

local function Order(case)
    local source, target = case.source, case.target
    case.origin, case.targetOrigin = source.CenterPosition, target.CenterPosition
    case.moved = false
    local dx = case.targetOrigin.X - case.origin.X
    local dy = case.targetOrigin.Y - case.origin.Y
    Check(dx == case.x * 32 and dy == case.y * 32, case.name .. " starts at the specified offset")
    Check(PwTest.CanOrder(source, "Attack", target), case.name .. " accepts an ordinary direct attack")

    local hits, lastHit = 0, nil
    Trigger.OnDamaged(target, function(_, attacker, damage)
        if damage <= 0 or finished then return end
        Check(attacker == source, case.name .. " damage comes from the ordered Devil")
        Check(damage == 150, case.name .. " impact deals 150 damage")
        Check(SamePosition(target, case.targetOrigin), case.name .. " target remains stationary")
        local moved = case.moved or not SamePosition(source, case.origin)
        Check(moved ~= case.admitted, case.name .. " fires from its starting position only when admitted")
        if lastHit then
            Check(DateTime.GameTime - lastHit == 82, case.name .. " consecutive impacts are 82 ticks apart")
        end
        print(string.format("OPW39_FOCUSED_HIT %s %d %d %s", case.name, DateTime.GameTime, damage, tostring(moved)))
        lastHit = DateTime.GameTime
        hits = hits + 1
    end)

    PwTest.Select(source)
    PwTest.OrderOn(source, "Attack", target)
    WaitFor(case.name .. " records ordered impacts", 140, function()
        return hits >= (case.admitted and 3 or 1)
    end)
end

WorldLoaded = function()
    cases[1].source, cases[1].target = AxialDevil, AxialRaptor
    cases[2].source, cases[2].target = DiagonalDevil, DiagonalRaptor
    cases[3].source, cases[3].target = OutsideDevil, OutsideRaptor
    Later(2, function()
        for _, case in ipairs(cases) do Order(case) end
    end)
    FinishWhenDone("OPW39_DEVIL_DIAGONAL_RANGE_FOCUSED", 150)
end

Tick = function()
    if not finished then
        for _, case in ipairs(cases) do
            if case.origin then
                case.moved = case.moved or not SamePosition(case.source, case.origin)
            end
        end
    end
    tickTests()
end
