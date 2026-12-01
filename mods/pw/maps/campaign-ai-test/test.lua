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

    FinishWhenDone("CAMPAIGN AI", 25000)
end
