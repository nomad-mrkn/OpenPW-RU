-- Test: Wildlife. Merged from wild-test, hunting-test, meat-test, share-meat-test (research/tools/merge_tests.py): each is a section of
-- this map, 54 cells from the next, with its own players; At(x, y) is a cell of the section. A
-- section's checks carry its name.
local BaseCheck, BaseWaitFor, BaseFinish = Check, WaitFor, FinishWhenDone
local Sections, Deadline = { }, 0

-- wild-test
do
    local function At(x, y) return CPos.New(x + 0, y + 0) end
    local function Check(ok, message) return BaseCheck(ok, "Wild: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Wild: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local Flee, Flyer, Grazer, Predator, WorldLoaded, creeps, me
    -- Wild creatures. The local player (Multi0) is Primitive; the creatures belong to Creeps.
    -- 1. A plant-eater wanders around where it was placed and never fights.
    -- 2. A predator attacks player units within 3 cells, leaves the others alone, and fights back when attacked; a
    --    player's Soldier 4 cells from a predator attacks it on its own.
    -- 3. A flyer wanders too, and melee can't reach it.
    -- 4. A plant-eater that is hit runs off.
    WorldLoaded = function()
        me = Player.GetPlayer("Wild")
        creeps = Player.GetPlayer("Creeps")

        Later(5, Grazer)
        Later(5, Predator)
        Later(5, Flyer)
        Later(5, Flee)
        FinishWhenDone("WILD", 3000)
    end

    Grazer = function()
        local start = At(6, 26)
        local grazer = Actor.Create("wild-galimimus", true, { Owner = creeps, Location = start })
        local worker = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(7, 26) })
        WaitFor("a plant-eater wanders", 1500, function() return grazer.Location ~= start end, function()
            Check((grazer.Location - start).Length <= 6, "a plant-eater stays near where it was placed")
        end)
        Later(600, function() Check(worker.Health == worker.MaxHealth, "a plant-eater doesn't attack") end)
    end

    Predator = function()
        local raptor = Actor.Create("wild-velociraptor", true, { Owner = creeps, Location = At(16, 16) })
        local near = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(18, 16) })
        local far = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(16, 28) })
        WaitFor("a predator attacks a unit that comes close", 300, function() return near.IsDead or near.Health < near.MaxHealth end)
        Later(300, function() Check(not far.IsDead and far.Health == far.MaxHealth, "a predator leaves units further away alone") end)

        local tough = Actor.Create("wild-triceratops", true, { Owner = creeps, Location = At(27, 20) })
        Later(5, function()
            local fighter = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(27, 27) })
            fighter.Attack(tough)
            WaitFor("a predator fights back when attacked from afar", 900, function()
                return fighter.IsDead or fighter.Health < fighter.MaxHealth
            end)
        end)

        local prey = Actor.Create("wild-velociraptor", true, { Owner = creeps, Location = At(44, 44) })
        local guard = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(44, 48) })
        WaitFor("a player's unit attacks a nearby predator on its own", 300, function()
            return prey.IsDead or prey.Health < prey.MaxHealth
        end)
    end

    Flyer = function()
        local start = At(26, 6)
        local flyer = Actor.Create("wild-pteranodon", true, { Owner = creeps, Location = start })
        WaitFor("a flyer wanders", 1500, function() return flyer.Location ~= start end, function()
            local fighter = Actor.Create("primitive-powerman", true, { Owner = me, Location = flyer.Location })
            fighter.Attack(flyer)
            Later(300, function() Check(flyer.Health == flyer.MaxHealth, "melee can't reach a flyer") end)
        end)
    end

    Flee = function()
        local start = At(10, 6)
        local grazer = Actor.Create("wild-protoceratops", true, { Owner = creeps, Location = start })
        local hunter = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(10, 12) })
        Later(2, function() hunter.Attack(grazer) end)
        WaitFor("a hit plant-eater runs off", 400, function()
            return grazer.IsDead or (grazer.Health < grazer.MaxHealth and grazer.Location ~= start)
        end)

        -- A flyer runs off too: hovering, it is never idle (the engine's FlyIdle), which the check used to require.
        -- It also wanders on its own, so it must still be where it started when first hit, and away soon after.
        local flyStart = At(40, 6)
        local flyer = Actor.Create("wild-pteranodon", true, { Owner = creeps, Location = flyStart })
        local archer = Actor.Create("primitive-soldier", true, { Owner = me, Location = At(40, 12) })
        Later(2, function() archer.Attack(flyer) end)
        WaitFor("a soldier hits a flyer", 400, function() return flyer.IsDead or flyer.Health < flyer.MaxHealth end, function(ok)
            if not ok or flyer.IsDead then return end
            Check(flyer.Location == flyStart, "the flyer was still where it started when hit (" .. flyer.Location.X .. "," .. flyer.Location.Y .. ")")
            WaitFor("a hit flyer runs off", 100, function() return flyer.IsDead or flyer.Location ~= flyStart end)
        end)
    end
    Sections[#Sections + 1] = WorldLoaded
end

-- hunting-test
do
    local function At(x, y) return CPos.New(x + 54, y + 0) end
    local function Check(ok, message) return BaseCheck(ok, "Hunting: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Hunting: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local Together, WorldLoaded, brawler, brawlerStart, deaths, farGrazer, flyer, grazer, hunter, me, raptor, spareGrazer
    -- Hunting (PwHunter, the Hunt toggle). A new design, not the original's.
    -- 1. A hunting Knight goes for the wild creatures around it, the aggressive one first: the Velociraptor (6 cells away)
    --    dies before the Galimimus (2 cells away).
    -- 2. It picks up their meat.
    -- 3. A Galimimus outside its radius is left alone, and so is one beside a Knight whose hunting is off.
    -- 4. A unit only hunts what it can strike: a hunting Powerman (melee) leaves a flying Pteranodon alone.
    -- 5. Two hunters can hunt the same creature together: both strike a Stegosaurus beside them.
    -- 6. A player's attack order turns hunting off: one of those hunters, ordered onto a creature, stops hunting.
    WorldLoaded = function()
        me = Player.GetPlayer("Hunting")
        hunter = Map.NamedActor("HuntingHunter")
        grazer = Map.NamedActor("HuntingGrazer")
        raptor = Map.NamedActor("HuntingRaptor")
        farGrazer = Map.NamedActor("HuntingFarGrazer")
        spareGrazer = Map.NamedActor("HuntingSpareGrazer")
        brawler = Map.NamedActor("HuntingBrawler")
        flyer = Map.NamedActor("HuntingFlyer")
        brawlerStart = brawler.Location

        deaths = { }
        for _, a in ipairs({ grazer, raptor }) do
            Trigger.OnKilled(a, function(self, killer)
                deaths[#deaths + 1] = self.Type
                if killer ~= hunter then print("note: " .. self.Type .. " killed by " .. (killer and killer.Type or "nothing")) end
            end)
        end

        Later(2, function()
            Check(not PwTest.Hunting(hunter), "hunting is off at first")
            PwTest.Hunt(hunter, true)
            PwTest.Hunt(brawler, true)
            WaitFor("the Hunt order turns it on", 20, function() return PwTest.Hunting(hunter) end)
        end)

        WaitFor("the hunter kills both creatures around it", 3000, function() return raptor.IsDead and grazer.IsDead end, function(ok)
            if not ok then return end
            Check(deaths[1] == "wild-velociraptor", "the aggressive Velociraptor first (" .. table.concat(deaths, ", ") .. ")")
            -- Checked now: the Galimimus comes back 1290 ticks after it dies (PwRespawns), and the Powerman may hunt it.
            Check(flyer.Health == flyer.MaxHealth, "the hunting Powerman leaves the flying Pteranodon alone")
            Check((brawler.Location - brawlerStart).Length <= 3, "the Powerman doesn't chase what it can't strike")
            WaitFor("the hunter picks up their meat", 1500, function() return PwTest.CarriedMeat(hunter) > 0 end, function()
                Check(not farGrazer.IsDead, "a Galimimus outside its radius is left alone")
                Check(not spareGrazer.IsDead and spareGrazer.Health == spareGrazer.MaxHealth, "a Knight that isn't hunting leaves the Galimimus beside it alone")
            end)
        end)
        Later(2, Together)
        FinishWhenDone("HUNTING", 5000)
    end

    Together = function()
        -- A slow Stegosaurus (it doesn't run far and lead them to the others' creatures) beside two hunting Powermen,
        -- far below the rest: a fight moves it around, and higher up it could come within the hunting Powerman's
        -- radius (step 4).
        local prey = Actor.Create("wild-stegosaurus", true, { Owner = Player.GetPlayer("Creeps"), Location = At(26, 38) })
        local a = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(24, 38) })
        local b = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(28, 38) })
        local struck = { }
        Trigger.OnDamaged(prey, function(_, attacker)
            if attacker == a then struck.a = true elseif attacker == b then struck.b = true end
        end)
        Later(2, function()
            PwTest.Hunt(a, true)
            PwTest.Hunt(b, true)
        end)
        WaitFor("two hunters kill the Stegosaurus", 2500, function() return prey.IsDead end, function(ok)
            if not ok then return end
            Check(struck.a and struck.b, "both of them struck it")
            local other = Actor.Create("wild-stegosaurus", true, { Owner = Player.GetPlayer("Creeps"), Location = At(26, 43) })
            Later(2, function()
                Check(PwTest.Hunting(a), "the hunter still hunts before it is given an order")
                PwTest.OrderOn(a, "Attack", other)
                Check(not PwTest.Hunting(a), "an attack order turns hunting off")
                Check(PwTest.Hunting(b), "the other hunter keeps hunting")
            end)
        end)
    end
    Sections[#Sections + 1] = WorldLoaded
end

-- meat-test
do
    local function At(x, y) return CPos.New(x + 0, y + 54) end
    local function Check(ok, message) return BaseCheck(ok, "Meat: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("Meat: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local Hunt, Regenerate, Rot, Unreachable, WorldLoaded, creeps, me
    -- Meat (docs/game/rules.md). A killed wild creature leaves meat worth its cost plus 0..cost/4-1 (Galimimus 40:
    -- 40-49). Living units pick it up, carry it and eat it while hurt (1 meat, 1 HP per 8 ticks); machines don't.
    -- Meat on the ground rots. Wild creatures heal on their own and come back a while after they die (here after
    -- 100 ticks).
    WorldLoaded = function()
        me = Player.GetPlayer("Meat")
        creeps = Player.GetPlayer("Creeps")

        Later(5, Hunt)
        Later(5, Rot)
        Later(5, Regenerate)
        Later(5, Unreachable)
        FinishWhenDone("MEAT", 2500)
    end

    Hunt = function()
        local prey = Actor.Create("wild-galimimus-quick", true, { Owner = creeps, Location = At(10, 10) })
        local hunter = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(10, 13) })
        local machine = Actor.Create("primitive-bowmachine", true, { Owner = me, Location = At(20, 6) })
        Later(1, function() hunter.Attack(prey) end)
        WaitFor("a hunted Galimimus dies", 600, function() return prey.IsDead end, function(ok)
            if not ok then return end
            Later(2, function()
                local meat = Map.ActorsInCircle(Map.CenterOfCell(At(16, 16)), WDist.FromCells(24), function(a) return PwTest.MeatAmount(a) > 20 end)[1]
                Check(meat ~= nil, "the Galimimus leaves meat")
                if meat == nil then return end
                local amount = PwTest.MeatAmount(meat)
                -- PwDropsMeat: its cost plus a random remainder in 0..cost/4-1 (0x462f45, 0x4694d0); it may have
                -- rotted by 1 since.
                local worth = PwTest.Rule("wild-galimimus-quick", "PwDropsMeat", "Amount")
                local quarter = math.floor(worth / 4)
                local most = worth + (quarter > 0 and quarter - 1 or 0)
                Check(amount >= worth - 1 and amount <= most,
                    "the meat is its cost plus at most cost/4-1, " .. worth .. " (" .. amount .. ")")
                Check(not PwTest.CanOrder(machine, "PwPickUpMeat", meat), "a machine can't pick up meat")
                -- The hunter, hurt, picks it up and eats it.
                hunter.Health = hunter.MaxHealth - 10
                PwTest.OrderOn(hunter, "PwPickUpMeat", meat)
                WaitFor("a hurt Powerman picks the meat up", 300, function() return meat.IsDead or not meat.IsInWorld end, function()
                    WaitFor("eating the meat heals the Powerman to full", 300, function() return hunter.Health == hunter.MaxHealth end, function()
                        Check(PwTest.CarriedMeat(hunter) > 0, "he keeps the meat he didn't need (" .. PwTest.CarriedMeat(hunter) .. ")")
                    end)
                end)
                WaitFor("the Galimimus comes back", 400, function() return #creeps.GetActorsByType("wild-galimimus-quick") >= 1 end)
            end)
        end)
    end

    Rot = function()
        -- Meat made without an amount is worth 1: it rots away within 32 ticks.
        local meat = Actor.Create("meat-small", true, { Owner = creeps, Location = At(25, 25) })
        WaitFor("meat on the ground rots away", 100, function() return meat.IsDead or not meat.IsInWorld end)
    end

    -- A kill drop at water or a cliff is moved to the first free walkable cell of an expanding square within
    -- radius 14 cells (Pw.exe 0x462b64); it is never deleted. Meat lies until picked up or rotted.
    Unreachable = function()
        local function Gone(a) return a.IsDead or not a.IsInWorld end
        -- The map has a pond at (40..42, 10..12) and a cliff at (44..45, 10..11) (tilesets/test.yaml).
        local water, cliff = At(41, 11), At(44, 10)
        Check(Map.TerrainType(water) == "Water" and Map.TerrainType(cliff) == "Cliff", "the map has water and a cliff")

        local open = Actor.Create("meat-small", true, { Owner = creeps, Location = At(30, 30) })
        PwTest.SetMeatAmount(open, 500)
        PwTest.SpawnMeat(water, 500)
        PwTest.SpawnMeat(cliff, 500)
        Later(2, function()
            Check(not Gone(open), "meat on open ground stays")
            local function OnLand(origin)
                return Map.ActorsInCircle(Map.CenterOfCell(origin), WDist.FromCells(15), function(a)
                    return PwTest.MeatAmount(a) == 500 and a ~= open
                end)
            end
            for _, origin in ipairs({ water, cliff }) do
                local found = OnLand(origin)
                local onWalkable = false
                for _, m in ipairs(found) do
                    local t = Map.TerrainType(m.Location)
                    if t == "Clear" or t == "Ramp" then onWalkable = true end
                end
                Check(onWalkable, "a drop at " .. origin.X .. "," .. origin.Y .. " moves to a walkable cell")
            end
        end)
    end

    Regenerate = function()
        local beast = Actor.Create("wild-stegosaurus", true, { Owner = creeps, Location = At(26, 4) })
        Later(2, function()
            beast.Health = beast.MaxHealth - 10
            local hurt = beast.Health
            Later(100, function() Check(beast.Health > hurt, "a wild creature heals on its own") end)
        end)
    end
    Sections[#Sections + 1] = WorldLoaded
end

-- share-meat-test
do
    local function At(x, y) return CPos.New(x + 54, y + 54) end
    local function Check(ok, message) return BaseCheck(ok, "ShareMeat: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("ShareMeat: " .. message, timeout, cond, andThen) end
    local function FinishWhenDone(_, deadline) Deadline = math.max(Deadline, deadline) end
    local WorldLoaded, carrier, leaver, machine, machineStart, second, third, total
    -- Share meat (the command panel's button, order PwShareMeat). A Powerman carrying 100 meat, two units without any, a
    -- Bowmachine (a machine: it eats no meat) and one more Powerman are told to share.
    -- 1. The meat eaters meet: they end up next to each other.
    -- 2. The meat is split evenly, nothing lost: 100 among 3 is 34, 33, 33.
    -- 3. The Bowmachine isn't part of it, and a Powerman given another order on the way leaves the share.
    -- 4. Drop meat (the selection panel's meat icon, order PwDropMeat): that Powerman, alone where it was sent, drops the
    --    50 meat it is given: it carries none, a piece of 50 lies where it stands, and it doesn't fetch it back.
    WorldLoaded = function()
        carrier = Map.NamedActor("ShareMeatCarrier")
        second = Map.NamedActor("ShareMeatSecond")
        third = Map.NamedActor("ShareMeatThird")
        machine = Map.NamedActor("ShareMeatMachine")
        leaver = Map.NamedActor("ShareMeatLeaver")
        machineStart = machine.Location

        Later(2, function()
            PwTest.SetMeat(carrier, 100)
            PwTest.ShareMeat({ carrier, second, third, machine, leaver })
            -- Another order on the way (a player's new order replaces the current one): it leaves the share.
            Later(10, function()
                leaver.Stop()
                leaver.Move(At(2, 30))
            end)
        end)

        local sharers = { carrier, second, third }
        WaitFor("the meat is shared", 600, function()
            for _, u in ipairs(sharers) do if PwTest.CarriedMeat(u) == 0 then return false end end
            return true
        end, function(ok)
            if not ok then return end
            local meat = { }
            local total = 0
            for _, u in ipairs(sharers) do
                meat[#meat + 1] = PwTest.CarriedMeat(u)
                total = total + PwTest.CarriedMeat(u)
            end
            table.sort(meat)
            Check(total == 100 and meat[1] == 33 and meat[2] == 33 and meat[3] == 34,
                "split evenly: 33, 33, 34 (" .. table.concat(meat, ", ") .. ")")
            local together = true
            for _, u in ipairs(sharers) do
                for _, v in ipairs(sharers) do
                    if (u.Location - v.Location).Length > 6 then together = false end
                end
            end
            Check(together, "the meat eaters met before sharing")
            Check(PwTest.CarriedMeat(leaver) == 0, "the Powerman ordered away left the share")
            Check(machine.Location == machineStart, "the Bowmachine (no meat eater) stayed out of it")
        end)

        WaitFor("the Powerman sent away arrives", 800, function() return leaver.IsIdle and leaver.Location == At(2, 30) end, function(ok)
            if not ok then return end
            PwTest.SetMeat(leaver, 50)
            PwTest.DropMeat(leaver)
            local function Dropped()
                for _, a in ipairs(Map.ActorsInCircle(leaver.CenterPosition, WDist.FromCells(1))) do
                    if PwTest.MeatAmount(a) > 0 then return a end
                end
            end

            Later(2, function()
                local piece = Dropped()
                Check(PwTest.CarriedMeat(leaver) == 0, "a unit that drops its meat carries none (" .. PwTest.CarriedMeat(leaver) .. ")")
                Check(piece ~= nil and PwTest.MeatAmount(piece) == 50,
                    "its meat lies where it stands, all 50 (" .. (piece and PwTest.MeatAmount(piece) or "none") .. ")")
                -- Non-hunting units don't scan for ground items (only the Hunt branch does, 0x45d522).
                Later(70, function()
                    Check(PwTest.CarriedMeat(leaver) == 0 and Dropped() ~= nil, "it doesn't fetch the meat it dropped")
                end)
            end)
        end)
        FinishWhenDone("SHARE MEAT", 1500)
    end
    Sections[#Sections + 1] = WorldLoaded
end

local function HuntBehavior()
	local hunterOwner = Player.GetPlayer("Hunting")
	local creeps = Player.GetPlayer("Creeps")
	local function Spawn(kind, owner, x, y)
		return Actor.Create(kind, true, { Owner = owner, Location = CPos.New(x, y) })
	end

	local origin = CPos.New(39, 70)
	local soldier = Spawn("primitive-soldier", hunterOwner, origin.X, origin.Y)
	local near = Spawn("hunt-fixture-prey", creeps, 42, 70)
	local preferred = Spawn("hunt-fixture-priority-prey", creeps, 46, 74)
	Later(2, function() PwTest.Hunt(soldier, true) end)
	Trigger.OnKilled(preferred, function()
		BaseCheck(not near.IsDead and near.Health == near.MaxHealth,
			"Hunt priority wins at the inclusive 7-by-4 diagonal boundary")
	end)
	-- Each Galimimus drops 40..49. Count both pickups and allow one loss per ground piece
	-- on each global rot pulse. Carried meat no longer rots.
	local rotInterval = PwTest.Rule("meat-small", "PwMeat", "RotInterval")
	local carried, pickups, decay = 0, 0, 0
	BaseWaitFor("Hunt kills both eligible prey and carries their meat", 1400, function()
		local amount = PwTest.CarriedMeat(soldier)
		local kills = (preferred.IsDead and 1 or 0) + (near.IsDead and 1 or 0)
		if DateTime.GameTime % rotInterval == 0 then decay = decay + kills - pickups end
		if amount > carried then pickups = pickups + 1 end
		carried = amount
		return kills == 2 and pickups == 2 and carried >= 80 - decay and soldier.IsIdle
	end, function(ok)
		if not ok then return end
		local settled = soldier.Location
		Later(100, function()
			BaseCheck(soldier.Location == settled and settled ~= origin and PwTest.Hunting(soldier),
				"Hunt stays by the last pickup and remains active")
		end)
	end)

	local buildman = Spawn("primitive-buildman", hunterOwner, 50, 18)
	local destination = CPos.New(49, 18)
	local distant = Spawn("hunt-fixture-prey", creeps, 56, 18)
	Later(2, function()
		PwTest.Hunt(buildman, true)
		buildman.Move(destination)
	end)
	BaseWaitFor("ordinary Move still completes with Hunt active", 240, function()
		return buildman.Location == destination and buildman.IsIdle
	end, function(ok)
		if not ok then return end
		Later(80, function()
			BaseCheck(PwTest.Hunting(buildman) and buildman.Location == destination and distant.Health == distant.MaxHealth,
				"BuildMan leaves prey one cell beyond its Hunt radius alone")
			local meat = Spawn("meat-small", creeps, 43, 24)
			PwTest.SetMeatAmount(meat, 500)
			BaseWaitFor("Hunt picks up meat six cells away on both axes", 360, function()
				return PwTest.CarriedMeat(buildman) > 0
			end, function(pickedUp)
				if not pickedUp then return end
				PwTest.AttackMove(buildman, destination)
				BaseCheck(not PwTest.Hunting(buildman), "the executed attack-move clears Hunt")
				BaseWaitFor("attack-move still reaches the ordered cell", 360, function()
					return buildman.Location == destination and buildman.IsIdle
				end)
			end)
		end)
	end)
end

WorldLoaded = function()
	for _, start in ipairs(Sections) do start() end
	HuntBehavior()
    BaseFinish("WILDLIFE", Deadline)
end
