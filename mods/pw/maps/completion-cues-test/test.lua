-- Test: Completion cues' construction and research triggers.
-- 1. A preplaced Sanctuary starts complete. An ordered House starts unfinished, then completes and releases its worker.
-- 2. A second House destroyed before completion is removed and supplies no population.
-- 3. Queued Sanctuary research registers once, at completion, and then leaves the queue.
-- 4. A scripted grant while research is queued is retained when the queue drains.
-- 5. The cues: the completed House adds a construction pulse on the minimap and a "Construction complete" line, the
--    research a research pulse and a "Research complete" line, a trained BuildMan a training pulse and no line; a pulse
--    is gone after its lifetime (24 original ticks).

local House = "primitive-house"
local Upgrade = "primitive-upgrade-gathering-amount-1"
local GrantedUpgrade = "primitive-upgrade-stonetower-detection-1"
local Worker = "primitive-buildman"

local HasCue = function(player, kind)
    return string.find("," .. PwTest.CompletionCues(player) .. ",", "," .. kind .. ",", 1, true) ~= nil
end

local HasLine = function(text)
    return string.find(PwTest.CompletionNotices(), text, 1, true) ~= nil
end

local FindHouse = function(player, cell)
    for _, house in ipairs(player.GetActorsByType(House)) do
        if house.Location == cell then return house end
    end
end

local Build = function(player, builder, cell, onPlaced)
    PwTest.Construct(builder, House, cell)
    WaitFor("the worker places the House at " .. tostring(cell), 200,
        function() return FindHouse(player, cell) ~= nil end,
        function(ok)
            if not ok then return end
            local house = FindHouse(player, cell)
            Check(not PwTest.Finished(house), "a placed House starts unfinished")
            onPlaced(house)
        end)
end

WorldLoaded = function()
    local player = Sanctuary.Owner
    player.Cash = 5000
    local buildTime = PwTest.Rule(House, "UnderConstruction", "Duration") / PwTime.Ticks(1)
    local researchTime = PwTest.Rule(Upgrade, "Buildable", "BuildDuration") / PwTime.Ticks(1)
    local grantTime = PwTest.Rule(GrantedUpgrade, "Buildable", "BuildDuration") / PwTime.Ticks(1)
    local trainTime = PwTest.Rule(Worker, "Buildable", "BuildDuration") / PwTime.Ticks(1)
    FinishWhenDone("COMPLETION CUES", researchTime + grantTime + trainTime + 700)

    Later(5, function()
        Check(PwTest.Finished(Sanctuary), "the preplaced Sanctuary starts complete")
        Build(player, Builder, CPos.New(4, 7), function(house)
            WaitFor("the House completes", buildTime + 200, function() return PwTest.Finished(house) end,
                function(ok)
                    if not ok then return end
                    Check(HasCue(player, "Construction"), "the completed House adds a construction pulse (" .. PwTest.CompletionCues(player) .. ")")
                    Check(HasLine("Construction complete: "), "the completed House adds a Construction complete line")
                    Later(90, function() Check(not HasCue(player, "Construction"), "the construction pulse is gone after its lifetime") end)
                    Later(2, function()
                        Check(Builder.IsInWorld, "the completed House releases its worker")
                        local sanctuaryLimit = PwTest.Rule("primitive-sanctuary", "ProvidesPopulation", "Amount")
                        local houseLimit = PwTest.Rule(House, "ProvidesPopulation", "Amount")
                        Check(PwTest.PopulationLimit(player) == sanctuaryLimit + houseLimit, "only the completed House supplies population")
                    end)
                end)
        end)
        Build(player, OtherBuilder, CPos.New(15, 8), function(house)
            house.Kill()
            Later(buildTime, function()
                Check(house.IsDead and FindHouse(player, CPos.New(15, 8)) == nil, "the destroyed House is removed")
            end)
        end)

        PwTest.Train(Sanctuary, Upgrade)
        PwTest.Train(Sanctuary, Upgrade)
        Check(PwTest.QueueLength(Sanctuary) == 1, "the Sanctuary queues the upgrade once")
        Check(not PwTest.Researched(player, Upgrade), "queued research is initially unregistered")
        WaitFor("the Sanctuary completes research", researchTime + 100,
            function() return PwTest.Researched(player, Upgrade) end,
            function(ok)
                if not ok then return end
                Check(PwTest.QueueLength(Sanctuary) == 0, "completed research leaves the queue")
                Check(HasCue(player, "Research"), "completed research adds a research pulse (" .. PwTest.CompletionCues(player) .. ")")
                Check(HasLine("Research complete: "), "completed research adds a Research complete line")
                PwTest.Train(Sanctuary, Upgrade)
                Check(PwTest.QueueLength(Sanctuary) == 0, "a completed upgrade level cannot be requeued")
                PwTest.Train(Sanctuary, GrantedUpgrade)
                Check(PwTest.QueueLength(Sanctuary) == 1, "the second upgrade is queued before the scripted grant")
                PwTest.CompleteUpgrade(player, GrantedUpgrade)
                WaitFor("the granted upgrade clears the queue", grantTime + 100,
                    function() return PwTest.QueueLength(Sanctuary) == 0 end,
                    function()
                        Check(PwTest.Researched(player, GrantedUpgrade), "the scripted grant is retained")
                        PwTest.Train(Sanctuary, Worker)
                        WaitFor("a trained BuildMan adds a training pulse", trainTime + 200,
                            function() return HasCue(player, "Training") end,
                            function(trained)
                                if trained then Check(PwTest.CompletionNotices() == "", "training adds no text line (" .. PwTest.CompletionNotices() .. ")") end
                            end)
                    end)
            end)
    end)
end
