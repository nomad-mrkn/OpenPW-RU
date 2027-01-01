-- Unit targeting, aggro, chase, Guard/Hold and wild/Hunt/flee scenarios.
-- Controlled actor placements and sequential tick-stepped checks. Fixtures in
-- map.yaml keep the real actor's targeting traits (PwHuntPrey priority,
-- PwHunter radius, AutoTarget scan radius, weapons) but remove Wanders and
-- PwRespawns and lower HP so each scenario is deterministic and short.

local testOwner, foeOwner, creeps

local function Spawn(kind, owner, x, y)
	return Actor.Create(kind, true, { Owner = owner, Location = CPos.New(x, y) })
end

local function Cleanup(actors)
	for _, a in ipairs(actors) do
		if a and a.IsInWorld and not a.IsDead then
			a.Stop()
			a.Destroy()
		end
	end
	-- Dropped meat from a killed fixture must not leak into the next scenario.
	for _, a in ipairs(Map.ActorsInWorld) do
		if a.IsInWorld and not a.IsDead and PwTest.MeatAmount(a) >= 0 then
			a.Stop()
			a.Destroy()
		end
	end
end

local function Same(a, b)
	return a.X == b.X and a.Y == b.Y
end

local function MaxAxis(a, b)
	return math.max(math.abs(a.X - b.X), math.abs(a.Y - b.Y))
end

local function DistanceCells(a, b)
	local dx = math.abs(a.X - b.X)
	local dy = math.abs(a.Y - b.Y)
	return math.max(dx, dy) + math.floor(math.min(dx, dy) / 4)
end

local function ExpectRule(actor, trait, field, want)
	local got = PwTest.Rule(actor, trait, field)
	Check(got == want, string.format("%s %s.%s = %s (source %s)", actor, trait, field, tostring(got), tostring(want)))
end

local cases = { }
local function Case(name, fn)
	cases[#cases + 1] = { name = name, fn = fn }
end

local function RunCases()
	local index = 0
	local function Next()
		index = index + 1
		local case = cases[index]
		if not case then return end
		Later(2, function()
			print("case - " .. case.name)
			case.fn(Next)
		end)
	end
	Next()
end

-- 1. Source-derived values loaded in the effective rules.
Case("rules", function(done)
	-- PwHunter radius is CHR 0x19c in original pixels (World units = px * 32).
	ExpectRule("primitive-buildman", "PwHunter", "Radius", 192 * 32)
	ExpectRule("primitive-soldier", "PwHunter", "Radius", 256 * 32)
	ExpectRule("primitive-chief", "PwHunter", "Radius", 288 * 32)
	ExpectRule("elf-wizard", "PwHunter", "Radius", 160 * 32)
	ExpectRule("tyrano-velocis", "PwHunter", "Radius", 224 * 32)
	ExpectRule("demon-skeleton", "PwHunter", "Radius", 224 * 32)
	ExpectRule("demon-kingdemon", "PwHunter", "Radius", 320 * 32)

	-- PwHuntPrey priority is CHR 0x1c0 for the 21 kind-1 wild actors.
	local priorities = {
		{ "wild-tyranosaurus", 75 }, { "wild-triceratops", 75 }, { "wild-ceratosaurus", 75 },
		{ "wild-pachycephalosaurus", 75 }, { "wild-dilophosaurus", 75 }, { "wild-velociraptor", 75 },
		{ "wild-brachiosaurus", 100 }, { "wild-stegosaurus", 100 }, { "wild-parasaurolophus", 100 },
		{ "wild-saltasaurus", 100 }, { "wild-protoceratops", 100 }, { "wild-galimimus", 100 },
		{ "wild-psittacosaurus", 100 }, { "wild-pteranodon", 100 }, { "wild-rhamphorhynchus", 100 },
		{ "wild-plesiosaurs", 100 }, { "wild-peleneustes", 100 }, { "wild-picatyrano", 75 },
		{ "wild-alien1", 75 }, { "wild-alien2", 75 }, { "wild-alien3", 50 },
	}
	for _, p in ipairs(priorities) do
		ExpectRule(p[1], "PwHuntPrey", "Priority", p[2])
	end

	-- Plants are CHR kind 2, not Hunt prey.
	for _, plant in ipairs({ "wild-noxiousweed", "wild-poisonous", "wild-treant", "wild-demonflower" }) do
		Check(PwTest.RuleOr(plant, "PwHuntPrey", "Priority", 0) == 0, plant .. " is not PwHuntPrey")
	end

	-- CHR 0x1f8 bit 0x1: no wild creature is a detector (the old mod change removed).
	Check(PwTest.RuleOr("wild-tyranosaurus", "DetectCloaked", "Range", 0) == 0, "Tyranosaurus has no detector")
	Check(PwTest.RuleOr("wild-dilophosaurus", "DetectCloaked", "Range", 0) == 0, "Dilophosaurus has no detector")

	-- Aliens: no meat, no respawn, no flee; predator scan is 3 cells.
	ExpectRule("wild-velociraptor", "AutoTarget", "ScanRadius", 3)
	ExpectRule("wild-tyranosaurus", "Health", "HP", 3000)
	ExpectRule("wild-tyranosaurus", "PwDropsMeat", "Amount", 400)
	ExpectRule("wild-tyranosaurus", "PwRespawns", "Delay", 20196)
	ExpectRule("wild-galimimus", "PwFleeWhenHit", "Distance", 2)
	ExpectRule("wild-galimimus", "PwRespawns", "Delay", 2580)
	ExpectRule("wild-galimimus", "PwDropsMeat", "Amount", 40)
	for _, alien in ipairs({ "wild-alien1", "wild-alien2", "wild-alien3" }) do
		Check(PwTest.RuleOr(alien, "PwRespawns", "Delay", 0) == 0, alien .. " does not respawn")
		Check(PwTest.RuleOr(alien, "PwDropsMeat", "Amount", 0) == 0, alien .. " drops no meat")
		Check(PwTest.RuleOr(alien, "PwFleeWhenHit", "Distance", 0) == 0, alien .. " does not flee")
	end

	-- Plant ranges from CHR 0x1b0: Treant 224 px (7c0), the others 256 px (8c0).
	Check(PwTest.Weapon("TreantSpore", "Range") == 7 * 1024, "TreantSpore range 7 cells")
	Check(PwTest.Weapon("NoxiousWeedSpore", "Range") == 8 * 1024, "NoxiousWeedSpore range 8 cells")
	Check(PwTest.Weapon("DemonFlowerSpore", "Range") == 8 * 1024, "DemonFlowerSpore range 8 cells")
	ExpectRule("primitive-soldier", "AutoTarget", "ScanRadius", 8)
	ExpectRule("demon-kelpa", "AutoTarget", "ScanRadius", 7)
	ExpectRule("elf-wizard", "AutoTarget", "ScanRadius", 5)
	ExpectRule("primitive-bowmachine", "AutoTarget", "ScanRadius", 12)
	ExpectRule("elf-dragon", "AutoTarget", "ScanRadius", 11)
	ExpectRule("primitive-soldier", "AutoTarget", "MinimumScanTimeInterval", 6)
	ExpectRule("primitive-soldier", "AutoTarget", "MaximumScanTimeInterval", 16)
	Check(true, "source-derived rule table loaded")
	done()
end)

-- 2. Idle acquisition scan radius and relationships.
Case("idle-acquisition", function(done)
	local origin = CPos.New(20, 20)
	local own = Spawn("unit-ai-target", testOwner, 20, 21)
	local soldier = Spawn("primitive-soldier", testOwner, 20, 20)
	Later(60, function()
		Check(own.Health == own.MaxHealth, "an idle Soldier does not attack a same-owner target")
		Check(Same(soldier.Location, origin), "an idle Soldier stays still with only an own target")
		Cleanup({ soldier, own })
		Later(2, function()
			local enemy = Spawn("unit-ai-target", foeOwner, 28, 20) -- 8 cells: inside scan radius 8
			soldier = Spawn("primitive-soldier", testOwner, 20, 20)
			WaitFor("an idle Soldier acquires an enemy at exactly 8 cells", 120, function()
				return enemy.Health < enemy.MaxHealth
			end, function(ok)
				if ok then
					Check(Same(soldier.Location, origin), "it fires from its cell at 8 cells")
				end
				Cleanup({ soldier, enemy })
				Later(2, function()
					enemy = Spawn("unit-ai-target", foeOwner, 29, 20) -- 9 cells: outside scan radius 8
					soldier = Spawn("primitive-soldier", testOwner, 20, 20)
					Later(100, function()
						Check(enemy.Health == enemy.MaxHealth, "an idle Soldier ignores an enemy 9 cells away (beyond scan radius 8)")
						Check(Same(soldier.Location, origin), "it stays still when the enemy is beyond scan radius 8")
						Cleanup({ soldier, enemy })
						Later(2, done)
					end)
				end)
			end)
		end)
	end)
end)

-- 3. Retaliation on damage, and no retaliation against a friendly attacker.
Case("retaliation", function(done)
	local start = CPos.New(20, 20)
	local powerman = Spawn("primitive-powerman", testOwner, 20, 20)
	local attacker = Spawn("unit-ai-brittle-target", foeOwner, 29, 20) -- 9 cells, beyond scan radius 6
	Later(5, function()
		PwTest.Damage(powerman, 5, attacker)
	end)
	WaitFor("a damaged Powerman retaliates against an attacker 9 cells away", 300, function()
		return attacker.IsDead
	end, function(ok)
		if ok then
			Check(not Same(powerman.Location, start), "retaliation chases the out-of-scan attacker")
		end
		Cleanup({ powerman, attacker })
		Later(2, function()
			powerman = Spawn("primitive-powerman", testOwner, 20, 20)
			attacker = Spawn("unit-ai-brittle-target", testOwner, 23, 20)
			Later(5, function()
				PwTest.Damage(powerman, 5, attacker)
			end)
			Later(80, function()
				Check(attacker.Health == attacker.MaxHealth, "a friendly attacker is not auto-retaliated against")
				Check(Same(powerman.Location, start), "the Powerman stays still after friendly damage")
				Cleanup({ powerman, attacker })
				Later(2, done)
			end)
		end)
	end)
end)

-- 4. Chase, target loss after a kill and reacquisition of the next target.
Case("chase-and-reacquire", function(done)
	local start = CPos.New(20, 20)
	local powerman = Spawn("primitive-powerman", testOwner, 20, 20)
	local first = Spawn("unit-ai-brittle-target", foeOwner, 24, 20)
	WaitFor("an idle Powerman chases and kills an enemy 4 cells away", 200, function()
		return first.IsDead
	end, function(ok)
		if ok then
			Check(not Same(powerman.Location, start), "it moved to make the kill")
		end
		local afterFirst = powerman.Location
		local second = Spawn("unit-ai-brittle-target", foeOwner, afterFirst.X + 3, afterFirst.Y)
		WaitFor("it reacquires and kills a new enemy after losing its target", 200, function()
			return second.IsDead
		end, function(ok2)
			if ok2 then
				Check(not Same(powerman.Location, afterFirst), "it chased the replacement target")
			end
			Cleanup({ powerman, first, second })
			Later(2, done)
		end)
	end)
end)

-- 5. Hold (Defend: no pursuit, in-range attack) and Guard (AttackAnything: pursuit, no return).
Case("guard-hold", function(done)
	local start = CPos.New(20, 20)
	local powerman = Spawn("primitive-powerman", testOwner, 20, 20)
	local enemy = Spawn("unit-ai-brittle-target", foeOwner, 25, 19) -- 5 cells
	PwTest.OrderOn(powerman, "PwHold", powerman)
	Check(PwTest.Holding(powerman), "Hold order sets holding")
	Check(powerman.Stance == "Defend", "Hold uses Defend stance")
	Later(80, function()
		Check(Same(powerman.Location, start), "Hold does not pursue an enemy 5 cells away")
		Check(enemy.Health == enemy.MaxHealth, "Hold does not attack out of range")
		PwTest.MoveOrder(enemy, CPos.New(start.X + 1, start.Y))
		WaitFor("a holding unit kills an enemy that enters melee reach without moving", 200, function()
			return enemy.IsDead
		end, function(ok)
			if ok then
				Check(Same(powerman.Location, start) and PwTest.Holding(powerman),
					"Hold stays at its cell while attacking in range")
			end
			local enemy2 = Spawn("unit-ai-brittle-target", foeOwner, start.X + 4, start.Y)
			PwTest.Guard(powerman)
			Check(not PwTest.Holding(powerman), "Guard releases Hold")
			Check(powerman.Stance == "AttackAnything", "Guard uses AttackAnything stance")
			WaitFor("Guarding Powerman pursues and kills an enemy 4 cells away", 200, function()
				return enemy2.IsDead
			end, function(ok2)
				local afterKill = powerman.Location
				if ok2 then
					Check(not Same(afterKill, start), "Guard pursuit moved the unit")
				end
				Later(100, function()
					Check(Same(powerman.Location, afterKill), "Guard stays at the combat position after the kill")
					Cleanup({ powerman, enemy, enemy2 })
					Later(2, done)
				end)
			end)
		end)
	end)
end)

Case("automatic-cure", function(done)
	local unicorn = Spawn("elf-unicorn", testOwner, 20, 20)
	local worker = Spawn("elf-wizard", testOwner, 19, 20)
	local outside = Spawn("elf-redelf", testOwner, 16, 20)
	local first = Spawn("elf-redelf", testOwner, 23, 20)
	local second = Spawn("elf-redelf", testOwner, 21, 20)
	Later(2, function()
		worker.Health, outside.Health, first.Health, second.Health = 10, 15, 40, 25
		WaitFor("automatic Cure starts healing", 55, function()
			return worker.Health > 10 or outside.Health > 15 or first.Health > 40 or second.Health > 25
		end, function(ok)
			if ok then
				Check(first.Health > 40 and second.Health == 25, "Cure keeps the first tied fighter at 96 pixels")
				Check(worker.Health == 10 and outside.Health == 15, "Cure skips a lower-ranked worker and distant fighter")
			end
			Cleanup({ unicorn, worker, outside, first, second })
			Later(2, done)
		end)
	end)
end)

Case("hold-house", function(done)
	local function Pair(x, dx, dy)
		local kelpa = Spawn("demon-kelpa", testOwner, x, 20)
		local house = Spawn("primitive-house", foeOwner, x + dx, 20 + dy)
		PwTest.OrderOn(kelpa, "PwHold", kelpa)
		return kelpa, house
	end
	local near, west = Pair(20, -3, 0)
	local far, north = Pair(32, 0, -2)
	local east, gap = Pair(44, 3, 0)
	Later(80, function()
		Check(Same(near.Location, CPos.New(20, 20)) and west.Health < west.MaxHealth, "Hold reaches the west House at 112 pixels")
		Check(Same(far.Location, CPos.New(32, 20)) and north.Health == north.MaxHealth, "Hold rejects a House beyond the north edge")
		Check(Same(east.Location, CPos.New(44, 20)) and gap.Health == gap.MaxHealth, "Hold rejects the east House at 80 pixels despite 160-pixel circular reach")
		Cleanup({ near, west, far, north, east, gap })
		Later(2, done)
	end)
end)

-- 6. Hunt arm/disarm and survival across Move, Patrol, Guard and Hold; cleared by Attack orders.
Case("hunt-orders", function(done)
	local start = CPos.New(20, 20)
	local powerman = Spawn("primitive-powerman", testOwner, 20, 20)
	Check(not PwTest.Hunting(powerman), "Hunt starts disarmed")
	PwTest.Hunt(powerman, true)
	Check(PwTest.Hunting(powerman), "Hunt arm order enables hunting")
	PwTest.MoveOrder(powerman, CPos.New(23, 20))
	WaitFor("Hunt survives Move", 150, function()
		return powerman.Location == CPos.New(23, 20) and powerman.IsIdle
	end, function(ok)
		if ok then Check(PwTest.Hunting(powerman), "Hunt is still armed after Move") end
		PwTest.Patrol(powerman, CPos.New(27, 20))
		Later(30, function()
			Check(PwTest.Hunting(powerman), "Hunt survives Patrol")
			PwTest.Guard(powerman)
			Check(PwTest.Hunting(powerman) and not PwTest.Holding(powerman), "Hunt survives Guard")
			PwTest.OrderOn(powerman, "PwHold", powerman)
			Check(PwTest.Hunting(powerman) and PwTest.Holding(powerman), "Hunt survives Hold")
			PwTest.MoveOrder(powerman, CPos.New(25, 20))
			WaitFor("Move releases Hold and keeps Hunt", 150, function()
				return not PwTest.Holding(powerman) and powerman.Location == CPos.New(25, 20) and powerman.IsIdle
			end, function(ok2)
				if ok2 then Check(PwTest.Hunting(powerman), "Hunt survives the Hold-releasing Move") end
				PwTest.AttackMove(powerman, CPos.New(29, 20))
				Check(not PwTest.Hunting(powerman), "AttackMove clears Hunt")
				PwTest.Hunt(powerman, true)
				Check(PwTest.Hunting(powerman), "Hunt can be re-armed after AttackMove")
				local target = Spawn("unit-ai-brittle-target", foeOwner, 24, 20)
				PwTest.OrderOn(powerman, "Attack", target)
				Check(not PwTest.Hunting(powerman), "a direct Attack order clears Hunt")
				PwTest.Hunt(powerman, true)
				Check(PwTest.Hunting(powerman), "Hunt can be re-armed after Attack")
				PwTest.Hunt(powerman, false)
				Check(not PwTest.Hunting(powerman), "the disarm order turns hunting off")
				Cleanup({ powerman, target })
				Later(2, done)
			end)
		end)
	end)
end)

-- 7. Hunt prey selection: priority before distance, distance tie-break, and the exact 0x19c radius.
Case("hunt-prey-selection", function(done)
	local hunter = Spawn("primitive-soldier", testOwner, 20, 20)
	local priority50 = Spawn("unit-ai-prey-50", creeps, 25, 20) -- 5 cells, priority 50
	local grazer = Spawn("unit-ai-grazer", creeps, 20, 24) -- 4 cells, priority 100
	local order = { }
	Trigger.OnKilled(priority50, function() order[#order + 1] = "priority50" end)
	Trigger.OnKilled(grazer, function() order[#order + 1] = "grazer" end)
	PwTest.Hunt(hunter, true)
	WaitFor("hunter kills both prey with priority 50 before priority 100", 500, function()
		return priority50.IsDead and grazer.IsDead
	end, function(ok)
		if ok then
			Check(order[1] == "priority50", "lower PwHuntPrey priority is selected before a closer higher priority value")
		end
		Cleanup({ hunter, priority50, grazer })
		Later(2, function()
			hunter = Spawn("primitive-soldier", testOwner, 20, 20)
			local near = Spawn("unit-ai-grazer", creeps, 22, 20) -- 2 cells
			local far = Spawn("unit-ai-grazer", creeps, 25, 20) -- 5 cells
			local firstKill = nil
			Trigger.OnKilled(near, function() if not firstKill then firstKill = "near" end end)
			Trigger.OnKilled(far, function() if not firstKill then firstKill = "far" end end)
			PwTest.Hunt(hunter, true)
			WaitFor("hunter kills both equal-priority prey", 500, function()
				return near.IsDead and far.IsDead
			end, function(ok2)
				if ok2 then
					Check(firstKill == "near", "equal priority breaks ties by distance (near first)")
				end
				Cleanup({ hunter, near, far })
				Later(2, function()
					local buildman = Spawn("primitive-buildman", testOwner, 20, 20)
					local start = buildman.Location
					local inside = Spawn("unit-ai-prey", creeps, 26, 20) -- 6 cells = 192 px = 0x19c
					PwTest.Hunt(buildman, true)
					WaitFor("BuildMan hunts prey at its exact 192 px radius (6,0 cells)", 300, function()
						return inside.IsDead
					end, function(ok3)
						if ok3 then
							Check(not Same(buildman.Location, start), "it moved to kill the boundary prey")
						end
						Cleanup({ buildman, inside })
						Later(2, function()
							buildman = Spawn("primitive-buildman", testOwner, 20, 20)
							start = buildman.Location
							local outside = Spawn("unit-ai-prey", creeps, 26, 21) -- 6,1 cells = 192 + 8 = 200 px > 192
							PwTest.Hunt(buildman, true)
							Later(120, function()
								Check(outside.Health == outside.MaxHealth,
									"BuildMan ignores prey at 200 px (6,1 cells), beyond its 192 px radius")
								Check(Same(buildman.Location, start), "it does not move for out-of-radius prey")
								Cleanup({ buildman, outside })
								Later(2, done)
							end)
						end)
					end)
				end)
			end)
		end)
	end)
end)

-- 8. Hunt pickup: 6-cell pickup radius, pickup before prey, and post-kill meat pickup.
Case("hunt-pickup", function(done)
	local hunter = Spawn("primitive-buildman", testOwner, 20, 20)
	local meat = Spawn("meat-small", creeps, 26, 20) -- 6 cells = 0xc0 px
	PwTest.SetMeatAmount(meat, 500)
	PwTest.Hunt(hunter, true)
	WaitFor("Hunt picks up meat at exactly 6 cells (0xc0 px)", 350, function()
		return PwTest.CarriedMeat(hunter) > 0
	end, function(ok)
		Cleanup({ hunter, meat })
		Later(2, function()
			hunter = Spawn("primitive-buildman", testOwner, 20, 30)
			local start = hunter.Location
			meat = Spawn("meat-small", creeps, 27, 30) -- 7 cells
			PwTest.SetMeatAmount(meat, 500)
			PwTest.Hunt(hunter, true)
			Later(150, function()
				Check(PwTest.CarriedMeat(hunter) == 0, "Hunt ignores meat 7 cells away")
				Check(meat.IsInWorld and PwTest.MeatAmount(meat) > 0, "the 7-cell meat stays on the ground")
				Check(Same(hunter.Location, start), "the hunter does not move for out-of-radius meat")
				Cleanup({ hunter, meat })
				Later(2, function()
					hunter = Spawn("primitive-powerman", testOwner, 20, 40)
					local prey = Spawn("unit-ai-prey", creeps, 20, 41) -- adjacent
					meat = Spawn("meat-small", creeps, 25, 40) -- 5 cells
					PwTest.SetMeatAmount(meat, 500)
					PwTest.Hunt(hunter, true)
					WaitFor("pickup is tried before the prey scan", 350, function()
						return PwTest.CarriedMeat(hunter) > 0
					end, function(ok2)
						if ok2 then
							Check(prey.Health == prey.MaxHealth, "the adjacent prey was not attacked before the pickup")
						end
						WaitFor("the hunter goes on to kill the prey after picking up meat", 350, function()
							return prey.IsDead
						end, function(ok3)
							Cleanup({ hunter, prey, meat })
							Later(2, function()
								hunter = Spawn("primitive-powerman", testOwner, 20, 50)
								prey = Spawn("unit-ai-prey", creeps, 21, 50) -- adjacent
								PwTest.Hunt(hunter, true)
								WaitFor("the hunter kills its prey", 250, function()
									return prey.IsDead
								end, function(ok4)
									if ok4 then
										WaitFor("it picks up the meat dropped by the kill", 300, function()
											return PwTest.CarriedMeat(hunter) > 0
										end, function(ok5)
											if ok5 then
												Check(PwTest.CarriedMeat(hunter) > 0, "post-kill meat is carried")
											end
											Cleanup({ hunter, prey })
											Later(2, done)
										end)
									else
										Cleanup({ hunter, prey })
										Later(2, done)
									end
								end)
							end)
						end)
					end)
				end)
			end)
		end)
	end)
end)

-- 9. Wild flee (64 px / 2 cells) and predator aggression/retaliation.
Case("flee-and-predator", function(done)
	local grazer = Spawn("unit-ai-grazer", creeps, 20, 20)
	local attacker = Spawn("unit-ai-target", testOwner, 24, 20)
	local function TryFlee(before, tries)
		-- A random flee destination can be the current cell. Retry only
		-- after an idle no-op, without failing the test on that draw.
		local deadline = DateTime.GameTime + PwTime.Ticks(60)
		PwTest.Damage(grazer, 5, attacker)
		WaitFor("the plant-eater finishes its flee attempt", 60, function()
			return grazer.IsDead or (grazer.IsIdle and (not Same(grazer.Location, before) or DateTime.GameTime >= deadline))
		end, function(ok)
			if ok and not grazer.IsDead and not Same(grazer.Location, before) then
				Check(grazer.Location ~= before, "the plant-eater changed cell")
				Check(MaxAxis(grazer.Location, before) <= 2, "flee stays within 2 cells (64 px) on each axis")
				Check(grazer.Health < grazer.MaxHealth, "the hit damaged the plant-eater")
				Check(attacker.Health == attacker.MaxHealth, "a plant-eater never fights back")
				Cleanup({ grazer, attacker })
				Later(2, function()
					local predator = Spawn("unit-ai-predator", creeps, 30, 30)
					local start = predator.Location
					local target = Spawn("unit-ai-target", testOwner, 34, 30) -- 4 cells
					Later(5, function()
						PwTest.Damage(predator, 5, target)
					end)
					WaitFor("a damaged predator fights back instead of fleeing", 200, function()
						return target.Health < target.MaxHealth
					end, function(ok2)
						if ok2 then
							Check(not Same(predator.Location, start), "the predator moved toward its attacker")
						end
						Cleanup({ predator, target })
						Later(2, function()
							predator = Spawn("unit-ai-predator", creeps, 30, 40)
							start = predator.Location
							target = Spawn("unit-ai-target", testOwner, 34, 40) -- 4 cells
							Later(80, function()
								Check(target.Health == target.MaxHealth, "a predator ignores a target 4 cells away")
								Check(Same(predator.Location, start), "the predator stays put beyond 3 cells")
								PwTest.MoveOrder(target, CPos.New(33, 40)) -- 3 cells
								WaitFor("a predator acquires a target at exactly 3 cells", 200, function()
									return target.Health < target.MaxHealth
								end, function(ok3)
									Cleanup({ predator, target })
									Later(2, done)
								end)
							end)
						end)
					end)
				end)
			elseif ok and tries < 4 and not grazer.IsDead then
				TryFlee(grazer.Location, tries + 1)
			else
				Check(false, "the plant-eater fled within the retry limit")
				Cleanup({ grazer, attacker })
				Later(2, done)
			end
		end)
	end
	TryFlee(grazer.Location, 1)
end)

-- 10. Plant and alien attack behavior.
Case("plant-and-alien", function(done)
	local plant = Spawn("unit-ai-plant", creeps, 20, 20)
	local target = Spawn("unit-ai-target", testOwner, 28, 20) -- 8 cells = 256 px
	local plantStart = plant.Location
	WaitFor("a rooted plant hits a target at exactly 8 cells (256 px)", 150, function()
		return target.Health < target.MaxHealth
	end, function(ok)
		if ok then
			Check(Same(plant.Location, plantStart), "the plant stays rooted")
		end
		Cleanup({ plant, target })
		Later(2, function()
			plant = Spawn("unit-ai-plant", creeps, 40, 20)
			plantStart = plant.Location
			target = Spawn("unit-ai-target", testOwner, 49, 20) -- 9 cells
			Later(100, function()
				Check(target.Health == target.MaxHealth, "a plant ignores a target 9 cells away")
				Check(Same(plant.Location, plantStart), "the plant stays rooted")
				Cleanup({ plant, target })
				Later(2, function()
					local soldier = Spawn("primitive-soldier", testOwner, 20, 40)
					plant = Spawn("unit-ai-plant", creeps, 25, 40) -- Predator target type: attacked on its own
					WaitFor("an idle Soldier attacks a plant on its own", 200, function()
						return plant.IsDead
					end, function(ok2)
						Cleanup({ soldier, plant })
						Later(2, function()
							local alien = Spawn("wild-alien1", creeps, 20, 60)
							target = Spawn("unit-ai-target", testOwner, 23, 60) -- 3 cells, weapon range 5 cells
							WaitFor("wild Alien1 attacks a target within its 3-cell predator scan", 250, function()
								return target.Health < target.MaxHealth
							end, function(ok3)
								Cleanup({ alien, target })
								Later(2, function()
									local airTarget = Spawn("unit-ai-air-target", testOwner, 41, 60)
									Later(20, function()
										local alien3 = Spawn("wild-alien3", creeps, 40, 60)
										local launched
										WaitFor("wild Alien3 hits an air target (JW2_12 record 42 target mask 31)", 350, function()
											if not launched and PwTest.BulletInFlight(alien3) then
												launched = DateTime.GameTime
											end
											return airTarget.IsDead or airTarget.Health < airTarget.MaxHealth
										end, function(ok4)
											Check(launched and DateTime.GameTime - launched == PwTime.Ticks(1),
												"Alien3 hits on the first flight update, world ticks from launch: " ..
													tostring(launched and DateTime.GameTime - launched))
											Check(PwTest.HasSpriteEffect("weapon-alien", "impact"),
												"Alien3 starts the Alien impact sequence when it deals damage")
											Cleanup({ alien3, airTarget })
											Later(2, done)
										end)
									end)
								end)
							end)
						end)
					end)
				end)
			end)
		end)
	end)
end)

-- 11. The Warlock hovers over the southwest edge of the pond. A ground
-- attacker cannot enter its cell, but can strike from the west bank.
Case("melee-across-water", function(done)
	local shield = Spawn("primitive-powerman-shield-of-peace", testOwner, 40, 67)
	local warlock = Spawn("demon-warlock", foeOwner, 40, 66)
	shield.Stance, warlock.Stance = "HoldFire", "HoldFire"
	Later(1, function()
		Check(Map.TerrainType(warlock.Location) == "Water" and Map.TerrainType(shield.Location) == "Clear",
			"the Warlock hovers over water next to the shield bearer")
		PwTest.OrderOn(shield, "Attack", warlock)
		WaitFor("the shield bearer finds a reachable bank", 80, function()
			return warlock.Health < warlock.MaxHealth
		end, function(ok)
			if ok then
				Check(shield.Location.X == 39 and Map.TerrainType(shield.Location) == "Clear"
					and Same(warlock.Location, CPos.New(40, 66)) and warlock.Health == warlock.MaxHealth - 25,
					"the shield bearer strikes the hovering Warlock once from dry land")
			end
			Cleanup({ shield, warlock })
			done()
		end)
	end)
end)

-- 12. JW2_12 +0x220. The first update precedes drawing, so the cast starts at index one.
Case("weapon-casts", function(done)
	local function Cast(kind, image, length, y)
		local attacker = Spawn(kind, testOwner, 20, y)
		local target = Spawn("unit-ai-target", foeOwner, 21, y)
		attacker.Stance, target.Stance = "HoldFire", "HoldFire"
		Later(1, function()
			PwTest.OrderOn(attacker, "Attack", target)
			WaitFor(kind .. " starts its cast before launch", 40, function()
				return PwTest.CastFrameAt(image, attacker.CenterPosition) >= 0
			end, function(ok)
				if not ok then Cleanup({ attacker, target }) return end
				local origin, start = attacker.CenterPosition, DateTime.GameTime
				Check(PwTest.CastFrameAt(image, origin) == 1 and not PwTest.BulletInFlight(attacker),
					kind .. " first shows cast index one while preparing")
				Cleanup({ attacker, target })
				WaitFor(kind .. " finishes its cast after removal", length + 2, function()
					return PwTest.CastFrameAt(image, origin) < 0
				end, function()
					Check(DateTime.GameTime - start == PwTime.Ticks(length - 1),
						kind .. " cast stays at the attack position for the remaining frames")
				end)
			end)
		end)
	end

	Cast("elf-wizard", "weapon-wizard-firebolt", 10, 10)
	Cast("elf-redelf", "weapon-redbolt", 10, 20)
	Cast("elf-whiteelf", "weapon-whitebolt", 11, 30)
	Cast("elf-angelelf", "weapon-angelring", 9, 40)
	Cast("demon-kelpa", "weapon-celberos-fire", 15, 50)
	Later(60, done)
end)

WorldLoaded = function()
	testOwner = Player.GetPlayer("Test")
	foeOwner = Player.GetPlayer("Foe")
	creeps = Player.GetPlayer("Creeps")
	RunCases()
	FinishWhenDone("UNIT AI", 8000)
end
