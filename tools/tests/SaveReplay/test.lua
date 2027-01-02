WorldLoaded = function()
    local a = Player.GetPlayer("Multi0")
    local b = Player.GetPlayer("CombatFoe")
    for i, kind in ipairs({"primitive-soldier", "tyrano-eggthrower", "primitive-powerman", "primitive-powerman"}) do
        local x = i < 3 and 4 or 5
        local left = Actor.Create(kind, true, { Owner = a, Location = CPos.New(40 - x, 30 + i * 3) })
        local right = Actor.Create(kind, true, { Owner = b, Location = CPos.New(40 + x, 30 + i * 3) })
        left.Attack(right)
        right.Attack(left)
    end
end
