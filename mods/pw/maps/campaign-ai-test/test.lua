-- Test: Campaign AI (PwCampaignBotModule, rules/campaign-ai.yaml). Raider, a campaign AI, wants 4 Skeletons and has a
-- Demon Den, two Insects and one Skeleton the mission keeps (Kept); Passive's script is UNUSE_SCRIPT.
-- 1. Raider builds a Death Den, the building that trains Skeletons, which it has none of.
-- 2. It trains Skeletons up to 4 (the kept one counts).
-- 3. With 3 at home (ATTACK_COUNTER 3) they attack the Target's Sanctuary, gathering half-way first (ATTACK_MOVE 50).
-- 4. The kept Skeleton stays where it was.
-- 5. Passive builds and trains nothing.
-- 6. Counter, an Elf AI with UNIT_BY_ENEMY 50 and nothing of its own to train, trains the counters of Target's 4
--    Powermen (Counters, Pw.exe 0x547b28): Red Elves 4 x (100 + 50) / 100 = 6 (White Elves 4 x (50 + 50) / 100 = 4,
--    which it has). It builds the Red Hall for them.
-- 7. With 6 Red Elves and 4 White Elves, the 10 the Powermen call for, it attacks: it has no other attack setting.
-- 8. Sieger, an Elf AI whose script asks for nothing, trains what every original AI trains against its enemy (Fort):
--    a Pixie (its detector) against the invisible MudMan, one for every 4 and one more, and a Dragon (its siege
--    unit) against 3 StoneTowers, 3 x 35 / 100 = 1.

local function Count(player, type)
    return #player.GetActorsByType(type)
end

WorldLoaded = function()
    local raider = Player.GetPlayer("Raider")
    local passive = Player.GetPlayer("Passive")
    local sanctuary = Map.NamedActor("TargetSanctuary")
    local kept = Map.NamedActor("KeptSkeleton")
    local keptAt = kept.Location
    raider.Cash = 5000
    passive.Cash = 5000

    local function NearSanctuary()
        for _, skeleton in ipairs(raider.GetActorsByType("demon-skeleton")) do
            if skeleton ~= kept and (skeleton.Location - sanctuary.Location).Length <= 8 then
                return true
            end
        end

        return false
    end

    WaitFor("Raider builds a Death Den for the Skeletons it wants", 3000, function()
        for _, den in ipairs(raider.GetActorsByType("demon-deathden")) do
            if not den.IsDead and PwTest.Finished(den) then return true end
        end

        return false
    end, function()
        WaitFor("Raider trains Skeletons up to 4", 2500, function() return Count(raider, "demon-skeleton") >= 4 end, function()
            WaitFor("the 3 new Skeletons attack the Sanctuary", 2500, NearSanctuary, function()
                Check((kept.Location - keptAt).Length <= 2, "the kept Skeleton stays home")
                Check(Count(passive, "demon-deathden") == 0 and Count(passive, "demon-skeleton") == 0,
                    "Passive (UNUSE_SCRIPT) builds and trains nothing")
            end)
        end)
    end)

    local counter = Player.GetPlayer("Counter")
    counter.Cash = 5000
    local heaven = Map.NamedActor("CounterHeaven")
    WaitFor("Counter trains 6 Red Elves against Target's 4 Powermen", 6000, function()
        return Count(counter, "elf-redelf") >= 6
    end, function()
        Check(Count(counter, "elf-redelf") <= 7, "Counter trains no more Red Elves than the Powermen call for, one at most in training ("
            .. Count(counter, "elf-redelf") .. ")")
        WaitFor("with the counters it wants, Counter attacks", 2500, function()
            for _, elf in ipairs(counter.GetActorsByType("elf-redelf")) do
                if (elf.Location - heaven.Location).Length > 20 then return true end
            end

            return false
        end)
    end)

    local sieger = Player.GetPlayer("Sieger")
    sieger.Cash = 20000
    WaitFor("Sieger trains a Pixie, its detector, against Fort's invisible MudMan", 9000, function()
        return Count(sieger, "elf-pixie") >= 1
    end)
    WaitFor("Sieger trains a Dragon, its siege unit, against Fort's 3 StoneTowers", 25000, function()
        return Count(sieger, "elf-dragon") >= 1
    end)

    -- Parity fixtures (AssetInstaller/Campaign.cs and PwCampaignBotModule): training quotas for the other races,
    -- UNUSED and the ignored UNUNSED_SCRIPT typo, strict ATTACK_INTERVAL quotient, attack group size,
    -- the FUN_0041c470 third-counter percent and the population threshold inside the counter and winable checks.
    local function Snapshot(player, types)
        local list = { }
        for _, kind in ipairs(types) do
            for _, actor in ipairs(player.GetActorsByType(kind)) do
                list[#list + 1] = { Actor = actor, At = actor.Location }
            end
        end

        return list
    end

    local function Moved(starts, distance)
        local count = 0
        for _, start in ipairs(starts) do
            if not start.Actor.IsDead and (start.Actor.Location - start.At).Length > distance then
                count = count + 1
            end
        end

        return count
    end

    local primTrain = Player.GetPlayer("PrimTrain")
    local tyranoTrain = Player.GetPlayer("TyranoTrain")
    local passiveTyrano = Player.GetPlayer("PassiveTyrano")
    local defaultBot = Player.GetPlayer("DefaultBot")
    local intervalBot = Player.GetPlayer("IntervalBot")
    local groupBot = Player.GetPlayer("GroupBot")
    local primNo = Player.GetPlayer("PrimNo")
    local primYes = Player.GetPlayer("PrimYes")
    local popBot = Player.GetPlayer("PopBot")
    local popCounterBot = Player.GetPlayer("PopCounterBot")
    local popWinBot = Player.GetPlayer("PopWinBot")
    primTrain.Cash = 5000
    tyranoTrain.Cash = 5000
    passiveTyrano.Cash = 5000
    for _, bot in ipairs({ defaultBot, intervalBot, groupBot, primNo, primYes, popBot, popCounterBot, popWinBot }) do
        bot.Cash = 0
    end

    WaitFor("PrimTrain trains its 2 Powermen and 2 Soldiers", 8000, function()
        return Count(primTrain, "primitive-powerman") >= 2 and Count(primTrain, "primitive-soldier") >= 2
    end, function()
        Check(Count(primTrain, "primitive-powerman") <= 2 and Count(primTrain, "primitive-soldier") <= 2,
            "PrimTrain stops at its script quotas")
        Later(500, function()
            Check(Count(primTrain, "primitive-powerman") == 2 and Count(primTrain, "primitive-soldier") == 2,
                "PrimTrain keeps its script quotas without extra units")
        end)
    end)

    WaitFor("TyranoTrain trains its 2 Masos and 2 Velocis", 8000, function()
        return Count(tyranoTrain, "tyrano-masos") >= 2 and Count(tyranoTrain, "tyrano-velocis") >= 2
    end, function()
        Check(Count(tyranoTrain, "tyrano-masos") <= 2 and Count(tyranoTrain, "tyrano-velocis") <= 2,
            "TyranoTrain stops at its script quotas")
        Later(500, function()
            Check(Count(tyranoTrain, "tyrano-masos") == 2 and Count(tyranoTrain, "tyrano-velocis") == 2,
                "TyranoTrain keeps its script quotas without extra units")
        end)
    end)

    Later(1200, function()
        Check(Count(passiveTyrano, "tyrano-masos") == 0 and Count(passiveTyrano, "tyrano-eggnest") == 1,
            "PassiveTyrano (UNUSED_SCRIPT) builds and trains nothing")
    end)

    local defaultStarts = Snapshot(defaultBot, { "primitive-powerman" })
    WaitFor("DefaultBot (ignored UNUNSED_SCRIPT typo) runs the default active AI and attacks", 2000, function()
        return Moved(defaultStarts, 2) > 0
    end)

    local intervalStarts = Snapshot(intervalBot, { "demon-skeleton" })
    Later(24, function()
        Check(Moved(defaultStarts, 1) > 0, "the default army starts on the first AI turn")
    end)
    -- Original owner slot 2 runs at 1, 32, 160 and 288. At 32 the quotient is still exactly 1.
    Later(155, function()
        Check(Moved(intervalStarts, 1) == 0,
            "slot 2 waits through tick 32 when the interval quotient equals 1")
    end)
    WaitFor("ATTACK_INTERVAL 1 attacks after the strict 22-original-tick quotient", 600, function()
        return Moved(intervalStarts, 2) > 0
    end)

    Later(190, function()
        Check(Moved(intervalStarts, 2) == 1, "slot 2 launches the interval attack on its turn at tick 160")
    end)
    -- Force the ground route south of the direct midpoint (52,24).
    for y = 4, 28, 4 do
        Actor.Create("primitive-sanctuary", true, { Owner = Player.GetPlayer("Neutral"), Location = CPos.New(44, y) })
    end
    local skeleton = Map.NamedActor("IntervalBotSkeleton")
    Later(281, function()
        Check(skeleton.IsIdle, "the skeleton reached the gathering point before the next AI turn")
        local gather = skeleton.Location
        Check(gather.Y > 24, "ATTACK_MOVE follows the detour around the buildings")
        skeleton.Teleport(gather + CVec.New(0, 8))
        Later(48, function()
            Check(skeleton.Location.Y < gather.Y + 5, "a lone idle unit eight cells from the gathering point advances")
        end)
    end)

    Later(400, function()
        local recruit = Actor.Create("demon-skeleton", true, { Owner = intervalBot, Location = CPos.New(45, 36) })
        Later(48, function()
            Check(not recruit.IsIdle and not PwTest.Hunting(recruit),
                "a recruit launched on its first turn at tick 416 leaves hunting off")
        end)
    end)

    local groupStarts = Snapshot(groupBot, { "elf-redelf", "elf-manaspread", "demon-warlock" })
    local squadCasters = Snapshot(groupBot, { "elf-manaspread", "demon-warlock" })
    Later(48, function()
        Check(Moved(squadCasters, 1) == 2, "ManaSpread and Warlock both count toward the five-unit threshold and join the attack")
    end)
    WaitFor("GroupBot attacks with ATTACK_UNIT 2", 1500, function()
        return Moved(groupStarts, 2) >= 2
    end, function()
        Later(100, function()
            Check(Moved(groupStarts, 2) == 2, "GroupBot sends exactly the larger of ATTACK_UNIT and ATTACK_UNIT_PS percent")
        end)
    end)

    local primNoStarts = Snapshot(primNo, { "primitive-giant", "primitive-bowmachine", "primitive-knight" })
    local primYesStarts = Snapshot(primYes, { "primitive-giant", "primitive-bowmachine", "primitive-knight" })
    WaitFor("PrimYes attacks with the FUN_0041c470 third-counter percent", 1500, function()
        return Moved(primYesStarts, 2) > 0
    end, function()
        Check(Moved(primNoStarts, 2) == 0,
            "PrimNo (one counter short under the FUN_0041c470 third-counter percent) stays home")
        Check(Count(primNo, "primitive-giant") == 4 and Count(primNo, "primitive-bowmachine") == 2 and Count(primNo, "primitive-knight") == 1,
            "PrimNo keeps its placed counters")
        Check(Count(primYes, "primitive-giant") == 5 and Count(primYes, "primitive-bowmachine") == 2 and Count(primYes, "primitive-knight") == 1,
            "PrimYes keeps its placed counters")
    end)

    local popStarts = Snapshot(popBot, { "demon-devil" })
    Later(12, function()
        -- The first hunter is wounded. Its strength relative to the second Devil is below 34 percent.
        for i = 0, 4 do
            Check(PwTest.Hunting(Map.NamedActor("PopBotDevil" .. i)) == (i == 0 or i == 2),
                "HUNT uses the strength of hunters and home units for Devil " .. i)
        end
    end)
    local popCounterStarts = Snapshot(popCounterBot, { "demon-devil" })
    local popWinStarts = Snapshot(popWinBot, { "demon-devil" })
    WaitFor("PopCounterBot and PopWinBot attack above the population threshold", 1500, function()
        return Moved(popCounterStarts, 2) > 0 and Moved(popWinStarts, 2) > 0
    end, function()
        Check(Moved(popStarts, 2) == 0, "PopBot with every attack setting off stays home above the population threshold")
    end)

    local flyer = Map.NamedActor("FlightDragon")
    local hunter = Map.NamedActor("HunterDragon")
    WaitFor("FlightHunter recruits its dragon after takeoff", 500, function()
        return not hunter.IsDead and PwTest.Hunting(hunter)
    end)
    WaitFor("FlightBot reaches the halfway gathering point", 500, function()
        return not flyer.IsDead and math.abs(flyer.Location.X - 39) <= 2
    end)
    WaitFor("FlightBot sends its dragon beyond the halfway gathering point", 1500, function()
        return not flyer.IsDead and flyer.Location.X >= 55
    end)

    FinishWhenDone("CAMPAIGN AI", 25000)
end
