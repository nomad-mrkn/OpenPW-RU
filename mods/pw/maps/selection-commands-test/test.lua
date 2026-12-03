-- Selection commands and selected-unit stats in the English in-game panel.
-- Check the grid and existing commands across all four races; show health and caster mana only where applicable.
-- Exercise all ten Guard/Hold registrations, split selections, auto-targeting, and stale selection during input.

local guard, hold = 3, 4
local units
local function Select(actor)
    PwTest.Select(actor)
    PwTest.RefreshSelectionPanels()
end

local function Cell(index, text)
    local actual = PwTest.CommandCell(index)
    Check(actual:sub(1, #text) == text and (text ~= "" or actual == ""),
        "cell " .. index .. " shows " .. (text == "" and "nothing" or text) .. " (got " .. actual .. ")")
end

local function Click(index)
    Check(PwTest.ClickCommandCell(index), "click command in cell " .. index)
end

local function HasStat(text)
    return string.find(PwTest.SelectionStats(), text, 1, true) ~= nil
end

local function CheckGrid(actor, positionCommands, ability)
    Select(actor)
    Cell(0, "Attack")
    Cell(1, "Hunt")
    Cell(2, "Patrol")
    Cell(guard, positionCommands and "Guard" or "")
    Cell(hold, positionCommands and "Hold Position" or "")
    if positionCommands then
        Check(PwTest.PositionControlsAligned(), actor.Type .. " position controls align with the command grid")
    end
    Cell(5, ability or "")
end

local function CheckBuildChoices(count)
    local actual = 0
    for i = 5, 15 do
        if i ~= 8 and i ~= 9 and PwTest.CommandCell(i) ~= "" then actual = actual + 1 end
    end
    Check(actual == count, "build category shows " .. count .. " choices (got " .. actual .. ")")
end

local function CheckManaSpend()
    Select(WhiteElf)
    Click(5)
    Check(PwTest.InputMode() == "AbilityOrderGenerator", "Shield enters ability targeting")
    local mana = PwTest.Mana(WhiteElf)
    PwTest.CastOn(WhiteElf, "shield", RedElf)
    WaitFor("Shield spends displayed mana", 100, function()
        return PwTest.Shield(RedElf) > 0
    end, function()
        PwTest.RefreshSelectionPanels()
        Check(PwTest.Mana(WhiteElf) < mana and HasStat("Mana " .. PwTest.Mana(WhiteElf) .. "/" .. PwTest.MaxMana(WhiteElf)),
            "mana caption updates after casting Shield")
    end)
end

local function Presentation()
    Player.GetPlayer("Multi0").Cash = 5000
    CheckGrid(Chief, true, "Locked: Fall out")
    local full = PwTest.SelectionHealthWidth()
    Check(full > 0 and HasStat("HP " .. Chief.Health .. "/" .. Chief.MaxHealth), "Chief displays full health")
    Chief.Health = math.floor(Chief.MaxHealth / 2)
    PwTest.RefreshSelectionPanels()
    local damaged = PwTest.SelectionHealthWidth()
    Check(damaged > 0 and damaged < full and HasStat("HP " .. Chief.Health .. "/" .. Chief.MaxHealth),
        "health fill and caption update together after damage")
    Check(HasStat("Mana " .. PwTest.Mana(Chief) .. "/" .. PwTest.MaxMana(Chief)), "Chief displays mana")

    CheckGrid(RedElf, true, "Locked: Thunder bolt")
    PwTest.GiveLevels(RedElf, 1)
    PwTest.RefreshSelectionPanels()
    Cell(5, "Thunder bolt")
    CheckGrid(WhiteElf, true, "Locked: Shield")
    Cell(6, "Locked: Mass temper")
    PwTest.GiveLevels(WhiteElf, 1)
    PwTest.RefreshSelectionPanels()
    Cell(5, "Shield")
    Cell(6, "Locked: Mass temper")
    CheckGrid(Velocis, false, "Locked: Disguise")
    Check(not HasStat("Mana "), "Tyrano units without mana show no mana")
    CheckGrid(Dilophos, true, "Locked: Disguise")
    CheckGrid(Skeleton, true)
    Check(HasStat("KP ") and not HasStat("Mana "), "Skeleton shows kill points without mana")
    Select(ZeroMana)
    Check(PwTest.MaxMana(ZeroMana) == 0 and not HasStat("Mana "), "zero-capacity mana stays hidden")

    CheckGrid(Buildman, true)
    Cell(8, "Base buildings")
    Cell(9, "War buildings")
    CheckBuildChoices(0)
    Click(8)
    PwTest.RefreshSelectionPanels()
    CheckBuildChoices(2)
    Click(5)
    Check(PwTest.InputMode() == "BuildAtCellOrderGenerator", "available building enters placement mode")
    Click(9)
    PwTest.RefreshSelectionPanels()
    CheckBuildChoices(8)
    Click(9)
    PwTest.RefreshSelectionPanels()
    CheckBuildChoices(0)

    PwTest.SetMeat(Powerman, 1)
    PwTest.SelectAll({ Buildman, Powerman, Chief, Revolver })
    PwTest.RefreshSelectionPanels()
    Click(9)
    PwTest.RefreshSelectionPanels()
    Cell(2, "Locked: Unload")
    Cell(15, "Share meat")
    CheckBuildChoices(9) -- Count the eight buildings and the Share meat button.
    PwTest.SetMeat(Powerman, 0)

    Select(Sanctuary)
    Cell(guard, "Improve Gathering Amount")
    Cell(hold, "Improve StoneTower Detection")
    Cell(0, "BuildMan")
    local queued = PwTest.QueueLength(Sanctuary)
    Click(0)
    WaitFor("training still uses the production queue", 45, function()
        return PwTest.QueueLength(Sanctuary) > queued
    end)
end

local function StaleSelection()
    Select(Zombie)
    Click(hold)
    WaitFor("Zombie enters Hold before disposal", 50, function()
        return PwTest.Holding(Zombie)
    end, function()
        Check(PwTest.HoldHighlighted(), "Hold highlights for living Zombie")
        Click(0)
        local mode = PwTest.InputMode()
        Check(mode == "PwAttackMoveOrderGenerator", "Zombie has pending Attack targeting")
        PwTest.DisposeActor(Zombie)
        PwTest.AfterFrameEnd(Expect("disposed selection checked before panel tick", function()
            Check(not Zombie.IsInWorld and not PwTest.HoldHighlighted(), "disposed Zombie clears cached Hold highlight")
            Click(hold)
            Click(guard)
            Check(PwTest.InputMode() == mode, "stale-only position clicks leave map targeting active")
            PwTest.RefreshSelectionPanels()
            Cell(hold, "")
            Check(PwTest.SelectionHealthWidth() == 0, "selection clears after Zombie disposal")
        end))
    end)
end

local function TransferredSelection()
    Select(Devil)
    Click(hold)
    WaitFor("Devil enters Hold before ownership change", 50, function()
        return PwTest.Holding(Devil)
    end, function()
        PwTest.SelectAll({ Devil, Skeleton })
        PwTest.RefreshSelectionPanels()
        Check(not PwTest.HoldHighlighted(), "the non-holding Skeleton prevents the mixed highlight")
        local enemy = Player.GetPlayer("Enemy")
        Skeleton.Owner = enemy
        PwTest.AfterFrameEnd(Expect("transferred selection checked before panel tick", function()
            Check(Skeleton.IsInWorld and Skeleton.Owner == enemy, "Skeleton changes owner while selected")
            Check(PwTest.HoldHighlighted(), "cached Hold highlight considers only the remaining local actor")
            PwTest.MoveOrder(Devil, Devil.Location + CVec.New(1, 0))
            Check(not PwTest.Holding(Devil), "Move releases the remaining local actor")
            Click(hold)
            WaitFor("mixed stale selection still reaches the local actor", 50, function()
                return PwTest.Holding(Devil)
            end, function()
                Check(not PwTest.Holding(Skeleton), "Hold skips the transferred Skeleton")
                StaleSelection()
            end)
        end))
    end)
end

local function GuardCombat(fighter)
    local start = fighter.CenterPosition
    local enemyCell = fighter.Location + CVec.New(4, 0)
    local target = Actor.Create("guard-target", true, { Owner = Player.GetPlayer("Enemy"), Location = enemyCell })
    WaitFor("guarding fighter pursues and kills a hostile outside melee range", 260, function()
        return target.IsDead
    end, function()
        Later(10, function()
            local combatPosition = fighter.CenterPosition
            Check(combatPosition ~= start, "Guard allows pursuit away from the stopping position")
            Later(20, function()
                Check(fighter.IsIdle and fighter.CenterPosition == combatPosition,
                    "after target loss Guard stays at the combat position")
                TransferredSelection()
            end)
        end)
    end)
end

local function CheckGuard(stances)
    Click(guard)
    WaitFor("Guard releases every held unit", 50, function()
        for _, unit in ipairs(units) do
            if PwTest.Holding(unit) then return false end
        end
        return true
    end, function()
        for i, unit in ipairs(units) do
            Check(PwTest.Stance(unit) == stances[i], unit.Type .. " restores its original stance")
        end
        Check(PwTest.Hunting(Powerman), "Hold and Guard preserve the Hunt toggle")
        Later(10, function()
            local halted = Powerman.CenterPosition
            Later(12, function()
                Check(Powerman.IsIdle and Powerman.CenterPosition == halted, "Guard interrupts ordinary movement")
                GuardCombat(Powerman)
            end)
        end)
    end)
end

local function CheckHold(stances)
    local stopped = {}
    for i, unit in ipairs(units) do stopped[i] = unit.CenterPosition end
    Later(12, function()
        for i, unit in ipairs(units) do
            Check(unit.CenterPosition == stopped[i], unit.Type .. " stays in place on Hold")
        end
        PwTest.MoveOrder(Powerman, Powerman.Location + CVec.New(8, 0))
        Check(not PwTest.Holding(Powerman) and PwTest.Holding(Buildman),
            "move releases Hold on its subject only")
        Check(not PwTest.HoldHighlighted(), "mixed Hold selection does not highlight")
        Later(6, function() CheckGuard(stances) end)
    end)
end

local function PositionOrders()
    PwTest.SelectAll(units)
    PwTest.RefreshSelectionPanels()
    local stances, origin = {}, {}
    for i, unit in ipairs(units) do
        stances[i] = PwTest.Stance(unit)
        origin[i] = unit.CenterPosition
        PwTest.MoveOrder(unit, unit.Location + CVec.New(9, 0))
    end
    WaitFor("all registered units begin moving", 80, function()
        for i, unit in ipairs(units) do
            if unit.CenterPosition == origin[i] then return false end
        end
        return true
    end, function()
        Click(hold)
        WaitFor("Hold reaches all ten registered actor types", 50, function()
            for _, unit in ipairs(units) do
                if not PwTest.Holding(unit) then return false end
            end
            return true
        end, function()
            Check(PwTest.HoldHighlighted(), "Hold highlights when every eligible unit holds")
            for _, unit in ipairs(units) do
                Check(PwTest.Stance(unit) == "Defend", unit.Type .. " switches to stationary targeting")
            end
            Later(10, function() CheckHold(stances) end)
        end)
    end)
end

WorldLoaded = function()
    units = { Buildman, Powerman, Chief, RedElf, WhiteElf, Masos, Dilophos, Skeleton, Devil, Zombie }
    Later(3, Presentation)
    Later(8, CheckManaSpend)
    Later(115, function()
        Select(Powerman)
        Check(not HasStat("Mana "), "ordinary fighter has no mana caption")
        Click(0)
        Check(PwTest.InputMode() == "PwAttackMoveOrderGenerator", "Attack still targets the map")
        Click(2)
        Check(PwTest.InputMode() == "PatrolOrderGenerator", "Patrol still targets the map")
        Click(guard)
        Check(PwTest.InputMode() ~= "PatrolOrderGenerator", "Guard clears pending Patrol targeting")
        Click(1)
        WaitFor("Hunt still toggles through the command grid", 50, function()
            return PwTest.Hunting(Powerman)
        end, PositionOrders)
    end)
    FinishWhenDone("SELECTION COMMANDS", 700)
end