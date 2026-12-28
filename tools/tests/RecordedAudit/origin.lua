local baseTick = Tick
local units = {}
local function watch(id, actor)
    Trigger.OnDamaged(actor, function(victim, source, amount)
        if not source or amount <= 0 then return end
        for slot, unit in ipairs(units) do
            if source == unit then
                print("WOUND " .. DateTime.GameTime .. " " .. id .. " " .. slot .. " " .. amount)
                return
            end
        end
    end)
end
function Tick()
    baseTick()
    if DateTime.GameTime ~= 1 then return end
    for slot = 1, 200 do
        local unit = Map.NamedActor("Unit" .. slot)
        units[slot] = unit or false
        if unit and unit.IsInWorld and not unit.IsDead and unit.HasProperty("Health") then
            watch(slot, unit)
        end
    end
end
