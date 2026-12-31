-- Append only to the private test copy of campaign.lua. Leave the installed mission intact.
local campaignTick, shooter, alien = Tick
local chief, carrier, passenger, hit, unloaded
local cargo = lastShot == "cargo"

local function chiefHidden()
	return chief and not chief.IsDead and chief.Owner == Human and not chief.IsInWorld
		and PwCampaign.TeamMemberPresent(chief, true)
end

local function loaded()
	return carrier.IsInWorld and not carrier.IsDead and carrier.Passengers[1] == passenger
		and not passenger.IsDead and not passenger.IsInWorld
end

function Tick()
	campaignTick()
	if cargo and carrier then
		if Ended or not chiefHidden() or alien.IsDead or Human.HasNoRequiredUnits() then
			return Test.Fail("P08 unexpected outcome or chief visibility with cargo")
		end
		if not hit and not loaded() then return Test.Fail("P08 missing passenger before impact") end
	end
	if DateTime.GameTime % PwTime.TicksPerOriginal ~= 0 then return end

	local t = PwTime.Now
	if t == 1000 then
		-- After the opening, keep the hidden chief and one alien.
		chief = Map.NamedActor("Unit190")
		if not chiefHidden() then return Test.Fail("Expected hidden Unit190") end
		for _, actor in ipairs(Map.ActorsInWorld) do
			if actor.Owner == Human and actor.Type ~= "player" and not actor.IsDead then actor.Kill() end
		end
		alien = Map.NamedActor("Unit128")
		for group = 2, 4 do
			for _, actor in ipairs(Team(group)) do
				if actor ~= alien then actor.Kill() end
			end
		end
		if cargo then
			carrier = Actor.Create("primitive-revolver", true, { Owner = Human, Location = chief.Location })
			passenger = Actor.Create("primitive-soldier", false, { Owner = Human })
			carrier.LoadPassenger(passenger)
		elseif lastShot ~= "nonlethal" then alien.Health = 1 end
		if lastShot ~= "stranded" then
			shooter = Actor.Create("primitive-soldier", true, { Owner = Human, Location = alien.Location + CVec.New(6, 0) })
			Trigger.OnDamaged(alien, function(_, attacker)
				if attacker ~= shooter then return end
				if cargo then
					if not shooter.IsDead or not loaded() or not chiefHidden() then
						return Test.Fail("P08 unexpected cargo state at impact")
					end
					hit = true
				end
				if cargo or Human.HasNoRequiredUnits() then print("P08 late arrow hit") end
			end)
		end
	elseif t == 1001 and shooter then
		shooter.Attack(alien)
	elseif t == 1018 and shooter then
		shooter.Kill()
	elseif (t == 1001 and not shooter) or (t == 1019 and shooter) then
		if cargo and loaded() and not hit then
			print("P08 cargo loaded")
		elseif Human.HasNoRequiredUnits() and chiefHidden() and not alien.IsDead then
			print("P08 stranded")
		end
	elseif cargo and t == 1022 then
		if not hit or not loaded() then return Test.Fail("P08 expected nonlethal impact before unload") end
		carrier.UnloadPassengers()
	elseif cargo and t > 1022 and passenger.IsInWorld and not passenger.IsDead and not carrier.HasPassengers then
		if unloaded then return Test.Pass("P08 cargo unloaded") end
		unloaded = true
	elseif t == 1022 and shooter and chief.IsInWorld then
		print("P08 chief returned")
	end
end
