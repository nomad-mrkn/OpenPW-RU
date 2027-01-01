-- Test: Campaign story items (rules/campaign.yaml ^StoryItem, scripts/campaign.lua action 2).
-- The campaign script runs in this context with mission.lua (the script's own fixture) and campaign-items-run.lua
-- (test helpers); this script drives units and observes the world. Action values from OPW-47i db/campaign.json:
-- E05 trigger 8 spawns item 22 (1022 - 1000) at location 2; P11 trigger 13 spawns item 18 (1018 - 1000) at location 4.
-- The item lies at the location rectangle's centre. An enemy walking over it leaves it; a unit of the human player
-- (item 22) or an ally (item 18) removes it. Story items are neutral, cannot be equipped, and have original names.
local TestTick, CampaignTick, CampaignWorldLoaded = Tick, CampaignTickFromLoadOrder, WorldLoaded

local function At(x, y) return CPos.New(x, y) end

local function Near(cell, type)
    return Map.ActorsInCircle(Map.CenterOfCell(cell), WDist.New(256), function(a) return a.Type == type end)
end

local Enemy, Human, Ally, enemy, human, ally, item22, item18

local function RoleChecks()
    WaitFor("the ally removes the story item it walks onto", 300, function()
        return item18.IsDead or not item18.IsInWorld
    end, function(ok)
        if not ok then return end
        Check(item22 ~= nil and (item22.IsDead or not item22.IsInWorld), "the human removed the other story item")
    end)
end

local function StartCheck()
    local bush = UserInterface.GetFluentMessage("actor-berry-bush.name")
    Check(bush == "Berry bush" or bush == "Ягодный куст", "recognised the tooltip language")
    local russian = bush == "Ягодный куст"
    WaitFor("action 2 spawns story-item-22 at location 2", 60, function()
        item22 = Near(At(10, 10), "story-item-22")[1]
        return item22 ~= nil
    end, function(ok)
        if not ok then return end
        Check(item22.Location == At(10, 10), "story-item-22 is at location 2's centre cell (" .. item22.Location.X .. "," .. item22.Location.Y .. ")")
        Check(PwTest.Tooltip(item22) == (russian and "Волшебный жезл Неулли" or "The Sorcerous of the Neuully"),
            "story-item-22 tooltip is '" .. PwTest.Tooltip(item22) .. "'")
        WaitFor("action 2 spawns story-item-18 at location 4", 60, function()
            item18 = Near(At(19, 10), "story-item-18")[1]
            return item18 ~= nil
        end, function(ok2)
            if not ok2 then return end
            Check(item18.Location == At(19, 10), "story-item-18 is at location 4's centre cell (" .. item18.Location.X .. "," .. item18.Location.Y .. ")")
            Check(PwTest.Tooltip(item18) == (russian and "Юрский Меч" or "The Sword of Jurrasic"),
                "story-item-18 tooltip is '" .. PwTest.Tooltip(item18) .. "'")
            Enemy = Player.GetPlayer("Enemy")
            Human = Player.GetPlayer("Human")
            Ally = Player.GetPlayer("Ally")
            local eater = Actor.Create("primitive-powerman", true, { Owner = Human, Location = At(41, 40) })
            local food = Actor.Create("meat-small", true, { Owner = Human, Location = At(43, 40) })
            local items = { Map.NamedActor("Quest14"), Map.NamedActor("Quest16"), Map.NamedActor("Quest19"), item18, item22 }
            Later(1, function()
                Check(PwTest.CanOrder(eater, "PwPickUpMeat", food), "the carrier can target ordinary Food")
                for _, item in ipairs(items) do
                    Check(not PwTest.CanOrder(eater, "PwPickUpMeat", item), item.Type .. " rejects the pickup cursor")
                    PwTest.OrderOn(eater, "PwPickUpMeat", item)
                end
            end)
            Later(35, function()
                Check(PwTest.CarriedMeat(eater) == 0, "forced orders leave the carrier empty")
                for i = 1, 3 do
                    local item = items[i]
                    Check(item.IsInWorld, item.Type .. " survives pickup orders and the first decay pulse")
                    item.Destroy()
                end
                Later(1, function()
                    Check(not items[1].IsInWorld and not items[2].IsInWorld and not items[3].IsInWorld,
                        "a script can remove all three static story types")
                end)
            end)
            enemy = Actor.Create("primitive-buildman", true, { Owner = Enemy, Location = At(5, 10) })
            human = Actor.Create("primitive-buildman", true, { Owner = Human, Location = At(7, 10) })
            ally = Actor.Create("primitive-buildman", true, { Owner = Ally, Location = At(16, 10) })
            enemy.Stance = "HoldFire"
            human.Stance = "HoldFire"
            ally.Stance = "HoldFire"
            Later(1, function()
                enemy.Move(At(10, 10))
                WaitFor("the enemy walks onto story-item-22", 300, function() return enemy.Location == At(10, 10) end, function(ok3)
                    if not ok3 then return end
                    Check(not item22.IsDead and item22.IsInWorld, "an enemy does not remove story-item-22")
                    enemy.Move(At(19, 10))
                    WaitFor("the enemy walks onto story-item-18", 300, function() return enemy.Location == At(19, 10) end, function(ok4)
                        if not ok4 then return end
                        Check(not item18.IsDead and item18.IsInWorld, "an enemy does not remove story-item-18")
                        enemy.Move(At(5, 10))
                        WaitFor("the enemy leaves the items", 300, function() return enemy.Location == At(5, 10) end, function()
                            human.Move(At(10, 10))
                            WaitFor("the human removes story-item-22", 300, function()
                                return item22.IsDead or not item22.IsInWorld
                            end, function(ok5)
                                if not ok5 then return end
                                Check(not item18.IsDead and item18.IsInWorld, "the human does not remove story-item-18")
                                ally.Move(At(19, 10))
                                RoleChecks()
                            end)
                        end)
                    end)
                end)
            end)
        end)
    end)
end

WorldLoaded = function()
    CampaignWorldLoaded()
    Later(5, StartCheck)
    FinishWhenDone("STORYITEMS", 1200)
end

function Tick()
    TestTick()
    if not finished and CampaignTick then CampaignTick() end
end
