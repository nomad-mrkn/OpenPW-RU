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

    -- The Insect costs 100 up front. The builder walks to the Tomb site before paying 200.
    local tight = Player.GetPlayer("TightBudget")
    local full = Player.GetPlayer("FullBudget")
    tight.Cash = 200
    full.Cash = 300
    Later(14, function()
        Check(tight.Cash == 100 and Map.NamedActor("TightWorker").IsIdle,
            "a prepaid Insect leaves too little cash to dispatch the Tomb builder")
        Check(full.Cash == 200 and not Map.NamedActor("FullWorker").IsIdle,
            "exactly enough cash for an Insect and Tomb dispatches the builder on the same turn")
    end)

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
    -- First Heaven to Fort and Scout scores 41 + 8/4 = 40 + 12/4. Fort comes first.
    -- Rounding the origin to a cell or using the second Heaven favors Scout, as do its nearer tower and unit.
    -- A new, strictly closer Scout base must not pull Sieger away from Fort.
    sieger.Cash = 20000
    Later(12, function()
        Check(Count(sieger, "elf-heaven") == 2 and Count(Player.GetPlayer("Scout"), "primitive-sanctuary") == 1,
            "Sieger starts with two anchors and Scout contests Fort at equal main-building rank")
        Actor.Create("primitive-sanctuary", true, { Owner = Player.GetPlayer("Scout"), Location = CPos.New(54, 68) })
    end)
    Later(170, function()
        Actor.Create("demon-mudman", true, { Owner = Player.GetPlayer("Fort"), Location = CPos.New(78, 66) })
    end)
    WaitFor("Sieger trains a Pixie, its detector, against Fort's invisible MudMan", 9000, function()
        return Count(sieger, "elf-pixie") >= 1
    end)
    WaitFor("Sieger trains a Dragon, its siege unit, against Fort's 3 StoneTowers", 25000, function()
        -- Either queue can finish first. Keep Fort alive until both counters exist.
        return Count(sieger, "elf-dragon") >= 1 and Count(sieger, "elf-pixie") >= 1
    end, function(ok)
        if not ok then return end
        Check(Count(sieger, "elf-pixie") == 1, "Fort's single MudMan calls for one Pixie")
        local fort = Player.GetPlayer("Fort")
        for _, kind in ipairs({ "primitive-sanctuary", "primitive-stonetower", "demon-mudman" }) do
            for _, actor in ipairs(fort.GetActorsByType(kind)) do actor.Destroy() end
        end

        -- Only Scout can trigger the higher detector quota after Fort loses its last target.
        local scout = Player.GetPlayer("Scout")
        for x = 54, 57 do
            Actor.Create("demon-mudman", true, { Owner = scout, Location = CPos.New(x, 76) })
        end
        WaitFor("Sieger switches to Scout and trains a second Pixie against four MudMen", 4000, function()
            return Count(sieger, "elf-pixie") >= 2
        end)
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
    Check(PwTest.BelowHuntQuota(69, 99, 70) and not PwTest.BelowHuntQuota(70, 99, 70),
        "SET_HUNT 70 accepts 69 percent and rejects equality")
    Check(PwTest.BelowHuntQuota(0, 0, 70) and not PwTest.BelowHuntQuota(1, 0, 70),
        "the first hunter contributes to the next assignment even with no home strength")
    Check(PwTest.AssemblyWaiting(1, 2, 8) and not PwTest.AssemblyWaiting(1, 2, 9)
        and not PwTest.AssemblyWaiting(2, 2, 1), "a complete wave leaves early and a straggler waits through update eight")
    Check(PwTest.AssemblyStep(100, true) == 61 and PwTest.AssemblyStep(100, false) == 100,
        "the default 70 percent route window starts at step 61 and falls back to the target")
    primTrain.Cash = 799
    tyranoTrain.Cash = 5000
    passiveTyrano.Cash = 5000
    Later(10, function()
        Check(PwTest.QueueLength(Map.NamedActor("PrimTrainPowerhouse")) == 0 and
            PwTest.QueueLength(Map.NamedActor("PrimTrainSoldierHouse")) == 0 and primTrain.Cash == 799,
            "a one-berry research shortfall blocks ordinary production")
        Check(PwTest.QueueLength(Map.NamedActor("PrimTrainSanctuary")) == 0,
            "a reservation leaves the unaffordable research producer idle")
        primTrain.Cash = 5000
        local newer = Actor.Create("primitive-sanctuary", true, { Owner = primTrain, Location = CPos.New(43, 8) })
        Later(150, function()
            local gathering = "primitive-upgrade-gathering-amount-1"
            Check(PwTest.Training(newer, gathering), "the newer Sanctuary researches gathering")
            Check(not PwTest.Training(Map.NamedActor("PrimTrainSanctuary"), gathering), "the older Sanctuary skips gathering")
        end)
        Check(PwTest.QueueLength(Map.NamedActor("TyranoResearch")) == 0, "Mutant research waits for the next production pass")
    end)
    WaitFor("Tyrano researches Mutant Morphosis after the requested Mutant", 4500, function()
        return PwTest.Researched(tyranoTrain, "tyrano-upgrade-mutant-morphosis-1")
    end)
    WaitFor("Raider researches gathering at exactly two workers", 3000, function()
        return PwTest.Researched(raider, "demon-upgrade-gathering-amount-skill-1")
    end)
    WaitFor("PrimTrain uses the default worker target of zero", 3000, function()
        return PwTest.Researched(primTrain, "primitive-upgrade-gathering-amount-1")
    end, function()
        Check(not PwTest.Researched(counter, "elf-upgrade-gathering-amount-1"), "two Wizards stay below Counter's threshold of three")
        Check(not PwTest.Researched(passiveTyrano, "tyrano-upgrade-gathering-amount-1"), "passive players skip research")
    end)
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
    local soldier = Map.NamedActor("NewTargetSoldier0")
    Check(PwTest.CampaignAssembly(Map.NamedActor("IntervalBotDen"), soldier, skeleton) == soldier.Location,
        "an enemy unit is its own assembly point even when a ground route exists")
    Later(281, function()
        Check(skeleton.IsIdle, "the skeleton reached the gathering point before the next AI turn")
        local gather = skeleton.Location
        Check(gather.Y > 24, "ATTACK_MOVE follows the detour around the buildings")
        -- At 50% of this 30-step route, score steps 6 to 15. The midpoint alone is (54,27).
        Check(gather == CPos.New(47, 34), "ATTACK_MOVE chooses the first widest clearing in the ten-step window")
        skeleton.Teleport(gather + CVec.New(0, 8))
        Later(48, function()
            Check(skeleton.Location.Y < gather.Y + 5, "a lone idle unit eight cells from the gathering point advances")
        end)
    end)

    Later(400, function()
        local recruit = Actor.Create("demon-skeleton", true, { Owner = intervalBot, Location = CPos.New(45, 43) })
        Later(48, function()
            Check(not recruit.IsIdle and not PwTest.Hunting(recruit),
                "a recruit launched on its first turn at tick 416 leaves hunting off")
            recruit.Owner = passiveTyrano
            Later(72, function()
                local replacement = Actor.Create("demon-skeleton", true, { Owner = intervalBot, Location = CPos.New(45, 43) })
                Later(48, function()
                    Check(not replacement.IsIdle and not PwTest.Hunting(replacement),
                        "after losing its entire squad, IntervalBot attacks with the replacement at tick 544")
                end)
            end)
        end)
    end)

    local groupStarts = Snapshot(groupBot, { "elf-redelf", "elf-manaspread", "demon-warlock" })
    local squadCasters = Snapshot(groupBot, { "elf-manaspread", "demon-warlock" })
    Later(48, function()
        Check(Moved(squadCasters, 1) == 2, "GroupBot takes the first two actors, ManaSpread and Warlock, ahead of closer Red Elves")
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
    -- An owner-8 alien counts at startup despite dropping no meat. Remove it before takeoff finishes.
    Later(1, function() Map.NamedActor("OpeningAlien").Destroy() end)
    Later(12, function()
        local guard = Map.NamedActor("HouseGuard")
        Check(guard.IsInWorld and not PwTest.Hunting(guard), "a house cannot anchor the initial hunt")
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

    -- PopBot has no attack triggers. Keep an enemy beside a friendly damage source
    -- so a spurious alarm would still find a threat on the next AI turn.
    Later(1700, function()
        local den = Map.NamedActor("PopBotDen")
        local guard = Map.NamedActor("PopBotDevil1")
        local start = guard.Location
        local worker = Actor.Create("demon-insect", true, { Owner = popBot, Location = CPos.New(78, 73) })
        local enemy = Actor.Create("primitive-powerman", true, { Owner = Player.GetPlayer("NewTarget"), Location = CPos.New(79, 73) })
        for i = 0, 4 do Map.NamedActor("PopBotDevil" .. i).Stance = "HoldFire" end
        Later(1, function()
            enemy.Stance = "HoldFire"
            PwTest.Damage(den, 1, worker)
            PwTest.Damage(guard, 1, enemy)
        end)
        Later(150, function()
            Check(guard.Location == start, "friendly damage and attacks on fighters do not raise a campaign alarm")
            PwTest.Damage(den, 1, enemy)
            -- The alarm stays at (79,73). A six-cell diagonal measures 240 original pixels.
            enemy.Teleport(CPos.New(85, 67))
        end)
        Later(330, function()
            Check(guard.Location.Y < start.Y, "a threat six cells diagonally from the alarm still draws a home defender")
            Check(PwTest.Hunting(Map.NamedActor("PopBotDevil2")), "a campaign alarm leaves the hunter on duty")
        end)
    end)

    local flyer = Map.NamedActor("FlightDragon")
    local straggler = Map.NamedActor("FlightStraggler")
    local hunter = Map.NamedActor("HunterDragon")
    Later(80, function()
        local bow = Map.NamedActor("HunterBow")
        Check(bow.IsInWorld and not bow.IsDead and not PwTest.Hunting(bow), "FlightHunter leaves a BowMachine without the hunting flag at home")
    end)
    WaitFor("FlightHunter remembers the opening alien when its dragon finishes takeoff", 500, function()
        return not hunter.IsDead and PwTest.Hunting(hunter)
    end)
    WaitFor("FlightBot crosses the midpoint", 500, function()
        return not flyer.IsDead and math.abs(flyer.Location.X - 39) <= 2
    end)
    WaitFor("FlightBot approaches the target without a home building", 1500, function()
        return not flyer.IsDead and flyer.Location.X >= 55
    end, function(ok)
        if not ok then return end
        Check(not straggler.IsDead and straggler.Location.Y < 122,
            "the leader flies straight to the target while the second dragon is outside the assembly radius")
    end)

    FinishWhenDone("CAMPAIGN AI", 25000)
end
