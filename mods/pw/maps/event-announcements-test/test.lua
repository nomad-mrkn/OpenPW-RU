-- Event announcements, with Multi0 as the local Primitive player.
-- Training waits for a successful exit. A same-tick scripted spawn, ordinary queue, remote queue and
-- a unit without a Trained voice stay quiet.
-- Research sounds once when the local queue completes. Direct, duplicate and remote research stay quiet.
-- Construction sounds at completion for the local builder.
-- Only qualifying damage warns the local player. Unit and building hits share a wall-clock cooldown.

local workerType = "primitive-buildman"
local upgrade = "primitive-upgrade-gathering-amount-1"
local trainingCue = { "primitive-buildman-trained-0.wav" }
local researchCue = { "ui-29.wav", "ui-30.wav", "ui-31.wav", "ui-32.wav" }
local builtCue = { "primitive-buildman-built-0.wav" }
local attackCue = { "primitive-under-attack-1.wav", "primitive-under-attack-2.wav" }
local me, enemy

local function CheckSound(clips, count, message)
    Check(PwTest.SoundCount(clips) == count, message)
end

local function Training(nextCheck)
    local spawnTicks = { }
    Trigger.OnProduction(Sanctuary, function(_, unit)
        if unit.Type == workerType then
            spawnTicks[#spawnTicks + 1] = DateTime.GameTime
        end
    end)

    PwTest.Train(Sanctuary, workerType)
    Check(PwTest.QueueLength(Sanctuary) == 1, "training order starts a queue item")
    CheckSound(trainingCue, 0, "starting training is quiet")

    local duration = PwTest.Rule(workerType, "Buildable", "BuildDuration") / PwTime.TicksPerOriginal
    Later(duration + 5, function()
        Check(#spawnTicks == 0 and PwTest.QueueLength(Sanctuary) == 1, "completed work waits for a blocked exit")
        Check(PwTest.TrainingReady(Sanctuary, workerType), "the blocked item has finished its training time")
        CheckSound(trainingCue, 0, "blocked training is quiet")
        Sanctuary.Produce(workerType)
        Sanctuary.GrantCondition("open-exit")
        WaitFor("training retry and scripted production both spawn", 20, function() return #spawnTicks == 2 end, function(ok)
            if not ok then return end
            Check(spawnTicks[1] == spawnTicks[2], "scripted and queued units spawn in the same world tick")
            Check(PwTest.QueueLength(Sanctuary) == 0, "successful training clears its queue")
            CheckSound(trainingCue, 1, "the queued Buildman alone plays its head-relative training cue")
            Sanctuary.Produce(workerType)
            WaitFor("a second scripted unit spawns", 150, function() return #spawnTicks == 3 end, function(produced)
                if not produced then return end
                CheckSound(trainingCue, 1, "scripted production alone is quiet")
                EnemySanctuary.GrantCondition("open-exit")
                PwTest.Train(EnemySanctuary, workerType)
                PwTest.Train(Sanctuary, "announcement-other")
                PwTest.Train(Sanctuary, "announcement-silent")
                WaitFor("ordinary, remote and voiceless training all spawn", 200, function()
                    return #enemy.GetActorsByType(workerType) == 1 and
                        #me.GetActorsByType("announcement-other") == 1 and
                        #me.GetActorsByType("announcement-silent") == 1
                end, function(trained)
                    if not trained then return end
                    CheckSound(trainingCue, 1, "ordinary, remote and voiceless training stay quiet")
                    nextCheck()
                end)
            end)
        end)
    end)
end

local function Research(nextCheck)
    local direct = "primitive-upgrade-stonetower-detection-1"
    PwTest.CompleteUpgrade(me, direct)
    Check(PwTest.Researched(me, direct), "directly applied research updates the player state")
    CheckSound(researchCue, 0, "direct research is quiet")

    PwTest.Train(Sanctuary, upgrade)
    Check(PwTest.QueueLength(Sanctuary) == 1 and not PwTest.Researched(me, upgrade), "local research begins in the queue")
    CheckSound(researchCue, 0, "starting research is quiet")
    WaitFor("the local queue records the upgrade", 40, function() return PwTest.Researched(me, upgrade) end, function(ok)
        if not ok then return end
        CheckSound({ "ui-29.wav" }, 1, "Primitive research plays its head-relative cue")
        PwTest.Train(Sanctuary, upgrade)
        Check(PwTest.QueueLength(Sanctuary) == 0, "an already researched level cannot queue again")
        PwTest.Train(EnemySanctuary, upgrade)
        WaitFor("the remote queue records the upgrade", 40, function() return PwTest.Researched(enemy, upgrade) end, function(done)
            if not done then return end
            CheckSound(researchCue, 1, "duplicate and remote research stay quiet")
            nextCheck()
        end)
    end)
end

local function Construction(nextCheck)
    local localBuilder = Actor.Create(workerType, true, { Owner = me, Location = CPos.New(4, 17) })
    local remoteBuilder = Actor.Create(workerType, true, { Owner = enemy, Location = CPos.New(20, 17) })
    localBuilder.Stance = "HoldFire"
    remoteBuilder.Stance = "HoldFire"
    local place = CPos.New(6, 17)
    local remotePlace = CPos.New(22, 17)
    local house, remoteHouse
    local function FindHouse(owner, cell)
        return Utils.Where(owner.GetActorsByType("primitive-house"), function(a) return a.Location == cell end)[1]
    end

    PwTest.Construct(localBuilder, "primitive-house", place)
    PwTest.Construct(remoteBuilder, "primitive-house", remotePlace)
    WaitFor("both sites are placed", 80, function()
        house, remoteHouse = FindHouse(me, place), FindHouse(enemy, remotePlace)
        return house ~= nil and remoteHouse ~= nil
    end, function(ok)
        if not ok then return end
        Check(not PwTest.Finished(house) and not PwTest.Finished(remoteHouse), "both sites are still under construction")
        CheckSound(builtCue, 0, "construction in progress is quiet")
        local duration = PwTest.Rule("primitive-house", "UnderConstruction", "Duration") / PwTime.TicksPerOriginal
        WaitFor("both builders finish their Houses", duration + 100, function()
            return PwTest.Finished(house) and PwTest.Finished(remoteHouse)
        end, function(done)
            if not done then return end
            CheckSound(builtCue, 1, "only the local builder's completion plays a head-relative cue")
            nextCheck(localBuilder, remoteBuilder, house)
        end)
    end)
end

local function Attack(localUnit, enemyUnit, house)
    PwTest.Damage(enemyUnit, 1, localUnit)
    PwTest.Damage(localUnit, 1, localUnit)
    PwTest.Damage(localUnit, 1)
    PwTest.Damage(localUnit, -1, enemyUnit)
    CheckSound(attackCue, 0, "remote damage, friendly damage, world damage and healing stay quiet")

    PwTest.Damage(localUnit, 1, enemyUnit)
    CheckSound(attackCue, 1, "local unit damage plays one head-relative faction warning")
    local warned = PwTest.WallTime
    PwTest.Damage(house, 1, enemyUnit)
    CheckSound(attackCue, 1, "a building hit shares the unit warning's cooldown")
    -- Uncapped simulation can advance many original ticks while the wall clock advances ten seconds.
    WaitFor("the ten-second attack cooldown elapses", 1000000, function() return PwTest.WallTime - warned >= 10000 end, function(ok)
        if not ok then return end
        PwTest.Damage(house, 1, enemyUnit)
        CheckSound(attackCue, 2, "building damage plays a faction warning after the cooldown")
    end)
end

local FinishTest = Finish
Finish = function()
    PwTest.EndSoundCapture()
    FinishTest()
end

WorldLoaded = function()
    me = Player.GetPlayer("Multi0")
    enemy = Player.GetPlayer("Enemy")
    me.Cash, enemy.Cash = 5000, 5000
    Later(2, function()
        PwTest.BeginSoundCapture()
        Training(function()
            Research(function() Construction(Attack) end)
        end)
    end)
    FinishWhenDone("EVENT ANNOUNCEMENTS", 1001000)
end
