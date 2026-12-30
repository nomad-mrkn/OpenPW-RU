-- Test: AI skirmish parity (OPW-47k-lane-ai-skirmish). Headless bot checks covering the
-- four factions and both bot levels beyond bot-modules-test/bot-medium-test, plus the
-- Ai_00.txt SET_DEFENSE_TOWER 0 invariant (no guard towers built by skirmish bots).
local BaseCheck, BaseWaitFor = Check, WaitFor
local Sections = { }

-- Easy Demon: idle Insects gather berries (PwGathererBotModule), then with cash the bot trains
-- a Skeleton and builds no Demon Volcano (Ai_00.txt SET_DEFENSE_TOWER 0).
do
    local function Check(ok, message) return BaseCheck(ok, "AiParity: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("AiParity: " .. message, timeout, cond, andThen) end
    local raider, insects
    Sections[#Sections + 1] = function()
        raider = Player.GetPlayer("BotDemonEasy")
        raider.Cash = 0
        insects = { }
        for i = 0, 3 do insects[#insects + 1] = Map.NamedActor("DemonEasyInsect" .. i) end
        WaitFor("Easy Demon bot assigns an idle Insect to a berry bush", 1200, function()
            for _, w in ipairs(insects) do
                if PwTest.Gathering(w) then return true end
            end
            return false
        end)
        WaitFor("Easy Demon bot gathers berries (Earned > 0)", 1600, function()
            return PwTest.Earned(raider) > 0
        end, function(ok)
            if ok then raider.Cash = 4000 end
        end)
        WaitFor("Easy Demon bot trains a Skeleton with cash", 3000, function()
            return #raider.GetActorsByType("demon-skeleton") > 0
        end)
        Later(2000, function()
            Check(#raider.GetActorsByType("demon-volcano") == 0,
                "Easy Demon bot builds no Demon Volcano (Ai_00.txt SET_DEFENSE_TOWER 0)")
        end)
    end
end

-- Medium Demon: trains its detector (DeathEye) at the FlyDen and builds no Demon Volcano.
do
    local function Check(ok, message) return BaseCheck(ok, "AiParity: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("AiParity: " .. message, timeout, cond, andThen) end
    Sections[#Sections + 1] = function()
        local raider = Player.GetPlayer("BotDemonMedium")
        raider.Cash = 3000
        WaitFor("Medium Demon bot trains a DeathEye detector", 3000, function()
            return #raider.GetActorsByType("demon-deatheye") > 0
        end)
        Later(2000, function()
            Check(#raider.GetActorsByType("demon-volcano") == 0,
                "Medium Demon bot builds no Demon Volcano (Ai_00.txt SET_DEFENSE_TOWER 0)")
        end)
    end
end

-- Medium Tyrano: merges two Rhamphos into a TwinRhamphos detector (PwMergeBotModule Into) and
-- builds no Ascomoid tower.
do
    local function Check(ok, message) return BaseCheck(ok, "AiParity: " .. message) end
    local function WaitFor(message, timeout, cond, andThen) return BaseWaitFor("AiParity: " .. message, timeout, cond, andThen) end
    Sections[#Sections + 1] = function()
        local raider = Player.GetPlayer("BotTyranoMedium")
        raider.Cash = 3000
        WaitFor("Medium Tyrano bot merges two Rhamphos into a TwinRhamphos", 2000, function()
            return #raider.GetActorsByType("tyrano-twinrhamphos") > 0
        end)
        Later(2000, function()
            Check(#raider.GetActorsByType("tyrano-ascomoid") == 0,
                "Medium Tyrano bot builds no Ascomoid tower (Ai_00.txt SET_DEFENSE_TOWER 0)")
        end)
    end
end

WorldLoaded = function()
    for _, start in ipairs(Sections) do start() end
    FinishWhenDone("AI PARITY", 3400)
end
