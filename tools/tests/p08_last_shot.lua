-- Append only to the private test copy of campaign.lua. Leave the installed mission intact.
local campaignTick, shooter, alien = Tick
function Tick()
	campaignTick()
	if DateTime.GameTime % PwTime.TicksPerOriginal ~= 0 then return end

	local t = PwTime.Now
	if t == 1000 then
		-- After the opening, keep the hidden chief and one alien.
		if not PwCampaign.HasHiddenRequiredUnits(Human) then return Test.Fail("Expected hidden chief") end
		for _, actor in ipairs(Map.ActorsInWorld) do
			if actor.Owner == Human and actor.Type ~= "player" and not actor.IsDead then actor.Kill() end
		end
		alien = Map.NamedActor("Unit128")
		for group = 2, 4 do
			for _, actor in ipairs(Team(group)) do
				if actor ~= alien then actor.Kill() end
			end
		end
		if lastShot ~= "nonlethal" then alien.Health = 1 end
		if lastShot ~= "stranded" then
			shooter = Actor.Create("primitive-soldier", true, { Owner = Human, Location = alien.Location + CVec.New(6, 0) })
			Trigger.OnDamaged(alien, function(_, attacker)
				if attacker == shooter and Human.HasNoRequiredUnits() then print("P08 late arrow hit") end
			end)
		end
	elseif t == 1001 and shooter then
		shooter.Attack(alien)
	elseif t == 1018 and shooter then
		shooter.Kill()
	elseif (t == 1001 and not shooter) or (t == 1019 and shooter) then
		if Human.HasNoRequiredUnits() and PwCampaign.HasHiddenRequiredUnits(Human) and not alien.IsDead then
			print("P08 stranded")
		end
	elseif t == 1022 and shooter and Map.NamedActor("Unit190").IsInWorld then
		print("P08 chief returned")
	end
end
