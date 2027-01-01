-- Test: lifecycle. Meat drops, yield, sprite thresholds, rot, pickup/eating, healing modes, wild respawn,
-- bodies/death animation timing, graveyard and Resurrect, illusion death. Source values: OPW-47i db/types.json,
-- OPW-47j .chr decode, OPW-47n Resurrect record, and Pw.exe 0x462ea6/0x4630b3/0x46089a/0x460ac0/0x475104/0x479397.
local BaseCheck, BaseWaitFor = Check, WaitFor

local function Check(ok, message) BaseCheck(ok, "Lifecycle: " .. message) end
local function WaitFor(message, timeout, cond, andThen)
    BaseWaitFor("Lifecycle: " .. message, timeout, cond, andThen)
end

local function At(x, y) return CPos.New(x, y) end
local function Gone(a) return a.IsDead or not a.IsInWorld end

local function MeatNear(cell, radius, amount)
    for _, a in ipairs(Map.ActorsInCircle(Map.CenterOfCell(cell), WDist.FromCells(radius))) do
        local m = PwTest.MeatAmount(a)
        if m > 0 and (amount == nil or m == amount) then return a end
    end
end

local function Live(players, kind)
    local list = { }
    for _, a in ipairs(players) do
        for _, actor in ipairs(a.GetActorsByType(kind)) do
            if not actor.IsDead and actor.IsInWorld then list[#list + 1] = actor end
        end
    end
    return list
end

local function FirstLive(player, kind, cell)
    for _, a in ipairs(player.GetActorsByType(kind)) do
        if not a.IsDead and a.IsInWorld and (cell == nil or a.Location == cell) then return a end
    end
end

-- 1. Meat yield, thresholds, rot, pickup and eating; healing modes.
local function FoodAndHealing()
    local me, creeps = Player.GetPlayer("Multi0"), Player.GetPlayer("Creeps")

    -- Campaign placement carried meat (OBC +0x2c, AssetInstaller/Campaign.cs PwMeatAmount).
    local loaded = Map.NamedActor("LoadedMeatPowerman")
    Check(loaded ~= nil and PwTest.CarriedMeat(loaded) == 25,
        "a placed unit starts with its campaign meat (25): " .. tostring(loaded and PwTest.CarriedMeat(loaded)))

    -- Kill drop: cost + random remainder 0..cost/4-1 (Galimimus cost 40 -> 40..49), Food small.
    local prey = Actor.Create("wild-galimimus", true, { Owner = creeps, Location = At(8, 66) })
    prey.Kill()
    WaitFor("a killed Galimimus leaves meat on its cell", 20, function()
        return MeatNear(At(8, 66), 1) ~= nil
    end, function(ok)
        if not ok then return end
        local meat = MeatNear(At(8, 66), 1)
        local amount = PwTest.MeatAmount(meat)
        Check(amount >= 40 and amount <= 49, "meat is 40 + 0..9 (got " .. amount .. ")")
        Check(meat.Type == "meat-small", "meat <= 500 uses Food small (" .. meat.Type .. ")")
    end)

    -- Food sprite thresholds: <=500 small, <=1000 middle, <=2500 large, above big (0x462eef).
    local drops = {
        { At(12, 68), 500, "meat-small" },
        { At(14, 68), 501, "meat-middle" },
        { At(16, 68), 1000, "meat-middle" },
        { At(18, 68), 1001, "meat-large" },
        { At(20, 68), 2500, "meat-large" },
        { At(22, 68), 2501, "meat-big" },
    }
    for _, d in ipairs(drops) do PwTest.SpawnMeat(d[1], d[2]) end
    Later(2, function()
        for _, d in ipairs(drops) do
            local m = MeatNear(d[1], 1, d[2])
            Check(m ~= nil and m.Type == d[3],
                "amount " .. d[2] .. " uses " .. d[3] .. " (" .. (m and m.Type or "missing") .. ")")
        end
    end)

    -- Rot: an amount-1 piece disappears on a global 32-original-tick pulse (0x462a30).
    local rotMeat = Actor.Create("meat-small", true, { Owner = creeps, Location = At(25, 75) })
    WaitFor("amount-1 meat rots away", 40, function() return Gone(rotMeat) end, function(ok)
        if ok then
            Check(Now() % 32 == 0, "meat rotted on a global 32-tick pulse (tick " .. Now() .. ")")
        end
    end)

    -- Pickup takes all of the item; a hurt unit eats 1 meat per 8-tick pulse for 1 HP (0x46089a).
    local eater = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(10, 72) })
    Later(2, function()
        eater.Health = eater.MaxHealth - 10
        PwTest.SpawnMeat(At(10, 72), 20)
        Later(2, function()
            local meat = MeatNear(At(10, 72), 1, 20)
            Check(meat ~= nil, "the pickup meat exists")
            if meat == nil then return end
            PwTest.OrderOn(eater, "PwPickUpMeat", meat)
            WaitFor("the unit on the meat's cell takes all 20", 20, function()
                return PwTest.CarriedMeat(eater) == 20
            end, function(ok)
                if not ok then return end
                local h0 = eater.Health
                WaitFor("eating heals 1 HP on a global 8-tick pulse", 25, function()
                    return eater.Health > h0
                end, function(ok2)
                    if not ok2 then return end
                    local t1 = Now()
                    local h1 = eater.Health
                    Check(h1 == h0 + 1, "one portion heals 1 HP (" .. h0 .. " -> " .. h1 .. ")")
                    Check(t1 % 8 == 0, "eating falls on a global 8-tick pulse (" .. t1 .. ")")
                    WaitFor("the next portion is 8 ticks later", 25, function()
                        return eater.Health > h1
                    end, function(ok3)
                        if not ok3 then return end
                        Check(eater.Health == h1 + 1 and Now() - t1 == 8,
                            "next portion 8 ticks later (" .. (Now() - t1) .. ")")
                        Check(PwTest.CarriedMeat(eater) == 18, "two portions ate 2 meat (" .. PwTest.CarriedMeat(eater) .. ")")
                    end)
                end)
            end)
        end)
    end)

    -- Full health does not consume meat.
    local full = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(14, 72) })
    PwTest.SetMeat(full, 5)
    Later(20, function()
        Check(PwTest.CarriedMeat(full) == 5, "a full unit keeps its meat (" .. PwTest.CarriedMeat(full) .. ")")
    end)

    -- Machines (0x1c8 = 0) do not heal, eat or pick up meat.
    local machine = Actor.Create("primitive-bowmachine", true, { Owner = me, Location = At(18, 72) })
    machine.Health = machine.MaxHealth - 10
    local machineHealth = machine.Health
    PwTest.SpawnMeat(At(18, 72), 10)
    Later(2, function()
        local m = MeatNear(At(18, 72), 1, 10)
        Check(m ~= nil and not PwTest.CanOrder(machine, "PwPickUpMeat", m), "a machine can't order a meat pickup")
    end)
    Later(100, function()
        Check(machine.Health == machineHealth, "a machine doesn't heal (" .. machine.Health .. ")")
        Check(PwTest.CarriedMeat(machine) == -1, "a machine has no meat store")
    end)

    -- Tiles with 0x1c8 = 0: Kalma, EggThrower, Aliens do not heal or carry meat.
    local kalma = Actor.Create("primitive-kalma", true, { Owner = me, Location = At(22, 72) })
    local egg = Actor.Create("tyrano-eggthrower", true, { Owner = me, Location = At(26, 72) })
    -- Keep the predator Alien away from the armed units so combat cannot change its health.
    local alien = Actor.Create("wild-alien1", true, { Owner = creeps, Location = At(84, 70) })
    kalma.Health, egg.Health, alien.Health = kalma.MaxHealth - 10, egg.MaxHealth - 10, alien.MaxHealth - 10
    local kh, eh, ah = kalma.Health, egg.Health, alien.Health
    Later(100, function()
        Check(PwTest.CarriedMeat(kalma) == -1 and kalma.Health == kh, "Kalma has no healing or meat")
        Check(PwTest.CarriedMeat(egg) == -1 and egg.Health == eh, "EggThrower has no healing or meat")
        Check(PwTest.CarriedMeat(alien) == -1 and alien.Health == ah,
            "Alien1 has no healing or meat (health " .. ah .. " -> " .. alien.Health .. ", store "
            .. PwTest.CarriedMeat(alien) .. ")")
    end)

    -- ElfRing has 0x1c8 = 1, 0x1cc = 1: heals by eating meat (restored trait).
    local ring = Actor.Create("elf-elfring", true, { Owner = me, Location = At(32, 74) })
    ring.Health = ring.MaxHealth - 5
    Check(PwTest.CarriedMeat(ring) == 0, "the ElfRing carries meat")
    PwTest.SetMeat(ring, 5)
    local rh = ring.Health
    WaitFor("the ElfRing eats meat and heals", 25, function() return ring.Health > rh end, function(ok)
        if ok then Check(Now() % 8 == 0, "ElfRing eating is on the 8-tick pulse (" .. Now() .. ")") end
    end)

    -- 0x1cc = 0 units heal 1 HP every 32 ticks without meat: wild, Tyrano, AngelElf, Warlock, Deatheye, Zombie2.
    local regen = {
        { Actor.Create("wild-stegosaurus", true, { Owner = creeps, Location = At(8, 78) }), true },
        { Actor.Create("tyrano-velocis", true, { Owner = me, Location = At(12, 78) }) },
        { Actor.Create("elf-angelelf", true, { Owner = me, Location = At(16, 78) }) },
        { Actor.Create("demon-warlock", true, { Owner = me, Location = At(20, 78) }) },
        { Actor.Create("demon-deatheye", true, { Owner = me, Location = At(24, 78) }) },
        { Actor.Create("demon-risezombie2", true, { Owner = me, Location = At(28, 78) }) },
    }
    local hurts = { }
    for i, r in ipairs(regen) do
        r[1].Health = r[1].MaxHealth - 5
        hurts[i] = r[1].Health
    end
    WaitFor("wild passive regeneration heals 1 HP on a 32-tick pulse", 40, function()
        return regen[1][1].Health > hurts[1]
    end, function(ok)
        if not ok then return end
        local t1, h1 = Now(), regen[1][1].Health
        Check(h1 == hurts[1] + 1, "passive regeneration heals 1 HP (" .. hurts[1] .. " -> " .. h1 .. ")")
        Check(t1 % 32 == 0, "passive regeneration is on the 32-tick pulse (" .. t1 .. ")")
        WaitFor("the next passive heal is 32 ticks later", 40, function()
            return regen[1][1].Health > h1
        end, function(ok2)
            if ok2 then Check(Now() - t1 == 32 and regen[1][1].Health == h1 + 1, "32-tick passive cadence") end
        end)
    end)
    Later(110, function()
        for i, r in ipairs(regen) do
            Check(r[1].Health > hurts[i], "0x1cc=0 unit heals on its own: " .. r[1].Type .. " (" .. hurts[i] .. " -> " .. r[1].Health .. ")")
        end
    end)

    -- Building with 0x1c8 = 1 heals 1 HP every 64 original ticks (0x456c51); DeathDen was missing before.
    local den = Actor.Create("demon-deathden", true, { Owner = me, Location = At(70, 20) })
    Later(2, function()
        den.Health = den.MaxHealth - 5
        local dh = den.Health
        WaitFor("a building with 0x1c8 heals on the 64-tick building pulse", 70, function()
            return den.Health > dh
        end, function(ok)
            if not ok then return end
            local t1, h1 = Now(), den.Health
            Check(h1 == dh + 1, "building heals 1 HP (" .. dh .. " -> " .. h1 .. ")")
            Check(t1 % 64 == 0, "building regeneration is on the 64-tick pulse (" .. t1 .. ")")
            WaitFor("the next building heal is 64 ticks later", 70, function()
                return den.Health > h1
            end, function(ok2)
                if ok2 then Check(Now() - t1 == 64 and den.Health == h1 + 1, "64-tick building cadence") end
            end)
        end)
    end)
end

-- 2. Wild respawn: exact original delay (fall 10 + body 320 + wait 960 = 1290), home cell, owner, full HP,
-- carried meat from 0x460b7e, and Resurrect cancelling the respawn.
local function WildRespawn()
    local me, creeps = Player.GetPlayer("Multi0"), Player.GetPlayer("Creeps")

    local home = At(55, 65)
    local moved = At(60, 65)
    local prey = Actor.Create("wild-galimimus", true, { Owner = creeps, Location = home })
    Later(2, function()
        prey.Move(moved)
        WaitFor("the Galimimus walks away from its home cell", 200, function()
            return prey.Location == moved or prey.IsDead
        end, function(ok)
            if not ok then return end
            local killTick = Now()
            prey.Kill()
            WaitFor("the Galimimus comes back home after 1290 ticks", 1400, function()
                local a = FirstLive(creeps, "wild-galimimus", home)
                return a ~= nil
            end, function(back)
                if not back then return end
                local elapsed = Now() - killTick
                local respawned = FirstLive(creeps, "wild-galimimus", home)
                Check(elapsed >= 1288 and elapsed <= 1292, "respawn delay is 1290 ticks (" .. elapsed .. ")")
                Check(respawned ~= nil and respawned.Location == home, "it stands on its first cell")
                Check(respawned.Owner == creeps, "respawned wild belongs to Creeps")
                Check(respawned.Health == respawned.MaxHealth, "respawned whole (" .. respawned.Health .. "/" .. respawned.MaxHealth .. ")")
                Check(PwTest.CarriedMeat(respawned) == 40, "0x460b7e gives the respawned creature its cost in meat ("
                    .. tostring(PwTest.CarriedMeat(respawned)) .. ")")
                local hurt = respawned.Health - 5
                respawned.Health = hurt
                WaitFor("the respawned creature eats its stored meat while hurt", 25, function()
                    return respawned.Health > hurt
                end)
            end)
        end)
    end)

    -- Resurrect takes a wild creature out of the dead for good (0x479402 Cancel).
    local home2 = At(68, 68)
    local caster = Actor.Create("elf-angelelf", true, { Owner = me, Location = At(63, 68) })
    caster.Stance = "HoldFire"
    local prey2 = Actor.Create("wild-galimimus", true, { Owner = creeps, Location = home2 })
    Later(2, function()
        local killTick = Now()
        prey2.Kill()
        Later(5, function()
            PwTest.CastAt(caster, "resurrect", home2)
            WaitFor("Resurrect raises the wild creature to the caster's player", 80, function()
                return FirstLive(me, "wild-galimimus") ~= nil
            end, function(raised)
                if not raised then return end
                Check(FirstLive(me, "wild-galimimus").Location == home2, "raised at its body cell")
                local untilTick = killTick + 1350
                WaitFor("the raised wild does not respawn as Creeps", 1400, function()
                    return Now() >= untilTick
                end, function()
                    Check(FirstLive(creeps, "wild-galimimus", home2) == nil,
                        "the resurrected wild does not also respawn at its old home")
                    Check(FirstLive(me, "wild-galimimus") ~= nil, "the raised wild stays the caster's")
                end)
            end)
        end)
    end)
end

-- 3. Death bodies: .chr 0x13d0 body time (320/480/0), die animation length, graveyard, illusion, Resurrect.
local function BodiesAndResurrect()
    local me, enemy, creeps = Player.GetPlayer("Multi0"), Player.GetPlayer("Enemy"), Player.GetPlayer("Creeps")

    -- Ground living unit: Soldier die 14 + lie 320 = 334 ticks; body is still open at 300 and gone by 340.
    local soldierCell = At(12, 40)
    local soldier = Actor.Create("primitive-soldier", true, { Owner = enemy, Location = soldierCell })
    local soldierKill
    Later(2, function()
        soldierKill = Now()
        soldier.Kill()
        WaitFor("a dead Soldier enters the graveyard", 10, function()
            return PwTest.Bodies(me, soldierCell) == 1
        end, function(ok)
            if not ok then return end
            Later(300, function()
                Check(PwTest.Bodies(me, soldierCell) == 1, "the body still lies at 300 ticks (not doubled)")
                WaitFor("the Soldier's body is gone after die 14 + 320", 80, function()
                    return PwTest.Bodies(me, soldierCell) == 0
                end, function(gone)
                    if gone then
                        local elapsed = Now() - soldierKill
                        Check(elapsed >= 330 and elapsed <= 338, "body expires at 334 ticks (" .. elapsed .. ")")
                    end
                end)
            end)
        end)
    end)

    -- Flyer/body 0: Pteranodon vanishes after its 6 die frames and is not raisable after that.
    local pteraCell = At(18, 40)
    local ptera = Actor.Create("wild-pteranodon", true, { Owner = creeps, Location = pteraCell })
    local pteraKill
    Later(2, function()
        pteraKill = Now()
        ptera.Kill()
        WaitFor("the fallen Pteranodon is open while falling", 8, function()
            return PwTest.Bodies(me, pteraCell) == 1
        end)
        WaitFor("the Pteranodon vanishes after its 6 die frames (0x13d0 = 0)", 30, function()
            return PwTest.Bodies(me, pteraCell) == 0
        end, function(gone)
            if gone then
                local elapsed = Now() - pteraKill
                Check(elapsed >= 5 and elapsed <= 9, "flyer body lasts its 6 die ticks (" .. elapsed .. ")")
            end
        end)
    end)

    -- BowMachine body 0 (die 16), no body after falling.
    local bowCell = At(24, 40)
    local bow = Actor.Create("primitive-bowmachine", true, { Owner = enemy, Location = bowCell })
    local bowKill
    Later(2, function()
        bowKill = Now()
        bow.Kill()
        WaitFor("the BowMachine body vanishes after die 16", 35, function()
            return PwTest.Bodies(me, bowCell) == 0
        end, function(gone)
            if gone then
                local elapsed = Now() - bowKill
                Check(elapsed >= 14 and elapsed <= 19, "BowMachine body lasts 16 ticks (" .. elapsed .. ")")
            end
        end)
    end)

    -- Hover Rhamphos body 0 (die 6); hovering Warlock body 320 (die 8) still lies at 150 ticks.
    local rhamCell = At(30, 40)
    local rham = Actor.Create("tyrano-rhamphos", true, { Owner = enemy, Location = rhamCell })
    local rhamKill
    Later(2, function()
        rhamKill = Now()
        rham.Kill()
        WaitFor("the hovering Rhamphos vanishes after its 6 die frames", 30, function()
            return PwTest.Bodies(me, rhamCell) == 0
        end, function(gone)
            if gone then
                local elapsed = Now() - rhamKill
                Check(elapsed >= 5 and elapsed <= 9, "Rhamphos body lasts 6 die ticks (" .. elapsed .. ")")
            end
        end)
    end)
    local lockCell = At(36, 40)
    local lock = Actor.Create("demon-warlock", true, { Owner = enemy, Location = lockCell })
    lock.Stance = "HoldFire"
    Later(2, function()
        lock.Kill()
        Later(150, function()
            Check(PwTest.Bodies(me, lockCell) == 1, "the hovering Warlock still has a body at 150 ticks (320)")
        end)
    end)

    -- Illusion (Fake copy) leaves no body or grave.
    local unicorn = Actor.Create("elf-unicorn", true, { Owner = me, Location = At(44, 40) })
    unicorn.Stance = "HoldFire"
    local model = Actor.Create("primitive-knight", true, { Owner = enemy, Location = At(46, 40) })
    model.Stance = "HoldFire"
    Later(2, function()
        PwTest.CompleteUpgrade(me, "elf-upgrade-fake-unicorn-1")
        WaitFor("the Unicorn has 80 mana for Fake", 40, function() return PwTest.Mana(unicorn) >= 80 end, function(ready)
            if not ready then return end
            PwTest.CastOn(unicorn, "fake", model)
            WaitFor("Fake makes a copy of the Knight", 80, function()
                return FirstLive(me, "primitive-knight") ~= nil
            end, function(ok)
                if not ok then return end
                local copy = FirstLive(me, "primitive-knight")
                local copyCell = copy.Location
                copy.Kill()
                Later(2, function()
                    Check(PwTest.Bodies(me, copyCell) == 0, "a Fake copy leaves no body/grave")
                    Check(not model.IsDead, "the real Knight is untouched")
                end)
            end)
        end)
    end)

    -- Resurrect: collision rectangle hit test (RedElf -12,-33,28,49), 80 mana, level/experience, position.
    local caster = Actor.Create("elf-angelelf", true, { Owner = me, Location = At(14, 46) })
    caster.Stance = "HoldFire"
    local targetCell = At(18, 46)
    local target = Actor.Create("elf-redelf", true, { Owner = enemy, Location = targetCell })
    target.Stance = "HoldFire"
    PwTest.GiveLevels(target, 2)
    PwTest.GiveExperience(target, 3)
    Later(2, function()
        target.Kill()
        WaitFor("the enemy RedElf body is open", 10, function()
            return PwTest.Bodies(me, targetCell) == 1
        end, function(ok)
            if not ok then return end
            local before = PwTest.Mana(caster)
            -- dy = -25 px is inside [top -33, bottom +16] and outside the old 20 px circle.
            PwTest.CastAtPixel(caster, "resurrect", targetCell, 0, -25)
            WaitFor("Resurrect hits inside the .chr 0x360 collision rectangle beyond 20 px", 120, function()
                return FirstLive(me, "elf-redelf", targetCell) ~= nil
            end, function(raised)
                if not raised then return end
                local risen = FirstLive(me, "elf-redelf", targetCell)
                Check(risen.Health == math.floor(risen.MaxHealth / 2), "raised at half health (" .. risen.Health .. "/" .. risen.MaxHealth .. ")")
                Check(PwTest.Mana(risen) == math.floor(PwTest.MaxMana(risen) / 2), "with half its mana (" .. PwTest.Mana(risen) .. ")")
                Check(risen.Owner == me, "the caster's own")
                Check(PwTest.Level(risen) == 2 and PwTest.Experience(risen) == 3,
                    "level and experience kept (" .. PwTest.Level(risen) .. ", " .. PwTest.Experience(risen) .. ")")
                local spent = before - PwTest.Mana(caster)
                Check(spent >= 78 and spent <= 85, "Resurrect cost its record's 80 mana (spent " .. spent .. ")")
            end)
        end)
    end)

    -- A click outside the collision rectangle (dx = 17 > right 16) misses, even though 17 < 20 px.
    local missCaster = Actor.Create("elf-angelelf", true, { Owner = me, Location = At(14, 42) })
    missCaster.Stance = "HoldFire"
    local missCell = At(24, 46)
    local miss = Actor.Create("elf-redelf", true, { Owner = enemy, Location = missCell })
    miss.Stance = "HoldFire"
    Later(2, function()
        miss.Kill()
        WaitFor("the second RedElf body is open", 10, function()
            return PwTest.Bodies(me, missCell) == 1
        end, function(ok)
            if not ok then return end
            local before = PwTest.Mana(missCaster)
            PwTest.CastAtPixel(missCaster, "resurrect", missCell, 17, 0)
            Later(30, function()
                Check(FirstLive(me, "elf-redelf", missCell) == nil, "a click outside 0x360 does not raise it")
                Check(PwTest.Mana(missCaster) >= before, "a miss costs no mana (" .. PwTest.Mana(missCaster) .. ")")
            end)
        end)
    end)
end

WorldLoaded = function()
    -- OBI Food has one portion regardless of sprite. Disposal runs at the end of W64.
    local small, large = Map.NamedActor("StaticSmall"), Map.NamedActor("StaticLarge")
    WaitFor("both static Food sprites keep their portion through W63", 33, function()
        return DateTime.GameTime == 63 and small.IsInWorld and large.IsInWorld
            and PwTest.MeatAmount(small) == 1 and PwTest.MeatAmount(large) == 1
    end)
    WaitFor("the first pulse removes both static portions by W65", 34, function()
        return DateTime.GameTime == 65 and not small.IsInWorld and not large.IsInWorld
    end)
    Later(5, FoodAndHealing)
    Later(5, WildRespawn)
    Later(5, BodiesAndResurrect)
    FinishWhenDone("LIFECYCLE", 4500)
end
