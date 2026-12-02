local failed = false
local finished = false

local function CheckBush(bush, amount)
	local stock = PwTest.Berries(bush)
	local tooltip = PwTest.BerryTooltip(bush)
	local ok = stock == amount and tooltip == "Berries: " .. amount
	failed = failed or not ok
	print((ok and "ok - " or "check failed - ") .. bush.Type .. " stock " .. stock .. ", tooltip " .. tooltip)
end

WorldLoaded = function()
	CheckBush(SouthBush, 1500)
	CheckBush(EastBush, 3500)
	CheckBush(NorthBush, 5000)
	CheckBush(AuthoredBush, 4000)
    PwTest.SetBerries(SouthBush, 1501)
    CheckBush(SouthBush, 1500)
	PwTest.Gather(Worker, SouthBush)
end

Tick = function()
	if finished then return end
	if PwTest.Carried(Worker) == 12 then
		CheckBush(SouthBush, 1488)
		CheckBush(EastBush, 3500)
		finished = true
	elseif DateTime.GameTime > PwTime.Ticks(600) then
		print("check failed - Buildman did not gather 12 berries")
		failed = true
		finished = true
	end

	if finished then
		if failed then Test.Fail() else
			print("BERRY COUNT TEST PASS")
			Test.Pass()
		end
	end
end
