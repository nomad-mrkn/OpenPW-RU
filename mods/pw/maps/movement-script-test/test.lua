-- W1-02 lane test: .chr idle-cycle length in PwGroundStride and P_SCRIP action 10 / action 16 group movement.
-- Reference pins:
-- - .chr 0x13d4 group 0 sequence length: Soldier (Fire Arrow) and Soldier (Venom Arrow) have 12 (unlike base Soldier's 24).
-- - Pw.exe 0x4058f5 action 10 -> 0x406e80 parameter: param 0 selects kind 4 (plain move), param 1 selects kind 5 (attack-move).
-- - Pw.exe 0x405b49 action 16: idiv centroid over non-zero slots / team +0x28 count; count <= 0 leaves repeat byte +1 unchanged.
local CampaignWorldLoaded, CampaignTick = WorldLoaded, Tick
local RealTest = Test
local UnexpectedOutcome

Test = {
	Headless = true,
	Pass = function(line) UnexpectedOutcome = "unexpected pass: " .. tostring(line) end,
	Fail = function(line) UnexpectedOutcome = "unexpected fail: " .. tostring(line) end,
}

local Checks, Failures = 0, { }
local Finished = false
local WorldSchedules, Schedules = {}, { }
local Human, ElfPlayer

local function Check(ok, message)
	Checks = Checks + 1
	if ok then
		print("ok - " .. message)
	else
		Failures[#Failures + 1] = message
		print("check failed - " .. message)
	end
end

local function AtWorld(wt, fn)
	WorldSchedules[wt] = WorldSchedules[wt] or {}
	WorldSchedules[wt][#WorldSchedules[wt] + 1] = fn
end

local function AtOrig(t, fn)
	Schedules[t] = Schedules[t] or {}
	Schedules[t][#Schedules[t] + 1] = fn
end

local function Finish()
	if Finished then
		return
	end
	Finished = true
	if UnexpectedOutcome then
		Failures[#Failures + 1] = UnexpectedOutcome
	end
	if #Failures == 0 then
		RealTest.Pass("MOVEMENT SCRIPT TEST PASS (" .. Checks .. " checks)")
	else
		print("MOVEMENT SCRIPT TEST FAIL: " .. table.concat(Failures, " | "))
		RealTest.Fail("MOVEMENT SCRIPT TEST FAIL: " .. #Failures .. " failed of " .. Checks)
	end
end

-- Pixel position in original map pixels (same conversion as campaign.lua's Pixel, Border = 1).
local function PixelOf(actor)
	local p = actor.CenterPosition
	return (p.X - 1024) / 32, (p.Y - 1024) / 32
end

local function Trunc(x)
	return x >= 0 and math.floor(x) or math.ceil(x)
end

local function LocRectForCell(c)
	local x0, y0 = (c.X - 1) * 32, (c.Y - 1) * 32
	return { x0, y0, x0 + 32, y0 + 32 }
end

-- Phase A: start stride frame after idle on .chr 12-frame idle cycle.
local EastStep = { 8, 6, 5, 5, 6, 8, 6, 5, 5, 5, 5, 6 }
local activeRun = nil

local function StartStrideRun(typeName, startWorldTick, onComplete)
	local run = {
		typeName = typeName,
		onComplete = onComplete,
		units = {}, s = {}, pre = {}, frame = {}, dx = {}, done = {},
		R = nil, finished = false,
	}
	activeRun = run

	for k = 0, 23 do
		AtWorld(startWorldTick + 2 * k, function()
			local y = 8 + 3 * k
			local u = Actor.Create(typeName, true, { Owner = Human, Location = CPos.New(10, y) })
			u.Stance = "HoldFire"
			run.units[k + 1] = u
			run.s[k + 1] = DateTime.GameTime
		end)
	end

	local orderW = startWorldTick + 2 * 24 + 30
	AtWorld(orderW, function()
		run.R = DateTime.GameTime
		for i = 1, 24 do
			local u = run.units[i]
			if u and not u.IsDead then
				run.pre[i] = u.CenterPosition
				PwTest.MoveOrder(u, CPos.New(24, 8 + 3 * (i - 1)))
			end
		end
	end)

	AtWorld(orderW + 80, function()
		run.finished = true
		local mismFrame, mismDx, missing = {}, {}, {}
		local coveredHigh = 0
		for i = 1, 24 do
			local raw = math.floor((run.R - run.s[i]) / 2)
			if raw % 24 >= 12 then
				coveredHigh = coveredHigh + 1
			end
			local expF = raw % 12
			if not run.done[i] then
				missing[#missing + 1] = tostring(i)
			else
				if run.frame[i] ~= expF then
					mismFrame[#mismFrame + 1] = i .. ":got" .. tostring(run.frame[i]) .. "/exp" .. expF
				end
				local expDx = EastStep[expF + 1]
				if math.abs(run.dx[i] - expDx) > 0.01 then
					mismDx[#mismDx + 1] = i .. ":got" .. tostring(run.dx[i]) .. "/exp" .. expDx
				end
			end
		end
		Check(#missing == 0, typeName .. " all 24 units stepped within 80 world ticks (missing: " .. table.concat(missing, ",") .. ")")
		Check(coveredHigh >= 10, typeName .. " fixture covers half-cycle idle phases (count " .. coveredHigh .. ")")
		Check(#mismFrame == 0, typeName .. " start stride frame follows .chr 12-frame idle cycle (" .. table.concat(mismFrame, ", ") .. ")")
		Check(#mismDx == 0, typeName .. " first stride step matches .chr East table (" .. table.concat(mismDx, ", ") .. ")")
		for i = 1, 24 do
			if run.units[i] and not run.units[i].IsDead then
				run.units[i].Destroy()
			end
		end
		activeRun = nil
		if onComplete then
			onComplete()
		end
	end)
end

local function StrideWatch()
	local run = activeRun
	if not run or not run.R or run.finished then
		return
	end
	for i = 1, 24 do
		if not run.done[i] and run.pre[i] and run.units[i] and not run.units[i].IsDead then
			local pos = run.units[i].CenterPosition
			if pos ~= run.pre[i] then
				run.done[i] = true
				run.frame[i] = PwTest.StrideFrame(run.units[i])
				run.dx[i] = (pos.X - run.pre[i].X) / 32
			end
		end
	end
end

-- Phase B: P_SCRIP movement actions.
local function StartScriptTests()
	local baseT = PwTime.Now + 30

	-- Action 10, param 0 (kind 4 plain move) vs param 1 (kind 5 attack-move).
	local a10T0 = baseT
	Mission.Locations[20] = LocRectForCell(CPos.New(46, 80))
	Mission.Locations[21] = LocRectForCell(CPos.New(56, 80))
	Mission.Teams[20] = { "A10P0" }
	Mission.Teams[21] = { "A10P1" }

	local u0 = Map.NamedActor("A10P0")
	local u1 = Map.NamedActor("A10P1")
	local a10saw = { attack0 = false, move0 = false, attack1 = false }
	AtOrig(a10T0 - 2, function()
		Mission.Triggers[100] = { Name = "A10 param0", Condition = { Type = 1, a10T0, 0, 0, 0 }, Action = { Type = 10, 0, 20, 20, 0, 0 } }
		Mission.Triggers[101] = { Name = "A10 param1", Condition = { Type = 1, a10T0, 0, 0, 0 }, Action = { Type = 10, 1, 21, 21, 0, 0 } }
	end)

	-- Action 16 integer idiv centroid at inclusive right edge.
	local cT = baseT + 10
	local intCx, floatCx
	AtOrig(cT - 3, function()
		local units = { Map.NamedActor("C16A"), Map.NamedActor("C16B"), Map.NamedActor("C16C") }
		local sumInt, sumRaw, minY, maxY = 0, 0, math.huge, -math.huge
		for _, u in ipairs(units) do
			local px, py = PixelOf(u)
			sumInt = sumInt + Trunc(px)
			sumRaw = sumRaw + px
			minY = math.min(minY, py)
			maxY = math.max(maxY, py)
		end
		intCx = Trunc(sumInt / #units)
		floatCx = sumRaw / #units
		Check(floatCx > intCx, "action 16 fixture separates truncated integer centroid from float mean (" .. tostring(floatCx) .. " vs " .. tostring(intCx) .. ")")
		Mission.Locations[22] = { intCx - 400, math.floor(minY - 400), intCx, math.ceil(maxY + 400) }
		Mission.Teams[22] = { "C16A", "C16B", "C16C" }
		Mission.Triggers[110] = { Name = "A16 centroid", Condition = { Type = 1, cT, 0, 0, 0 }, Action = { Type = 16, 22, 22, 0, 0, 0 } }
		Mission.Triggers[111] = { Name = "A16 centroid done", Condition = { Type = 20, 110, 0, 0, 0 }, Action = { Type = 15, 0, 54321, 0, 0, 0 } }
	end)

	-- Action 16 team wiped while running vs initially empty team.
	local wT = baseT + 30
	local wipeDoneFired = false
	local wipeMoved = false
	local wUnit = Map.NamedActor("W16U")
	local wStartCell = wUnit.Location
	Mission.Locations[23] = LocRectForCell(CPos.New(80, 84))
	Mission.Teams[23] = { "W16U" }
	Mission.Teams[24] = {}
	AtOrig(wT - 2, function()
		Mission.Triggers[120] = { Name = "A16 wipe", Condition = { Type = 1, wT, 0, 0, 0 }, Action = { Type = 16, 23, 23, 0, 0, 0 } }
		Mission.Triggers[121] = { Name = "A16 wipe done", Condition = { Type = 20, 120, 0, 0, 0 }, Action = { Type = 15, 1, 22233, 0, 0, 0 } }
	end)
	AtOrig(wT + 40, function()
		Check(wipeMoved, "action 16 wipe fixture unit started moving before wipe")
		if not wUnit.IsDead then
			wUnit.Kill()
		end
	end)

	local eT = wT + 90
	AtOrig(eT - 2, function()
		Mission.Triggers[130] = { Name = "A16 empty", Condition = { Type = 1, eT, 0, 0, 0 }, Action = { Type = 16, 24, 23, 0, 0, 0 } }
		Mission.Triggers[131] = { Name = "A16 empty done", Condition = { Type = 20, 130, 0, 0, 0 }, Action = { Type = 15, 1, 22234, 0, 0, 0 } }
	end)

	AtOrig(a10T0 + 30, function()
		Check(not a10saw.attack0 and a10saw.move0, "action 10 param 0 orders plain Move, not AttackMove (move=" .. tostring(a10saw.move0) .. ", attack=" .. tostring(a10saw.attack0) .. ")")
		Check(a10saw.attack1, "action 10 param 1 orders AttackMove")
	end)

	AtOrig(a10T0 + 120, function()
		Check(math.abs(u0.Location.X - 46) <= 2 and math.abs(u0.Location.Y - 80) <= 2,
			"action 10 param 0 unit reaches destination cell area (at " .. u0.Location.X .. "," .. u0.Location.Y .. ")")
	end)

	AtOrig(cT, function()
		Check(Human.Cash == 54321, "action 16 completes at truncated integer centroid on inclusive rect edge (cash " .. tostring(Human.Cash) .. ", float " .. tostring(floatCx) .. ", int " .. tostring(intCx) .. ")")
	end)

	AtOrig(eT + 40, function()
		Check(not wipeDoneFired and ElfPlayer.Cash ~= 22233, "action 16 keeps repeat state running when active team becomes empty (cash " .. tostring(ElfPlayer.Cash) .. ")")
		Check(ElfPlayer.Cash == 22234, "action 16 completes immediately for initially empty team (cash " .. tostring(ElfPlayer.Cash) .. ")")
		Finish()
	end)

	-- Track observations every tick via world schedules on even ticks up to needed horizon.
	for t = a10T0, a10T0 + 30 do
		AtOrig(t, function()
			local n0 = PwTest.CurrentActivityType(u0)
			local n1 = PwTest.CurrentActivityType(u1)
			if string.find(n0, "AttackMove", 1, true) then a10saw.attack0 = true end
			if n0 == "Move" then a10saw.move0 = true end
			if string.find(n1, "AttackMove", 1, true) then a10saw.attack1 = true end
		end)
	end
	for t = wT, wT + 40 do
		AtOrig(t, function()
			if not wUnit.IsDead and (wUnit.Location ~= wStartCell or not wUnit.IsIdle) then
				wipeMoved = true
			end
			if ElfPlayer.Cash == 22233 then
				wipeDoneFired = true
			end
		end)
	end
	for t = wT + 41, eT + 40 do
		AtOrig(t, function()
			if ElfPlayer.Cash == 22233 then
				wipeDoneFired = true
			end
		end)
	end
	AtOrig(baseT + 600, Finish)
end

WorldLoaded = function()
	CampaignWorldLoaded()
	Human = Player.GetPlayer("Primitive")
	ElfPlayer = Player.GetPlayer("Elf")

	AtWorld(20, function()
		StartStrideRun("primitive-soldier-fire-arrow", 30, function()
			AtWorld(DateTime.GameTime + 20, function()
				StartStrideRun("primitive-soldier-venom-arrow", DateTime.GameTime + 10, function()
					AtWorld(DateTime.GameTime + 20, StartScriptTests)
				end)
			end)
		end)
	end)
end

Tick = function()
	local wt = DateTime.GameTime
	for _, fn in ipairs(WorldSchedules[wt] or {}) do
		fn()
	end

	if wt % PwTime.TicksPerOriginal ~= 0 then
		StrideWatch()
		return
	end

	CampaignTick()
	StrideWatch()

	local now = PwTime.Now
	for _, fn in ipairs(Schedules[now] or {}) do
		fn()
	end
end
