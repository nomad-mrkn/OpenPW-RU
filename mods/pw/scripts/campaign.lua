--[[
	Copyright (c) The OpenPW Developers and Contributors
	This file is part of OpenPW, which is free software. It is made
	available to you under the terms of the GNU General Public License
	as published by the Free Software Foundation, either version 3 of
	the License, or (at your option) any later version. For more
	information, see COPYING.
]]

-- Runs a converted campaign scenario the way Pw.exe does (docs/formats/campaign.md). The installer writes each
-- mission's script to its mission.lua (AssetInstaller/Campaign.cs): the players, teams of placed units, locations
-- (pixel rectangles of the original map) and up to 256 triggers of one condition and one action each.
--
-- Every tick, in trigger order (FUN_00404490): a trigger that is not done and whose condition holds runs its action
-- and is done, with the tick it was done at. A transmission keeps its trigger running until its text has been shown.
-- Conditions (FUN_00404650) and actions (FUN_00405170) go by their number in the original.

local Border = 1
local Now = 0
local Done, FiredAt = { }, { }
local MessageTrigger, MessageAge, MessageLastTick
local Moving = { }
local TeamTimers = { }
local Counter = 0
local VictoryPending = false
local VictoryTrigger = false
local Ended = false
local HeadlessReported = false
local Human, Objective
local Reported = { }

-- A text of the mission: mission.lua names it by its key in the map's map.ftl (the engine loads Lua scripts without
-- UTF-8, so text kept in them would lose every character outside ASCII). An empty text for no key.
local function Message(key)
	return key and UserInterface.GetFluentMessage(key) or ""
end

local function Report(kind, number)
	if not Reported[kind .. number] then
		Reported[kind .. number] = true
		print("campaign: " .. kind .. " " .. number .. " is not supported yet")
	end
end

local function GetPlayer(index)
	local name = Mission.Players[index]
	return name and Player.GetPlayer(name)
end

-- Original pixels and world positions: 32 pixels to a cell, the map moved by its one-cell border.
local function ToWorld(x, y)
	return WPos.New(math.floor(x * 32) + 1024 * Border, math.floor(y * 32) + 1024 * Border, 0)
end

local function ToCell(x, y)
	return CPos.New(math.floor(x / 32) + Border, math.floor(y / 32) + Border)
end

local function Pixel(actor)
	local p = actor.CenterPosition
	return (p.X - 1024 * Border) / 32, (p.Y - 1024 * Border) / 32
end

local function Centre(location)
	local r = Mission.Locations[location]
	if r then
		return (r[1] + r[3]) / 2, (r[2] + r[4]) / 2
	end
end

local function Inside(actor, location)
	local r = Mission.Locations[location]
	if not r or actor.IsDead then
		return false
	end

	local x, y = Pixel(actor)
	return r[1] <= x and x <= r[3] and r[2] <= y and y <= r[4]
end

-- Placed units that action 19 turned into another type: the new actor, by the placed one's name.
local Replaced = { }

local function Member(name)
	return Replaced[name] or Map.NamedActor(name)
end

local function SetHidden(index, hide)
	for _, name in ipairs(Mission.Teams[index] or { }) do
		local actor = Member(name)
		if actor and not actor.IsDead then
			PwCampaign.SetHidden(actor, hide)
		end
	end
end

-- Survival includes all living members. Shots and orders can address a
-- hidden speaker. World membership changes at frame end, so D03's reveal
-- immediately after action 22 also needs the pending return.
local function Team(index, mode)
	local members = { }
	for _, name in ipairs(Mission.Teams[index] or { }) do
		local actor = Member(name)
		if actor and not actor.IsDead and (mode == "alive" or PwCampaign.TeamMemberPresent(actor, mode == "scene")) then
			members[#members + 1] = actor
		end
	end

	return members
end

local function TeamCentre(index, mode)
	local members = Team(index, mode)
	if #members == 0 then
		return nil
	end

	local x, y = 0, 0
	for _, actor in ipairs(members) do
		local px, py = Pixel(actor)
		x, y = x + px, y + py
	end

	return x / #members, y / #members
end

-- Every unit and building in a location, of any owner.
local function UnitsAt(location)
	local r = Mission.Locations[location]
	if not r then
		return { }
	end

	return Map.ActorsInBox(ToWorld(r[1], r[2]), ToWorld(r[3], r[4]), function(actor)
		return not actor.IsDead and actor.HasProperty("Health") and actor.Owner.Name ~= "Neutral"
	end)
end

-- Signed division toward zero, as Pw.exe's idiv / cdq+sub+sar sequences round.
local function TruncDiv(x)
	return x >= 0 and math.floor(x) or math.ceil(x)
end

-- Location centre in integer original pixels (Pw.exe action 10/16 (x1 + x2) / 2).
local function OrderCentre(location)
	local r = Mission.Locations[location]
	if not r then
		return
	end

	return TruncDiv((r[1] + r[3]) / 2), TruncDiv((r[2] + r[4]) / 2)
end

-- Action 10 (0x4058f5 -> 0x406e80): parameter 0 selects order kind 4 (plain move), parameter 1 kind 5
-- (attack-move); targets are the exact location centre pixels, without a two-cell close-enough slack.
local function Command(actors, location, param)
	local x, y = OrderCentre(location)
	if not x then
		return
	end

	for _, actor in ipairs(actors) do
		if param == 0 then
			if actor.HasProperty("Move") then
				actor.Move(ToCell(x, y))
			end
		elseif actor.HasProperty("AttackMove") then
			actor.AttackMove(ToCell(x, y))
		elseif actor.HasProperty("Move") then
			actor.Move(ToCell(x, y))
		end
	end
end

local function Move(actors, location)
	local x, y = OrderCentre(location)
	if not x then
		return
	end

	for _, actor in ipairs(actors) do
		if actor.HasProperty("Move") then
			actor.Move(ToCell(x, y))
		end
	end
end

local function Warp(actors, dx, dy)
	for _, actor in ipairs(actors) do
		local x, y = Pixel(actor)
		actor.Teleport(ToCell(x + dx, y + dy))
	end
end

local function Look(x, y)
	if x then
		PwCampaign.CenterView(ToWorld(x, y))
	end
end

-- Without a window (a headless run of the mission), the game ends with the mission: past it, the player watches as
-- a spectator, and the simulation slows to a crawl.
local function EndHeadless(won)
	if Test and Test.Headless and not HeadlessReported then
		HeadlessReported = true
		local line = "campaign: " .. (won and "won" or "lost") .. " at tick " .. Now
		if won then Test.Pass(line) else Test.Fail(line) end
	end
end

local function Win()
	if Ended then
		return
	end

	Ended = true

	-- The campaign's progress opens the next mission now: the player may leave during the ending story. Not for a
	-- headless run of the mission.
	if not (Test and Test.Headless) then
		PwCampaign.Won()
	end

	-- Campaign maps remove ConquestVictoryConditions, so the script plays the result cues.
	PwCampaign.ArmOutro(Human, Objective)
	Media.PlaySpeechNotification(Human, "Win")

	-- Leave room for the longest outro (Primitive 12 runs for over 137 seconds).
	local function Complete()
		if not Human.IsObjectiveCompleted(Objective) then
			Human.MarkCompletedObjective(Objective)
		end
		EndHeadless(true)
	end

	-- Stock plays the victory cue (4.86 seconds) before the ending narration.
	Trigger.AfterDelay(DateTime.Seconds(5), function()
		if Mission.Ending then
			Media.DisplayMessage(Message(Mission.Ending), "")
		end

		-- Audio completion depends on the local device. Record it before changing synchronized state.
		PwCampaign.BeginOutro(Human, Objective)
		Trigger.AfterDelay(DateTime.Minutes(4), Complete)
	end)
end

local function Lose()
	if Ended then
		return
	end

	Ended = true
	Media.PlaySpeechNotification(Human, "Lose")
	Human.MarkFailedObjective(Objective)
	EndHeadless(false)
end

local Conditions = {
	[0] = function() return true end,
	[1] = function(a) return Now >= a[1] end,
	[14] = function(a)
		for _, actor in ipairs(Team(a[1])) do
			if Inside(actor, a[2]) then
				return true
			end
		end

		return false
	end,
	[15] = function(a)
		if Now - (TeamTimers[a[1]] or 0) < a[2] then
			return false
		end

		TeamTimers[a[1]] = Now
		return true
	end,
	[16] = function(a)
		local count = 0
		for _, actor in ipairs(Team(a[2])) do
			if Inside(actor, a[3]) then
				count = count + 1
			end
		end

		return count >= a[1]
	end,
	[17] = function(a) return #Team(a[1], "alive") == 0 end,
	[18] = function(a) return #Team(a[2], "alive") <= a[1] end,
	[19] = function() return VictoryPending end,
	[20] = function(a) return Done[a[1]] == true and Now - (FiredAt[a[1]] or 0) >= a[2] end,
	[21] = function(a) return Counter == a[1] end,
}

-- Each returns true while its trigger has to keep running.
local Actions = {
	[0] = function(a)
		PwCampaign.EndRevealSight(Human)
		Look(Centre(a[1]))
	end,
	-- One message at a time (FUN_00405170 case 1): a new message marks the previous record done, and the current
	-- record stays repeating until its age reaches the duration.
	[1] = function(a, trigger, index)
		if MessageTrigger ~= index then
			if MessageTrigger ~= nil and not Done[MessageTrigger] then
				Done[MessageTrigger] = true
				local previous = Mission.Triggers[MessageTrigger]
				print("campaign: tick " .. Now .. ", trigger " .. MessageTrigger .. " (" .. previous.Name .. ") done")
			end

			MessageTrigger, MessageAge, MessageLastTick = index, 0, Now
			local text = Message(trigger.Text)
			-- Older maps flattened the line break after the opening salutation.
			if PwCampaign.MissionId == "primitive-01" and trigger.Text == "transmission-0" and not string.find(text, "\n") then
				text = string.gsub(text, "^(%S+ %S+,) ", "%1\n", 1)
			end

			PwCampaign.DisplayTransmission(text, Message(trigger.Speaker), PwTime.Ticks(trigger.Duration))
		elseif MessageLastTick ~= Now then
			MessageAge = MessageAge + 1
			MessageLastTick = Now
		end

		return MessageAge < trigger.Duration
	end,
	-- Puts a ground object of type a2 - 1000 at location a3's centre (FUN_00462b10, the OBI pool): in the campaign, a story
	-- item (Item.itm 18 the Sword of Jurrasic, 22 the Sorcerous of the Neuully; rules/campaign.yaml). The human's
	-- units (or their allies') take it by walking onto it.
	[2] = function(a)
		local x, y = Centre(a[3])
		if a[2] < 1000 or not x then
			return
		end

		local item = Actor.Create(string.format("story-item-%02d", a[2] - 1000), true,
			{ Owner = Player.GetPlayer("Neutral"), Location = ToCell(x, y) })
		Trigger.OnEnteredProximityTrigger(item.CenterPosition, WDist.New(768), function(unit, id)
			if not item.IsDead and unit.HasProperty("Move") and (unit.Owner == Human or unit.Owner.IsAlliedWith(Human)) then
				Trigger.RemoveProximityTrigger(id)
				item.Destroy()
			end
		end)
	end,
	[3] = function()
		-- With a trigger waiting for the victory, the win only lets that trigger run; its chain ends with a victory.
		if VictoryTrigger and not VictoryPending then
			VictoryPending = true
		else
			Win()
		end
	end,
	[4] = Lose,
	[5] = Lose,
	[6] = function(a)
		local owner = GetPlayer(a[5])
		if owner then
			for _, actor in ipairs(UnitsAt(a[4])) do
				actor.Owner = owner
			end
		end
	end,
	[7] = function(a)
		for _, actor in ipairs(UnitsAt(a[4])) do
			actor.Kill()
		end
	end,
	[9] = function(a)
		local fx, fy = Centre(a[4])
		local tx, ty = Centre(a[5])
		if fx and tx then
			Warp(UnitsAt(a[4]), tx - fx, ty - fy)
		end
	end,
	[10] = function(a) Command(Team(a[2], "scene"), a[3], a[1]) end,
	[13] = function(a, trigger)
		Media.DisplayMessage(Message(trigger.Text), UserInterface.GetFluentMessage("pw-mission-objective-speaker"))
	end,
	[15] = function(a)
		local player = GetPlayer(a[1])
		if player then
			player.Cash = a[2]
		end
	end,
	-- Move the team to the location and keep the trigger running until its centroid reaches the rectangle
	-- (0x405b49: order kind 4 to non-zero slots, integer idiv centroid over team count; count <= 0 leaves repeat byte).
	[16] = function(a, trigger, index)
		local members = Team(a[1], "alive")
		if #members == 0 then
			return Moving[index] == true
		end

		local r = Mission.Locations[a[2]]
		if not r then
			Moving[index] = nil
			return false
		end

		local sx, sy = 0, 0
		for _, actor in ipairs(members) do
			local px, py = Pixel(actor)
			sx = sx + TruncDiv(px)
			sy = sy + TruncDiv(py)
		end
		local x, y = TruncDiv(sx / #members), TruncDiv(sy / #members)
		if r[1] <= x and x <= r[3] and r[2] <= y and y <= r[4] then
			Moving[index] = nil
			return false
		end

		if not Moving[index] then
			Move(members, a[2])
			Moving[index] = true
		end

		return true
	end,
	[17] = function(a) Done[a[1]] = false end,
	[18] = function(a) Done[a[1]] = true end,
	-- The units of type a1 in team a3 owned by player a4 become type a2 owned by player a5, at full health (the original
	-- copies the new type's stats over, FUN_00405170 case 0x13). A new type is a new actor in the old one's place.
	[19] = function(a)
		local from, to = Mission.Types[a[1]], Mission.Types[a[2]]
		local owner, newOwner = GetPlayer(a[4]), GetPlayer(a[5])
		if not from or not to or not owner or not newOwner then
			return
		end

		for _, name in ipairs(Mission.Teams[a[3]] or { }) do
			local actor = Member(name)
			if actor and not actor.IsDead and actor.IsInWorld and actor.Type == from and actor.Owner == owner then
				if from == to then
					actor.Owner = newOwner
					actor.Health = actor.MaxHealth
				else
					Replaced[name] = Actor.Create(to, true, { Owner = newOwner, Location = actor.Location, Facing = actor.Facing })
					actor.Destroy()
				end
			end
		end
	end,
	-- Terrain visibility around the team's first member (FUN_00405170 case 20); the next camera cut ends it.
	[20] = function(a)
		local members = Team(a[1], "scene")
		if #members > 0 then
			PwCampaign.RevealSight(Human, members[1], 0)
		end
	end,
	[21] = function(a)
		for _, actor in ipairs(Team(a[1])) do
			actor.Kill()
		end
	end,
	[22] = function(a) SetHidden(a[1], false) end,
	[23] = function(a) SetHidden(a[1], true) end,
	[24] = function(a)
		local fx, fy = TeamCentre(a[1])
		local tx, ty = Centre(a[2])
		if fx and tx then
			Warp(Team(a[1]), tx - fx, ty - fy)
		end
	end,
	[25] = function(a)
		PwCampaign.EndRevealSight(Human)
		Look(TeamCentre(a[1], "scene"))
	end,
	[26] = function() Counter = Counter + 1 end,
}

-- The engine counts required actors in the world. A scene can temporarily hide the last one.
local function Defeated(player)
	return player.HasNoRequiredUnits() and not PwCampaign.HasHiddenRequiredUnits(player)
end

-- Every enemy player beaten. A mission without enemy players (P08: only wild aliens) is won by its script alone.
local function EnemiesDefeated()
	local enemies = 0
	for index, name in pairs(Mission.Players) do
		local player = Player.GetPlayer(name)
		if index < 8 and player ~= Human and not player.IsAlliedWith(Human) then
			enemies = enemies + 1
			if not Defeated(player) then
				return false
			end
		end
	end

	return enemies > 0
end

local function RunTriggers()
	for index = 0, 255 do
		local trigger = Mission.Triggers[index]
		if trigger and not Done[index] then
			local condition = Conditions[trigger.Condition.Type]
			if not condition then
				Report("condition", trigger.Condition.Type)
			elseif condition(trigger.Condition) then
				local action = Actions[trigger.Action.Type]
				local running = false
				if action then
					running = action(trigger.Action, trigger, index)
				else
					Report("action", trigger.Action.Type)
				end

				if not running then
					print("campaign: tick " .. Now .. ", trigger " .. index .. " (" .. trigger.Name .. ") done")
					Done[index] = true
					FiredAt[index] = Now
				end
			end
		end
	end
end

function WorldLoaded()
	Human = Player.GetPlayer(Mission.Human)
	Objective = Human.AddPrimaryObjective(Message(Mission.Objective))
	for name, cash in pairs(Mission.Cash) do
		Player.GetPlayer(name).Cash = name == Mission.Human and PwCampaign.StartingBerries(cash) or cash
	end

	for _, trigger in pairs(Mission.Triggers) do
		if trigger.Condition.Type == 19 then
			VictoryTrigger = true
		end
	end

	-- PwRaceMusic plays the map's "intro" narration over the faction opening tune.
	local camera = CPos.New(Mission.Camera[1], Mission.Camera[2])
	if PwCampaign.MissionId == "demon-01" then
		local wizard, devil = Member("Unit101"), Member("Unit2")
		if wizard and wizard.Type == "elf-wizard" then
			wizard.GrantCondition("a-tamantar")
		end
		if devil and devil.Type == "demon-devil" then
			devil.GrantCondition("deca")
		end
	end
	if PwCampaign.MissionId == "primitive-01" then
		local chief = Member("Unit128")
		if chief and chief.Type == "primitive-chief" and chief.Owner == Human then
			chief.GrantCondition("jarrmyn")
			-- At 800x600 the chief stands eight cells right and three below center.
			-- The mean of the army also counts the three distant northern workers.
			camera = chief.Location - CVec.New(8, 3)
		end
	end

	Camera.Position = Map.CenterOfCell(camera)
end

function Tick()
	if Ended then
		-- A recorded acknowledgement can win and pause the world before the fallback runs.
		if Test and Test.Headless and not HeadlessReported and Human.IsObjectiveCompleted(Objective) then
			EndHeadless(true)
		end
		return
	end

	-- The triggers' times are original ticks (two world ticks each, tickrate-plan.md): they run once an original tick,
	-- as the original's did.
	if DateTime.GameTime % PwTime.TicksPerOriginal ~= 0 then
		return
	end

	Now = PwTime.Now

	-- Losing everything loses; beating every enemy wins, or, with a trigger waiting for it, lets that trigger run.
	if Defeated(Human) then
		Lose()
		return
	end

	if not VictoryPending and Now % 25 == 0 and EnemiesDefeated() then
		Actions[3]()
	end

	RunTriggers()

	-- P08 returns the chief only after all three alien teams die. A swing
	-- prepared before trigger 8 can still land after the chief disappears.
	-- Let triggers 9-13 count it and any shots in flight before declaring defeat.
	if PwCampaign.MissionId == "primitive-08" and Done[8] and not Done[13] and not Ended
		and Human.HasNoRequiredUnits() and PwCampaign.HasHiddenRequiredUnits(Human)
		and not PwCampaign.HasHiddenStrike(Human) and not PwCampaign.HasProjectiles() and Counter < 3 then
		Lose()
	end
end
