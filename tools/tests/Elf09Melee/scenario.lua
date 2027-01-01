local fighter, first, blocked, fallback

local function Spawn(name, owner, x, y)
    local a = Actor.Create(name, true, { Owner = Player.GetPlayer(owner), Location = CPos.New(x, y) })
    a.Stance = "HoldFire"
    return a
end

WorldLoaded = function()
    fighter = Spawn("elf-ranger", "Primitive", 50, 20)
    first = Spawn("elf-ranger", "Elf", 50, 18)
end

Tick = function()
    local t = DateTime.GameTime
    if t == 1 then fighter.Stance = "AttackAnything" end
    if t == 8 then
        blocked = Spawn("primitive-buildman", "Elf", 50, 22)
        fallback = Spawn("primitive-buildman", "Elf", 46, 20)
        for x = 49, 51 do
            for y = 21, 23 do
                if x ~= 50 or y ~= 22 then Spawn("primitive-powerman", "Neutral", x, y) end
            end
        end
    end
    if t == 10 then first.Destroy() end
    if t == 100 then
        if fallback.Health < fallback.MaxHealth and blocked.Health == blocked.MaxHealth then
            Test.Pass("The Ranger hit the fallback and left the surrounded worker unharmed.")
        else
            Test.Fail("Expected damage only on the fallback worker.")
        end
    end
end
