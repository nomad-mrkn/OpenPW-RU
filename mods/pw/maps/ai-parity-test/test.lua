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
        Later(900, function()
            raider.Cash = 10000
            Actor.Create("demon-flyden", true, { Owner = raider, Location = CPos.New(19, 3) })
            Actor.Create("demon-tomb", true, { Owner = raider, Location = CPos.New(24, 9) })
            Actor.Create("demon-mudman", true, { Owner = Player.GetPlayer("DemonEasyTarget"), Location = CPos.New(40, 44) })
        end)
        Later(2900, function()
            local eyes = raider.GetActorsByType("demon-deatheye")
            Check(#eyes == 1, "Easy Demon bot trains one DeathEye for one enemy MudMan")
            if #eyes ~= 1 then return end
            eyes[1].IsInWorld = false
            local spare = Actor.Create("demon-deatheye", true, { Owner = raider, Location = CPos.New(29, 29) })
            Later(350, function()
                Check(not eyes[1].IsInWorld and not eyes[1].IsDead and spare.Location.X < 15 and spare.Location.Y < 15,
                    "a spare DeathEye covers the home post while its living detector is out of the world")
            end)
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
        local target = Player.GetPlayer("DemonMediumTarget")
        local function mudman(x)
            Actor.Create("demon-mudman", true, { Owner = target, Location = CPos.New(x, 96) })
        end
        local function eyes() return #raider.GetActorsByType("demon-deatheye") end
        raider.Cash = 10000
        Later(850, function()
            Check(eyes() == 0, "Medium Demon bot skips DeathEye without enemy MudMen")
            for x = 40, 42 do mudman(x) end
        end)
        Later(2350, function()
            Check(eyes() == 1, "Medium Demon bot trains a DeathEye detector for three enemy MudMen")
            -- A nearer base appears after the bot has selected an opponent.
            Actor.Create("primitive-sanctuary", true, { Owner = Player.GetPlayer("DemonEasyTarget"), Location = CPos.New(30, 46) })
            mudman(43)
        end)
        Later(3300, function()
            Check(eyes() == 2, "Medium Demon bot keeps its selected base owner and trains a second DeathEye for four MudMen")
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
        local target = Player.GetPlayer("TyranoMediumTarget")
        for x = 78, 85 do
            Actor.Create("demon-mudman", true, { Owner = target, Location = CPos.New(x, 54) })
        end
        raider.Cash = 3000
        WaitFor("Medium Tyrano bot merges two Rhamphos into a TwinRhamphos", 2000, function()
            return #raider.GetActorsByType("tyrano-twinrhamphos") > 0
        end)
        Later(2000, function()
            Check(#raider.GetActorsByType("tyrano-twinrhamphos") == 1,
                "Medium Tyrano bot respects the map limit of one TwinRhamphos despite demand for three")
            Check(#raider.GetActorsByType("tyrano-rhamphos") == 2,
                "Medium Tyrano bot trains no extra Rhamphos for detectors beyond the map limit")
            Check(#raider.GetActorsByType("tyrano-ascomoid") == 0,
                "Medium Tyrano bot builds no Ascomoid tower (Ai_00.txt SET_DEFENSE_TOWER 0)")
        end)
    end
end

Sections[#Sections + 1] = function()
    local knight = Map.NamedActor("LateKnight")
    local bow = Map.NamedActor("LateBow")
    -- Let two hunting scans pass with no prey before introducing the first grazer.
    Later(110, function()
        BaseCheck(not PwTest.Hunting(knight), "AiParity: the Knight waits for prey")
        Actor.Create("wild-galimimus", true, { Owner = Player.GetPlayer("Creeps"), Location = CPos.New(25, 114) })
        BaseWaitFor("AiParity: the same Knight hunts when prey appears after the first scans", 150, function()
            return PwTest.Hunting(knight)
        end, function(ok)
            if ok then BaseCheck(bow.IsInWorld and not bow.IsDead and not PwTest.Hunting(bow), "AiParity: Knight hunts ahead of BowMachine") end
        end)
        Later(120, function()
            BaseCheck(bow.IsInWorld and not bow.IsDead and not PwTest.Hunting(bow), "AiParity: the BowMachine lacks the hunting flag")
        end)
    end)
end

Sections[#Sections + 1] = function()
    local bot = Player.GetPlayer("WaveBot")
    bot.Cash = 0
    BaseCheck(not PwTest.WinsAssault(1, 129, 99) and PwTest.WinsAssault(1, 130, 99)
        and PwTest.WinsAssault(20, 300, 99) and not PwTest.WinsAssault(20, 299, 99),
        "AiParity: ATT3 adds ten to 120 and caps the strength threshold at 300")
    local function recruit(x)
        Actor.Create("primitive-soldier", true, { Owner = bot, Location = CPos.New(x, 130) })
    end
    for x = 10, 16 do recruit(x) end
    Later(300, function()
        BaseCheck(PwTest.GroundAttacks(bot) == 0, "AiParity: seven soldiers wait for the eighth")
        recruit(17)
        BaseWaitFor("AiParity: opening assault records a defense point near home", 1200, function()
            local point = PwTest.DefensePoint(bot)
            return PwTest.GroundAttacks(bot) == 1 and point.X > 0 and point.X < 25
        end, function(ok)
            if not ok then return end
            recruit(18)
            BaseWaitFor("AiParity: ATT3 sends one recruit against an undefended base", 900, function()
                return PwTest.GroundAttacks(bot) == 2
            end)
        end)
    end)
end

WorldLoaded = function()
    for _, start in ipairs(Sections) do start() end
    FinishWhenDone("AI PARITY", 3400)
end
