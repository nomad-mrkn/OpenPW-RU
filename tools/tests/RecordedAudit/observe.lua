local priorTick = Tick
local watch = {
    ["primitive-01"] = {54,20,19,36,34,40,26,22,39},
    ["demon-01"] = {111,107,112,106,110,105,33,63,89,97,57,58,101,2,17,28,32},
    ["tyrano-01"] = {27,57,58,75,76,32,33,39,41,87,88,37,38,40,89}
}
local last = {}
local position = {}
function Tick()
    priorTick()
    local tick = DateTime.GameTime
    for _, id in ipairs(watch[PwCampaign.MissionId]) do
        local a = Map.NamedActor("Unit" .. id)
        local hp = 0
        if a and not a.IsDead and a.IsInWorld then hp = a.Health end
        if hp > 0 and tick <= 350 then
            local p = a.CenterPosition
            local xy = p.X .. " " .. p.Y
            if position[id] ~= xy then
                print("POS " .. tick .. " " .. id .. " " .. xy)
                position[id] = xy
            end
        end
        if hp ~= last[id] then
            print("OBS " .. tick .. " " .. id .. " " .. hp)
            last[id] = hp
        end
    end
end
