-- OPW-47v: spells, status effects and Demon kill-point parity tests.
-- Headless checks against the Jw2_11 records (47i/47n) and the mod rules.
me = Player.GetPlayer("Multi0")
enemy = Player.GetPlayer("Enemy")
local ManaRegenSlack = 15

local function At(x, y) return CPos.New(x, y) end
local function Hold(actor) actor.Stance = "HoldFire" end
local function IsAirborne(actor)
    return string.find(PwTest.TargetTypes(actor), "Air") ~= nil
end

local function RuleSpell(actor, spell, field)
    return PwTest.Rule(actor, "PwSpell@" .. spell, field)
end
local function StrSpell(actor, spell, field)
    return PwTest.RuleString(actor, "PwSpell@" .. spell, field)
end
local function CheckRule(actor, trait, field, expected, label)
    local got = PwTest.Rule(actor, trait, field)
    Check(got == expected, label .. " " .. trait .. "." .. field .. " = " .. expected .. " (got " .. got .. ")")
end
local function CheckStr(actor, trait, field, expected, label)
    local got = PwTest.RuleString(actor, trait, field)
    Check(got == expected, label .. " " .. trait .. "." .. field .. " = " .. expected .. " (got " .. tostring(got) .. ")")
end
local function CheckSeq(image, seq, expected)
    local got = PwTest.SequenceLength(image, seq)
    Check(got == expected, image .. "/" .. seq .. " length " .. expected .. " (got " .. got .. ")")
    if got >= 0 then
        local tick = PwTest.SequenceTick(image, seq)
        Check(tick == 80, image .. "/" .. seq .. " tick 80 (got " .. tick .. ")")
    end
end

local function SpellTables()
    -- Jw2_11 field 0x158 in both editions. This checks the declaration, before contextual key conflicts.
    CheckStr("elf-redelf", "PwSpell@THUNDER-BOLT", "Hotkey", "B", "thunder-bolt")
    CheckStr("elf-whiteelf", "PwSpell@SHIELD", "Hotkey", "S", "shield")
    CheckStr("elf-whiteelf", "PwSpell@MASS-TEMPER", "Hotkey", "E", "mass-temper")
    CheckStr("elf-ranger", "PwSpell@TELEPORT", "Hotkey", "T", "teleport")
    CheckStr("elf-ranger", "PwSpell@JUMP-PORTAL", "Hotkey", "J", "jump-portal")
    CheckStr("elf-blueelf", "PwSpell@DROP-STONE", "Hotkey", "D", "drop-stone")
    CheckStr("elf-unicorn", "PwSpell@FAKE", "Hotkey", "F", "fake")
    CheckStr("elf-unicorn", "PwSpell@CURE", "Hotkey", "C", "cure")
    CheckStr("elf-manaspread", "PwSpell@METEOR", "Hotkey", "O", "meteor")
    CheckStr("elf-angelelf", "PwSpell@RESURRECT", "Hotkey", "R", "resurrect")
    CheckStr("demon-kelpa", "PwSpell@STONE-CURSE", "Hotkey", "S", "stone-curse")
    CheckStr("demon-warlock", "PwSpell@SUICIDE", "Hotkey", "U", "suicide")
    CheckStr("demon-warlock", "PwSpell@NOXIOUS-GAS", "Hotkey", "X", "noxious-gas")
    CheckStr("demon-warlock", "PwSpell@QUAKE", "Hotkey", "Q", "quake")
    CheckStr("demon-devil", "PwSpell@RISE-DEATH", "Hotkey", "R", "rise-death")
    -- Record 1: Thunder bolt (mana 40, level 1, hp_effect -80, hit frame 4, mask 31).
    CheckRule("elf-redelf", "PwSpell@THUNDER-BOLT", "ManaCost", 40, "Thunder bolt")
    CheckRule("elf-redelf", "PwSpell@THUNDER-BOLT", "MinLevel", 1, "Thunder bolt")
    CheckRule("elf-redelf", "PwSpell@THUNDER-BOLT", "Damage", 80, "Thunder bolt")
    CheckRule("elf-redelf", "PwSpell@THUNDER-BOLT", "Delay", 8, "Thunder bolt")
    CheckRule("elf-redelf", "PwSpell@THUNDER-BOLT", "TargetMask", 31, "Thunder bolt")
    -- Record 2: Shield (mana 60, level 1, hp_effect -480, hit frame 0, mask 29).
    CheckRule("elf-whiteelf", "PwSpell@SHIELD", "ManaCost", 60, "Shield")
    CheckRule("elf-whiteelf", "PwSpell@SHIELD", "MinLevel", 1, "Shield")
    CheckRule("elf-whiteelf", "PwSpell@SHIELD", "Shield", 480, "Shield")
    CheckRule("elf-whiteelf", "PwSpell@SHIELD", "TargetMask", 29, "Shield")
    CheckStr("elf-whiteelf", "PwSpell@SHIELD", "CastSequence", "cast", "Shield")
    -- Record 3: Mass temper (mana 50, level 3, hp_effect -160, 300 ticks, 56 px, mask 29).
    CheckRule("elf-whiteelf", "PwSpell@MASS-TEMPER", "ManaCost", 50, "Mass temper")
    CheckRule("elf-whiteelf", "PwSpell@MASS-TEMPER", "MinLevel", 3, "Mass temper")
    CheckRule("elf-whiteelf", "PwSpell@MASS-TEMPER", "Shield", 160, "Mass temper")
    CheckRule("elf-whiteelf", "PwSpell@MASS-TEMPER", "ShieldTicks", 600, "Mass temper")
    CheckRule("elf-whiteelf", "PwSpell@MASS-TEMPER", "Radius", 56 * 32, "Mass temper")
    CheckRule("elf-whiteelf", "PwSpell@MASS-TEMPER", "TargetMask", 29, "Mass temper")
    CheckStr("elf-whiteelf", "PwSpell@MASS-TEMPER", "CastSequence", "cast", "Mass temper")
    -- Record 4: Teleport (mana 65, level 0, place, mask 0).
    CheckRule("elf-ranger", "PwSpell@TELEPORT", "ManaCost", 65, "Teleport")
    CheckRule("elf-ranger", "PwSpell@TELEPORT", "MinLevel", 0, "Teleport")
    CheckRule("elf-ranger", "PwSpell@TELEPORT", "TargetMask", 0, "Teleport")
    CheckStr("elf-ranger", "PwSpell@TELEPORT", "CastSequence", "cast", "Teleport")
    CheckStr("elf-ranger", "PwSpell@TELEPORT", "Teleport", "True", "Teleport")
    -- Record 5: Jump portal (mana 65, level 3, 54 ticks, 48 px, throw every 4 ticks, mask 29).
    CheckRule("elf-ranger", "PwSpell@JUMP-PORTAL", "ManaCost", 65, "Jump portal")
    CheckRule("elf-ranger", "PwSpell@JUMP-PORTAL", "MinLevel", 3, "Jump portal")
    CheckRule("elf-ranger", "PwSpell@JUMP-PORTAL", "PortalTicks", 108, "Jump portal")
    CheckRule("elf-ranger", "PwSpell@JUMP-PORTAL", "StepInterval", 8, "Jump portal")
    CheckRule("elf-ranger", "PwSpell@JUMP-PORTAL", "Radius", 48 * 32, "Jump portal")
    CheckRule("elf-ranger", "PwSpell@JUMP-PORTAL", "TargetMask", 29, "Jump portal")
    CheckStr("elf-ranger", "PwSpell@JUMP-PORTAL", "CastSequence", "cast", "Jump portal")
    -- Record 6: Drop stone (mana 65, level 1, 200 damage, hit frame 3, 64 px, mask 23).
    CheckRule("elf-blueelf", "PwSpell@DROP-STONE", "ManaCost", 65, "Drop stone")
    CheckRule("elf-blueelf", "PwSpell@DROP-STONE", "MinLevel", 1, "Drop stone")
    CheckRule("elf-blueelf", "PwSpell@DROP-STONE", "Damage", 200, "Drop stone")
    CheckRule("elf-blueelf", "PwSpell@DROP-STONE", "Delay", 6, "Drop stone")
    CheckRule("elf-blueelf", "PwSpell@DROP-STONE", "Radius", 64 * 32, "Drop stone")
    CheckRule("elf-blueelf", "PwSpell@DROP-STONE", "TargetMask", 23, "Drop stone")
    CheckStr("elf-blueelf", "PwSpell@DROP-STONE", "CastSequence", "cast", "Drop stone")
    -- Record 18: Cure (mana 1, 1 per step, heal 2, 15 steps of 1 tick, rune 96 px, mask 29).
    CheckRule("elf-unicorn", "PwSpell@CURE", "ManaCost", 1, "Cure")
    CheckRule("elf-unicorn", "PwSpell@CURE", "ManaPerStep", 1, "Cure")
    CheckRule("elf-unicorn", "PwSpell@CURE", "Heal", 2, "Cure")
    CheckRule("elf-unicorn", "PwSpell@CURE", "Steps", 15, "Cure")
    CheckRule("elf-unicorn", "PwSpell@CURE", "StepInterval", 2, "Cure")
    CheckRule("elf-unicorn", "PwSpell@CURE", "AutoHealInterval", 32, "Cure")
    CheckRule("elf-unicorn", "PwSpell@CURE", "Range", 96 * 32, "Cure")
    CheckRule("elf-unicorn", "PwSpell@CURE", "TargetMask", 29, "Cure")
    CheckStr("elf-unicorn", "PwSpell@CURE", "AutoHeal", "True", "Cure")
    -- Record 8: Fake (mana 80, research 15, count 30, mask 29).
    CheckRule("elf-unicorn", "PwSpell@FAKE", "ManaCost", 80, "Fake")
    CheckRule("elf-unicorn", "PwSpell@FAKE", "TargetMask", 29, "Fake")
    CheckStr("elf-unicorn", "PwSpell@FAKE", "CastSequence", "cast", "Fake")
    CheckStr("elf-unicorn", "PwSpell@FAKE", "Illusion", "True", "Fake")
    -- Record 9: Meteo (60 meteors, 30 damage, delay 48, spread 160, radius 64, mask 31).
    CheckRule("elf-manaspread", "PwSpell@METEOR", "Damage", 30, "Meteo")
    CheckRule("elf-manaspread", "PwSpell@METEOR", "Steps", 60, "Meteo")
    CheckRule("elf-manaspread", "PwSpell@METEOR", "Delay", 14, "Meteo")
    CheckRule("elf-manaspread", "PwSpell@METEOR", "RandomDelay", 96, "Meteo")
    CheckRule("elf-manaspread", "PwSpell@METEOR", "Radius", 64 * 32, "Meteo")
    CheckRule("elf-manaspread", "PwSpell@METEOR", "Scatter", 80 * 32, "Meteo")
    Check(PwTest.MeteorGrid(RuleSpell("elf-manaspread", "METEOR", "RandomDelay"),
        RuleSpell("elf-manaspread", "METEOR", "Scatter")), "Meteor uses 48 whole ticks and offsets -80 through 79 px")
    Check(PwTest.MeteorStream(RuleSpell("elf-manaspread", "METEOR", "RandomDelay"),
        RuleSpell("elf-manaspread", "METEOR", "Scatter")), "Meteor draws delay then X then Y, stopping at the first invalid axis")
    CheckRule("elf-manaspread", "PwSpell@METEOR", "TargetMask", 31, "Meteo")
    CheckStr("elf-manaspread", "PwSpell@METEOR", "CastSequence", "cast", "Meteo")
    CheckStr("elf-manaspread", "PwSpell@METEOR", "KillsCaster", "True", "Meteo")
    -- Record 10: Resurrect (mana 80, 50% health and mana, .chr 0x360 collision hit test, mask 29).
    CheckRule("elf-angelelf", "PwSpell@RESURRECT", "ManaCost", 80, "Resurrect")
    CheckRule("elf-angelelf", "PwSpell@RESURRECT", "ResurrectHealth", 50, "Resurrect")
    CheckRule("elf-angelelf", "PwSpell@RESURRECT", "ResurrectMana", 50, "Resurrect")
    CheckRule("elf-angelelf", "PwSpell@RESURRECT", "TargetMask", 29, "Resurrect")
    CheckStr("elf-angelelf", "PwSpell@RESURRECT", "CastSequence", "cast", "Resurrect")
    -- Record 11: Stone curse (85 KP, level 1, 66 ticks, hit frame 4, mask 29).
    CheckRule("demon-kelpa", "PwSpell@STONE-CURSE", "Cost", 85, "Stone curse")
    CheckRule("demon-kelpa", "PwSpell@STONE-CURSE", "MinLevel", 1, "Stone curse")
    CheckRule("demon-kelpa", "PwSpell@STONE-CURSE", "PetrifyTicks", 132, "Stone curse")
    CheckRule("demon-kelpa", "PwSpell@STONE-CURSE", "Delay", 8, "Stone curse")
    CheckRule("demon-kelpa", "PwSpell@STONE-CURSE", "TargetMask", 29, "Stone curse")
    CheckStr("demon-kelpa", "PwSpell@STONE-CURSE", "CastSequence", "cast", "Stone curse")
    -- Record 12: Suicide (1 KP, 150 damage, 160 px, mask 7).
    CheckRule("demon-warlock", "PwSpell@SUICIDE", "Cost", 1, "Suicide")
    CheckRule("demon-warlock", "PwSpell@SUICIDE", "Damage", 150, "Suicide")
    CheckRule("demon-warlock", "PwSpell@SUICIDE", "Radius", 160 * 32, "Suicide")
    CheckRule("demon-warlock", "PwSpell@SUICIDE", "TargetMask", 7, "Suicide")
    CheckStr("demon-warlock", "PwSpell@SUICIDE", "KillsCaster", "True", "Suicide")
    CheckRule("demon-warlock", "PwSpell@SUICIDE", "Delay", 2, "Suicide hit frame 1")
    -- Record 13: Noxious gas (120 KP, 3 damage, 144 ticks, 112 px, mask 29).
    CheckRule("demon-warlock", "PwSpell@NOXIOUS-GAS", "Cost", 120, "Noxious gas")
    CheckRule("demon-warlock", "PwSpell@NOXIOUS-GAS", "Damage", 3, "Noxious gas")
    CheckRule("demon-warlock", "PwSpell@NOXIOUS-GAS", "Steps", 144, "Noxious gas")
    CheckRule("demon-warlock", "PwSpell@NOXIOUS-GAS", "EffectTicks", 288, "Noxious gas")
    CheckRule("demon-warlock", "PwSpell@NOXIOUS-GAS", "Radius", 112 * 32, "Noxious gas")
    CheckRule("demon-warlock", "PwSpell@NOXIOUS-GAS", "TargetMask", 29, "Noxious gas")
    CheckStr("demon-warlock", "PwSpell@NOXIOUS-GAS", "CastSequence", "cast", "Noxious gas")
    -- Record 14: Quake (150 KP, level 1, 12 damage, 25 frames 0-24, 144 px, mask 19).
    CheckRule("demon-warlock", "PwSpell@QUAKE", "Cost", 150, "Quake")
    CheckRule("demon-warlock", "PwSpell@QUAKE", "MinLevel", 1, "Quake")
    CheckRule("demon-warlock", "PwSpell@QUAKE", "Damage", 12, "Quake")
    CheckRule("demon-warlock", "PwSpell@QUAKE", "Steps", 25, "Quake")
    CheckRule("demon-warlock", "PwSpell@QUAKE", "Radius", 144 * 32, "Quake")
    CheckRule("demon-warlock", "PwSpell@QUAKE", "TargetMask", 19, "Quake")
    -- Record 15: Rise death (100 KP, 3 zombies).
    CheckRule("demon-devil", "PwSpell@RISE-DEATH", "Cost", 100, "Rise death")
    CheckRule("demon-devil", "PwSpell@RISE-DEATH", "SummonCount", 3, "Rise death")
    CheckRule("demon-devil", "PwSpell@RISE-DEATH", "TargetMask", 0, "Rise death")
    CheckStr("demon-devil", "PwSpell@RISE-DEATH", "CastSequence", "cast", "Rise death")

    -- Record 0: Fall out (Chief ability: 80 mana, research 1, mask 29, wear 1 HP per tick).
    CheckRule("primitive-chief", "PwFallOut", "Cost", 80, "Fall out")
    CheckStr("primitive-chief", "PwFallOut", "Upgrade", "primitive-upgrade-fall-out-for-chief-1", "Fall out")
    CheckStr("primitive-chief", "PwFallOut", "CastImage", "spell-fall-out", "Fall out")
    CheckStr("primitive-chief", "PwFallOut", "CastSequence", "cast", "Fall out")
    CheckRule("primitive-chief", "PwMana", "Max", 100, "Chief")
    CheckRule("primitive-powerman", "PwFallOutVictim", "Damage", 1, "Fall out victim")
    CheckRule("primitive-powerman", "PwFallOutVictim", "Interval", 2, "Fall out victim")
    CheckStr("primitive-powerman", "PwFallOutVictim", "Condition", "fallout", "Fall out victim")

    -- Kill points (Demon): 25% of the victim's full health; shield condition; status conditions.
    CheckRule("demon-skeleton", "PwKillPoints", "Share", 25, "Kill points")
    CheckStr("demon-skeleton", "PwShield", "Condition", "shielded", "Shield")
    for _, t in ipairs({ "PETRIFIED", "STUNNED", "BUBBLED", "ILLUSION" }) do
        CheckStr("primitive-powerman", "ExternalCondition@" .. t, "Condition",
            ({ PETRIFIED = "petrified", STUNNED = "stunned", BUBBLED = "bubbled", ILLUSION = "illusion" })[t],
            "Status")
    end
    CheckStr("primitive-powerman", "WithPwBubble", "Image", "weapon-bubble", "Bubble")
    CheckSeq("weapon-bubble", "impact", 36)
    CheckRule("primitive-buildman", "WithPwBubble", "Size", 0, "small bubble")
    CheckRule("primitive-soldier-fire-arrow", "WithPwBubble", "Size", 1, "medium bubble")
    CheckRule("wild-alien3", "WithPwBubble", "Size", 2, "large bubble")
    CheckStr("primitive-powerman", "WithIdleOverlay@FALLOUT", "Image", "spell-fall-out", "Fall out")
    CheckStr("elf-wizard", "WithIdleOverlay@MAGIC", "Image", "spell-berry-fly", "Berry fly")
    CheckStr("elf-wizard", "WithIdleOverlay@BUILDING", "Image", "spell-elf-build", "Elf build")
    CheckStr("elf-elftree", "PwConjured", "SparksImage", "spell-elf-build", "Elf build")
    CheckStr("primitive-powerman", "WithIdleOverlay@MORALE", "Image", "spell-morale", "Morale")
    CheckStr("primitive-chief", "PwLevels", "LevelUpImage", "spell-level-up", "Level up")
    for _, w in ipairs({ "VenomArrow", "PoisonSpit", "DilophosaurusSpit" }) do
        local duration = PwTest.Weapon(w, "Duration")
        Check(duration == 20, "Poison " .. w .. " stun duration 20 (" .. duration .. ")")
    end

    -- All 24 Jw2_11 records' sequences, from the record sequence tables (47n).
    CheckSeq("spell-fall-out", "cast", 11)
    CheckSeq("spell-fall-out", "effect", 19)
    CheckSeq("spell-fall-out", "effect-2", 19)
    CheckSeq("spell-fall-out", "effect-3", 19)
    CheckSeq("spell-thunder-bolt", "effect", 10)
    CheckSeq("spell-shield", "cast", 18)
    CheckSeq("spell-shield", "effect", 13)
    CheckSeq("spell-shield", "effect-2", 13)
    CheckSeq("spell-shield", "effect-3", 13)
    CheckSeq("spell-mass-temper", "cast", 18)
    CheckSeq("spell-mass-temper", "effect", 13)
    CheckSeq("spell-teleport", "cast", 14)
    CheckSeq("spell-teleport", "effect", 13)
    CheckSeq("spell-jump-portal", "cast", 17)
    CheckSeq("spell-jump-portal", "effect", 11)
    CheckSeq("spell-drop-stone", "cast", 24)
    CheckSeq("spell-drop-stone", "effect", 20)
    CheckSeq("spell-vanishing", "effect", 25)
    CheckSeq("spell-fake", "cast", 16)
    CheckSeq("spell-fake", "effect", 9)
    CheckSeq("spell-meteo", "cast", 30)
    CheckSeq("spell-meteo", "effect", 21)
    CheckSeq("spell-meteo", "effect-2", 21)
    CheckSeq("spell-meteo", "effect-3", 21)
    CheckSeq("spell-resurrect", "cast", 26)
    CheckSeq("spell-resurrect", "flight", -1)
    CheckSeq("spell-resurrect", "effect", 19)
    CheckSeq("spell-stone-curse", "cast", 16)
    CheckSeq("spell-stone-curse", "effect", 18)
    CheckSeq("spell-stone-curse", "effect-2", 18)
    CheckSeq("spell-stone-curse", "effect-3", 18)
    CheckSeq("spell-suicide", "effect", 15)
    CheckSeq("spell-noxious-gas", "cast", 13)
    CheckSeq("spell-noxious-gas", "effect", 21)
    CheckSeq("spell-quake", "effect", 31)
    CheckSeq("spell-rise-death", "cast", 30)
    CheckSeq("spell-rise-death", "effect", 28)
    CheckSeq("spell-berry-fly", "cast", 5)
    CheckSeq("spell-berry-fly", "flight", 16)
    CheckSeq("spell-elf-build", "cast", 5)
    CheckSeq("spell-elf-build", "effect", 9)
    CheckSeq("spell-cure", "cast", 6)
    CheckSeq("spell-cure", "effect", 15)
    CheckSeq("spell-cure", "effect-2", 15)
    CheckSeq("spell-cure", "effect-3", 15)
    CheckSeq("spell-egg-mine", "flight", 2)
    CheckSeq("spell-egg-mine", "effect", 12)
    CheckSeq("spell-mana-fill", "effect", 20)
    CheckSeq("spell-morale", "effect", 15)
    CheckSeq("spell-bline", "effect", -1)
    CheckSeq("spell-level-up", "cast", 47)
    CheckSeq("spell-level-up", "effect", 47)
end

local function ThunderBoltTest()
    local caster = Actor.Create("elf-redelf", true, { Owner = me, Location = At(6, 6) })
    local target = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(8, 6) })
    local ally = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(6, 9) })
    local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = At(11, 6) })
    Hold(caster); Hold(target); Hold(ally)
    Later(2, function()
        PwTest.GiveLevels(caster, 1)
        PwTest.SetMana(caster, 20)
        PwTest.CastOn(caster, "thunder-bolt", target)
        Later(8, function()
            Check(target.Health == target.MaxHealth and PwTest.Mana(caster) == 20,
                "Thunder bolt is rejected with 20 mana")
            PwTest.SetMana(caster, 100)
            PwTest.CastOn(caster, "thunder-bolt", ally)
            Later(8, function()
                Check(ally.Health == ally.MaxHealth and PwTest.Mana(caster) == 100,
                    "Thunder bolt rejects an ally")
                local before = target.Health
                PwTest.CastOn(caster, "thunder-bolt", target)
                WaitFor("Thunder bolt strikes the target", 60, function()
                    return target.Health == before - 80
                end, function(ok)
                    if not ok then return end
                    Check(PwTest.Mana(caster) <= 60 + ManaRegenSlack, "Thunder bolt costs 40 mana")
                    local houseBefore = house.Health
                    PwTest.SetMana(caster, 100)
                    PwTest.CastOn(caster, "thunder-bolt", house)
                    WaitFor("Thunder bolt targets a building (mask 31)", 80, function()
                        return house.Health == houseBefore - 80
                    end)
                end)
            end)
        end)
    end)
end

local function ShieldTest()
    local white = Actor.Create("elf-whiteelf", true, { Owner = me, Location = At(22, 6) })
    local friend = Actor.Create("elf-blueelf", true, { Owner = me, Location = At(24, 6) })
    local foe = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(24, 8) })
    Hold(white); Hold(friend); Hold(foe)
    Later(2, function()
        PwTest.GiveLevels(white, 1)
        PwTest.CastOn(white, "shield", foe)
        Later(8, function()
            Check(PwTest.Shield(foe) == 0 and not PwTest.HasCondition(foe, "shielded"),
                "Shield rejects an enemy unit")
            PwTest.CastOn(white, "shield", friend)
            WaitFor("Shield grants a 480 shield", 80, function()
                return PwTest.Shield(friend) == 480
            end, function(ok)
                if not ok then return end
                Check(PwTest.HasCondition(friend, "shielded"), "Shield sets the shielded condition")
                PwTest.Damage(friend, 500, foe)
                Check(PwTest.Shield(friend) == 0 and not PwTest.HasCondition(friend, "shielded"),
                    "the hit that empties the shield is absorbed")
                Check(friend.Health == friend.MaxHealth, "the shielded unit takes no damage")
                PwTest.SetMana(white, 100)
                PwTest.CastOn(white, "shield", friend)
                WaitFor("Shield again restores a spent shield", 80, function()
                    return PwTest.Shield(friend) == 480
                end)
            end)
        end)
    end)
end

local function MassTemperTest()
    local white = Actor.Create("elf-whiteelf", true, { Owner = me, Location = At(34, 6) })
    local a = Actor.Create("elf-redelf", true, { Owner = me, Location = At(36, 8) })
    local b = Actor.Create("elf-ranger", true, { Owner = me, Location = At(37, 8) })
    local foe = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(36, 9) })
    local far = Actor.Create("elf-blueelf", true, { Owner = me, Location = At(40, 8) })
    Hold(white); Hold(a); Hold(b); Hold(foe); Hold(far)
    Later(2, function()
        PwTest.GiveLevels(white, 3)
        PwTest.CastAt(white, "mass-temper", At(36, 8))
        WaitFor("Mass temper shields allies within 56 px", 100, function()
            return PwTest.Shield(a) == 160 and PwTest.Shield(b) == 160
        end, function(ok)
            if not ok then return end
            Check(PwTest.Shield(foe) == 0, "Mass temper skips enemies")
            Check(PwTest.Shield(far) == 0, "Mass temper skips allies beyond 56 px")
            Check(PwTest.HasCondition(a, "shielded") and PwTest.HasCondition(b, "shielded"),
                "Mass temper sets shielded")
            local start = DateTime.GameTime
            PwTest.Damage(a, 500, foe)
            Check(a.Health == a.MaxHealth and PwTest.Shield(a) == 0,
                "Mass temper shield absorbs the hit that empties it")
            WaitFor("Mass temper shield expires after 300 original ticks", 800, function()
                return PwTest.Shield(b) == 0
            end, function(expired)
                if expired then
                    local elapsed = DateTime.GameTime - start
                    Check(elapsed == 600, "Mass temper lasts 300 original ticks = 600 world ticks (" .. elapsed .. ")")
                end
            end)
        end)
    end)
end

local function TeleportJumpTest()
    local ranger = Actor.Create("elf-ranger", true, { Owner = me, Location = At(46, 6) })
    local ranger2 = Actor.Create("elf-ranger", true, { Owner = me, Location = At(46, 10) })
    local foe = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(49, 10) })
    Hold(ranger); Hold(ranger2); Hold(foe)
    Later(2, function()
        local mana = PwTest.Mana(ranger)
        PwTest.CastAt(ranger, "teleport", At(52, 6))
        WaitFor("Teleport moves the Ranger across the map", 60, function()
            return (ranger.Location - At(52, 6)).Length <= 2
        end, function(ok)
            if ok then
                Check(PwTest.Mana(ranger) <= mana - 65 + ManaRegenSlack, "Teleport costs 65 mana")
            end
        end)
        PwTest.GiveLevels(ranger2, 3)
        PwTest.CastAt(ranger2, "jump-portal", At(49, 10))
        WaitFor("Jump portal throws the enemy away", 120, function()
            return (foe.Location - At(49, 10)).Length > 6
        end, function(ok)
            if ok then Check(true, "Jump portal throws an enemy within 48 px") end
        end)
    end)
end

local function DropStoneQuakeTest()
    local blue = Actor.Create("elf-blueelf", true, { Owner = me, Location = At(6, 18) })
    local giant = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(9, 18) })
    local friend = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(8, 18) })
    local air = Actor.Create("demon-deatheye", true, { Owner = enemy, Location = At(10, 18) })
    Hold(blue); Hold(giant); Hold(friend)
    Later(2, function()
        WaitFor("the Drop stone air target takes off", 100, function() return IsAirborne(air) end, function(ok)
            if not ok then return end
            PwTest.GiveLevels(blue, 1)
            PwTest.CastAt(blue, "drop-stone", At(9, 18))
            WaitFor("Drop stone deals 200 to the ground target", 100, function()
                return giant.Health == 150
            end, function(hit)
                if not hit then return end
                Check(friend.Health == friend.MaxHealth, "Drop stone spares allies")
                Check(air.Health == air.MaxHealth, "Drop stone skips air units (mask 23)")
            end)
        end)
    end)

    local warlock = Actor.Create("demon-warlock", true, { Owner = me, Location = At(14, 22) })
    -- Uncast control at the health left by Quake's 150 KP cost: both share PwRegenerates ticks.
    local control = Actor.Create("demon-warlock", true, { Owner = me, Location = At(30, 22) })
    local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = At(20, 24) })
    local ground = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(18, 22) })
    local hover = Actor.Create("demon-warlock", true, { Owner = enemy, Location = At(18, 23) })
    local qair = Actor.Create("demon-deatheye", true, { Owner = enemy, Location = At(17, 22) })
    Hold(warlock); Hold(control); Hold(ground); Hold(hover)
    Later(2, function()
        WaitFor("the Quake air target takes off", 100, function() return IsAirborne(qair) end, function(ok)
            if not ok then return end
            PwTest.GiveLevels(warlock, 1)
            local houseHealth = house.Health
            control.Health = 50
            PwTest.CastAt(warlock, "quake", At(18, 22))
            WaitFor("Quake shakes the ground and building", 150, function()
                return house.Health == houseHealth - 300 and ground.IsDead
            end, function(hit)
                if not hit then return end
                local killPoints = 160 * 25 / 100
                Check(warlock.Health - control.Health == killPoints and control.Health >= 50,
                    "Quake costs 150 KP and the killed Powerman gives 25% of 160 back (" .. warlock.Health ..
                    " vs control " .. control.Health .. ")")
                Check(hover.Health == hover.MaxHealth, "Quake skips hovering units (mask 19)")
                Check(qair.Health == qair.MaxHealth, "Quake skips air units (mask 19)")
            end)
        end)
    end)
end

local function FallOutTest()
    PwTest.CompleteUpgrade(me, "primitive-upgrade-fall-out-for-chief-1")
    local chief = Actor.Create("primitive-chief", true, { Owner = me, Location = At(68, 70) })
    local victim = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(72, 70) })
    local ally = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(70, 70) })
    local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = At(68, 73) })
    Hold(chief); Hold(victim); Hold(ally)
    Later(2, function()
        PwTest.SetMana(chief, 100)
        PwTest.OrderOn(chief, "PwFallOut", ally)
        PwTest.OrderOn(chief, "PwFallOut", house)
        Later(8, function()
            Check(not PwTest.HasCondition(ally, "fallout") and PwTest.Mana(chief) == 100,
                "Fall out rejects an ally and a building")
            PwTest.OrderOn(chief, "PwFallOut", victim)
            WaitFor("Fall out marks its victim", 60, function()
                return PwTest.HasCondition(victim, "fallout")
            end, function(ok)
                if not ok then return end
                Check(PwTest.Mana(chief) <= 100 - 80 + ManaRegenSlack, "Fall out costs 80 mana")
                WaitFor("Fall out wears the target down", 30, function()
                    return victim.Health < victim.MaxHealth
                end)
                WaitFor("Fall out wears the target to 1 HP", 200, function()
                    return victim.Health == 1
                end, function(done)
                    if done then
                        Check(not victim.IsDead, "Fall out leaves the target at 1 HP")
                        Check(not PwTest.HasCondition(victim, "fallout"),
                            "Fall out's condition ends at 1 HP")
                    end
                end)
            end)
        end)
    end)
end

local function StoneCurseTest()
    local kelpa = Actor.Create("demon-kelpa", true, { Owner = me, Location = At(10, 52) })
    local target = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(13, 52) })
    Hold(kelpa); Hold(target)
    Later(2, function()
        PwTest.GiveLevels(kelpa, 1)
        local full = kelpa.Health
        local castTick = DateTime.GameTime
        PwTest.CastOn(kelpa, "stone-curse", target)
        Check(not PwTest.HasCondition(target, "petrified"), "Stone curse waits for its hit frame")
        WaitFor("Stone curse petrifies the target", 60, function()
            return PwTest.HasCondition(target, "petrified")
        end, function(ok)
            if not ok then return end
            local start = DateTime.GameTime
            local delay = start - castTick
            Check(delay >= 8 and delay <= 12, "Stone curse hits after its frame 4 delay (" .. delay .. ")")
            Check(PwTest.Tinted(target, "petrified"), "Stone curse shows its tint")
            Check(kelpa.Health == full - 85, "Stone curse costs 85 KP (" .. kelpa.Health .. ")")
            Check(not target.IsMobile, "the petrified target cannot move")
            local loc = target.Location
            PwTest.MoveOrder(target, At(13, 60))
            WaitFor("Stone curse expires", 200, function()
                return not PwTest.HasCondition(target, "petrified")
            end, function(expired)
                if not expired then return end
                local elapsed = DateTime.GameTime - start
                Check(elapsed == 132, "Stone curse lasts 66 original ticks = 132 world ticks (" .. elapsed .. ")")
                Check(target.Location == loc, "the petrified target stayed put")
                WaitFor("the target moves after the curse", 200, function()
                    return target.Location ~= loc
                end)
            end)
        end)
    end)

    local kelpa2 = Actor.Create("demon-kelpa", true, { Owner = me, Location = At(18, 52) })
    local target2 = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(21, 52) })
    Hold(kelpa2); Hold(target2)
    Later(2, function()
        PwTest.GiveLevels(kelpa2, 1)
        kelpa2.Health = 85
        PwTest.CastOn(kelpa2, "stone-curse", target2)
        Later(20, function()
            Check(kelpa2.Health == 85 and not PwTest.HasCondition(target2, "petrified"),
                "Stone curse needs more KP than its 85 cost")
        end)
    end)
end

local function NoxiousGasTest()
    local caster = Actor.Create("demon-warlock", true, { Owner = me, Location = At(26, 52) })
    -- Uncast control at the health left by Noxious gas's 120 KP cost: both share PwRegenerates ticks.
    local control = Actor.Create("demon-warlock", true, { Owner = me, Location = At(26, 58) })
    local chief = Actor.Create("primitive-chief", true, { Owner = enemy, Location = At(31, 52) })
    local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = At(33, 52) })
    Hold(caster); Hold(control); Hold(chief)
    Later(2, function()
        control.Health = 80
        PwTest.CastAt(caster, "noxious-gas", At(31, 52))
        WaitFor("Noxious gas starts hurting the living target", 80, function()
            return chief.Health < 700
        end, function(ok)
            if not ok then return end
            Check(caster.Health == control.Health and control.Health >= 80,
                "Noxious gas costs 120 KP (" .. caster.Health .. " vs control " .. control.Health .. ")")
            local firstHit = DateTime.GameTime
            WaitFor("Noxious gas lasts 144 original ticks", 300, function()
                return DateTime.GameTime >= firstHit + PwTime.Ticks(150)
            end, function()
                Check(chief.Health == 700 - 432,
                    "Noxious gas deals 3 x 144 = 432 to a living unit (" .. chief.Health .. ")")
                Check(house.Health == house.MaxHealth, "Noxious gas skips buildings")
            end)
        end)
    end)
end

local function SuicideTest()
    local caster = Actor.Create("demon-warlock", true, { Owner = me, Location = At(40, 52) })
    -- Uncast control at the health left by the rejected 1 KP cost: both share PwRegenerates ticks.
    local control = Actor.Create("demon-warlock", true, { Owner = me, Location = At(36, 58) })
    local foe = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(42, 52) })
    local hover = Actor.Create("demon-warlock", true, { Owner = enemy, Location = At(43, 52) })
    local ally = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(41, 53) })
    Hold(caster); Hold(control); Hold(foe); Hold(hover); Hold(ally)
    Later(2, function()
        caster.Health = 1
        control.Health = 1
        PwTest.CastSelf(caster, "suicide")
        Later(8, function()
            Check(not caster.IsDead and caster.Health == control.Health and control.Health >= 1,
                "Suicide needs more KP than its 1 cost (" .. caster.Health .. " vs control " .. control.Health .. ")")
            caster.Health = 2
            PwTest.CastSelf(caster, "suicide")
            WaitFor("Suicide kills the caster", 60, function() return caster.IsDead end, function(ok)
                if not ok then return end
                Check(foe.Health == 10, "Suicide deals 150 within 160 px (" .. foe.Health .. ")")
                Check(hover.Health == 50, "Suicide hits a hovering enemy (" .. hover.Health .. ")")
                Check(ally.Health == ally.MaxHealth, "Suicide spares allies")
            end)
        end)
    end)
end

local function RiseDeathTest()
    local devil = Actor.Create("demon-devil", true, { Owner = me, Location = At(52, 52) })
    local skeleton = Actor.Create("demon-skeleton", true, { Owner = me, Location = At(56, 56) })
    Hold(devil); Hold(skeleton)
    local depleted = Actor.Create("demon-devil", true, { Owner = me, Location = At(48, 52) })
    Hold(depleted)
    depleted.Health = PwTest.Rule("demon-devil", "PwSpell@RISE-DEATH", "Cost")
    PwTest.CastSelf(depleted, "rise-death")
    Later(2, function()
        PwTest.CastAt(devil, "rise-death", At(57, 52))
        WaitFor("Rise death raises 3 zombies", 100, function()
            return #me.GetActorsByTypes({ "demon-risezombie1", "demon-risezombie2" }) == 3
        end, function(ok)
            if not ok then return end
            Check(not depleted.IsDead and depleted.Health == 100, "Rise death requires more KP than its cost")
            Check(devil.Health == 800, "Rise death costs 100 KP (" .. devil.Health .. ")")
            local zombie = me.GetActorsByTypes({ "demon-risezombie1", "demon-risezombie2" })[1]
            Check(zombie.Location.X >= 56, "Rise death raises zombies near the ordered point")
            skeleton.Health = 30
            PwTest.Damage(zombie, 999, skeleton)
            Check(zombie.IsDead, "the raised zombie dies")
            Check(skeleton.Health == 30, "killing a raised zombie gives no KP (" .. skeleton.Health .. ")")
        end)
    end)
end

local function KillPointsTest()
    -- Allied living victim: friendly kills feed KP too (.chr 0x1f4 bit 0x10).
    local s1 = Actor.Create("demon-skeleton", true, { Owner = me, Location = At(10, 32) })
    local v1 = Actor.Create("primitive-buildman", true, { Owner = me, Location = At(12, 32) })
    Hold(s1); Hold(v1)
    Later(2, function()
        s1.Health = 30; v1.Health = 1
        PwTest.Damage(v1, 999, s1)
        Check(v1.IsDead, "a Skeleton kills an allied living BuildMan")
        Check(s1.Health == 55, "an allied kill gives 25% of 100 HP (" .. s1.Health .. ")")
    end)

    -- Cap at max KP; repeated kills do not exceed it.
    local s2 = Actor.Create("demon-skeleton", true, { Owner = me, Location = At(10, 36) })
    local v2 = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(12, 36) })
    local v2b = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(13, 36) })
    Hold(s2); Hold(v2); Hold(v2b)
    Later(2, function()
        s2.Health = 80; v2.Health = 1
        PwTest.OrderOn(s2, "Attack", v2)
        WaitFor("a capped Demon kills a BuildMan", 300, function() return v2.IsDead end, function(ok)
            if not ok then return end
            Check(s2.Health == 90, "kill KP caps at the Demon's max (" .. s2.Health .. ")")
            v2b.Health = 1
            PwTest.OrderOn(s2, "Attack", v2b)
            WaitFor("the capped Demon kills a second BuildMan", 300, function() return v2b.IsDead end, function(ok2)
                if ok2 then Check(s2.Health == 90, "repeated kills do not exceed max KP (" .. s2.Health .. ")") end
            end)
        end)
    end)

    -- Non-living victims (EggThrower, Kalma) give no KP (.chr 0x1f4 bit 0x10 clear).
    local s3 = Actor.Create("demon-skeleton", true, { Owner = me, Location = At(10, 40) })
    local v3 = Actor.Create("tyrano-eggthrower", true, { Owner = enemy, Location = At(12, 40) })
    Hold(s3); Hold(v3)
    Later(2, function()
        s3.Health = 30; v3.Health = 1
        PwTest.OrderOn(s3, "Attack", v3)
        WaitFor("a Skeleton kills a non-living EggThrower", 300, function() return v3.IsDead end, function(ok)
            if ok then Check(s3.Health == 30, "non-living EggThrower gives no KP (" .. s3.Health .. ")") end
        end)
    end)

    local s4 = Actor.Create("demon-skeleton", true, { Owner = me, Location = At(10, 44) })
    local v4 = Actor.Create("primitive-kalma", true, { Owner = enemy, Location = At(12, 44) })
    Hold(s4)
    Later(2, function()
        s4.Health = 30; v4.Health = 1
        PwTest.OrderOn(s4, "Attack", v4)
        WaitFor("a Skeleton kills a non-living Kalma", 300, function() return v4.IsDead end, function(ok)
            if ok then Check(s4.Health == 30, "non-living Kalma gives no KP (" .. s4.Health .. ")") end
        end)
    end)

    -- Imp and DeathEye have .chr 0x1f8 bit 0x20 clear: their kills feed no KP.
    local imp = Actor.Create("demon-imp", true, { Owner = me, Location = At(22, 32) })
    local v5 = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(24, 32) })
    Hold(imp); Hold(v5)
    Later(2, function()
        imp.Health = 30; v5.Health = 1
        PwTest.OrderOn(imp, "Attack", v5)
        WaitFor("an Imp kills a BuildMan", 300, function() return v5.IsDead end, function(ok)
            if ok then Check(imp.Health == 30, "the Imp gains no KP from its kill (" .. imp.Health .. ")") end
        end)
    end)

    local de = Actor.Create("demon-deatheye", true, { Owner = me, Location = At(22, 40) })
    local v7 = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(24, 40) })
    Later(2, function()
        de.Health = 50; v7.Health = 1
        PwTest.Damage(v7, 999, de)
        Check(v7.IsDead and de.Health == 50, "the DeathEye gains no KP from its kill (" .. de.Health .. ")")
    end)

    -- Fraction floors: Giant full health 350 -> 25% = 87.
    local mud = Actor.Create("demon-mudman", true, { Owner = me, Location = At(22, 36) })
    local v6 = Actor.Create("primitive-giant", true, { Owner = enemy, Location = At(24, 36) })
    Hold(mud); Hold(v6)
    Later(2, function()
        mud.Health = 50; v6.Health = 1
        PwTest.OrderOn(mud, "Attack", v6)
        WaitFor("a MudMan kills a Giant", 300, function() return v6.IsDead end, function(ok)
            if ok then Check(mud.Health == 137, "25% of 350 full health floors to 87 (" .. mud.Health .. ")") end
        end)
    end)

    -- Damage reduces KP (health) directly.
    local dmg = Actor.Create("demon-mudman", true, { Owner = me, Location = At(30, 32) })
    local attacker = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(32, 32) })
    Hold(dmg); Hold(attacker)
    Later(2, function()
        dmg.Health = 50
        PwTest.Damage(dmg, 30, attacker)
        Check(dmg.Health == 20, "damage reduces KP (" .. dmg.Health .. ")")
    end)
end

local function ManaRegenTest()
    local caster = Actor.Create("elf-redelf", true, { Owner = me, Location = At(18, 18) })
    Hold(caster)
    PwTest.SetMana(caster, 0)
    local spread = Actor.Create("elf-manaspread", true, { Owner = me, Location = At(29, 18) })
    local recipient = Actor.Create("elf-redelf", true, { Owner = me, Location = At(28, 18) })
    Hold(recipient)
    PwTest.SetMana(spread, 1)
    PwTest.SetMana(recipient, 0)
    Later(9, function()
        Check(PwTest.Mana(spread) == 0 and PwTest.Mana(recipient) == 1, "Mana fill transfers one point")
    end)
    Later(13, function()
        -- Drain the global regeneration pulse before the second aura pulse.
        PwTest.SetMana(spread, 0)
        Later(4, function()
            Check(PwTest.Mana(spread) == 0 and PwTest.Mana(recipient) == 2, "empty ManaSpread gives nothing")
        end)
    end)
    local period = PwTime.Ticks(16)
    local first = DateTime.GameTime + period - DateTime.GameTime % period
    local function Observe(amount)
        WaitFor("passive mana reaches " .. amount, 20, function()
            return PwTest.Mana(caster) >= amount
        end, function(ok)
            if not ok then return end
            local expected = first + (amount - 1) * period + 1
            Check(PwTest.Mana(caster) == amount and DateTime.GameTime == expected,
                "mana +1 on global boundary (" .. DateTime.GameTime .. " == " .. expected .. ")")
            if amount == 1 then Observe(2) end
        end)
    end
    Observe(1)
end

local function FakeTest()
    PwTest.CompleteUpgrade(me, "elf-upgrade-fake-unicorn-1")
    local unicorn = Actor.Create("elf-unicorn", true, { Owner = me, Location = At(40, 16) })
    local model = Actor.Create("primitive-knight", true, { Owner = enemy, Location = At(42, 16) })
    local dummy = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(44, 16) })
    Hold(unicorn); Hold(model); Hold(dummy)
    Later(2, function()
        local mana = PwTest.Mana(unicorn)
        PwTest.CastOn(unicorn, "fake", model)
        WaitFor("Fake creates a copy of the target", 80, function()
            return #me.GetActorsByType("primitive-knight") > 0
        end, function(ok)
            if not ok then return end
            local copy = me.GetActorsByType("primitive-knight")[1]
            local seen = DateTime.GameTime
            copy.Stance = "HoldFire"
            Check(PwTest.Mana(unicorn) <= mana - 80 + ManaRegenSlack, "Fake costs 80 mana")
            Check(copy.Owner == me and PwTest.HasCondition(copy, "illusion"),
                "the copy belongs to the caster and carries illusion")
            Check(copy.Health == copy.MaxHealth, "the copy starts whole")
            PwTest.OrderOn(copy, "Attack", dummy)
            Later(120, function()
                Check(dummy.Health == dummy.MaxHealth, "an illusion cannot hurt (" .. dummy.Health .. ")")
            end)
            WaitFor("the illusion vanishes", 1300, function() return copy.IsDead end, function(dead)
                if dead then
                    local elapsed = DateTime.GameTime - seen
                    -- Lua sees frame-end creation and expiry on the following tick.
                    local period = PwTime.Ticks(32)
                    local expected = 30 * period - (seen - 1) % period
                    Check(elapsed == expected, "Fake expires on boundary 30 (" .. elapsed .. " == " .. expected .. ")")
                end
            end)
        end)
    end)
end

local function ResurrectTest()
    local angel = Actor.Create("elf-angelelf", true, { Owner = me, Location = At(60, 18) })
    local fallen = Actor.Create("elf-redelf", true, { Owner = enemy, Location = At(63, 18) })
    Hold(angel); Hold(fallen)
    Later(2, function()
        fallen.Kill()
        Later(10, function()
            PwTest.SetMana(angel, 100)
            local before = PwTest.Mana(angel)
            PwTest.CastAt(angel, "resurrect", At(63, 18))
            WaitFor("Resurrect raises the fallen RedElf", 120, function()
                return #Utils.Where(me.GetActorsByType("elf-redelf"),
                    function(a) return a.Location == At(63, 18) end) == 1
            end, function(ok)
                if not ok then return end
                local risen = Utils.Where(me.GetActorsByType("elf-redelf"),
                    function(a) return a.Location == At(63, 18) end)[1]
                Check(risen.Health == risen.MaxHealth / 2 and PwTest.Mana(risen) == PwTest.MaxMana(risen) / 2,
                    "Resurrect raises at 50% health and mana (" .. risen.Health .. "/" .. risen.MaxHealth .. ", " ..
                    PwTest.Mana(risen) .. "/" .. PwTest.MaxMana(risen) .. ")")
                Check(PwTest.Mana(angel) <= before - 80 + ManaRegenSlack, "Resurrect costs 80 mana")
            end)
        end)
    end)
end

local function ResurrectCollisionTest()
    -- Resurrect hit-tests the dead unit's .chr 0x360 collision rectangle (RedElf -12,-33,28,49; Pw.exe 0x475104),
    -- not the removed 20 px (0c640) search radius.
    local hitCaster = Actor.Create("elf-angelelf", true, { Owner = me, Location = At(60, 28) })
    local hitCell = At(64, 28)
    local hitTarget = Actor.Create("elf-redelf", true, { Owner = enemy, Location = hitCell })
    local missCaster = Actor.Create("elf-angelelf", true, { Owner = me, Location = At(68, 28) })
    local missCell = At(72, 28)
    local missTarget = Actor.Create("elf-redelf", true, { Owner = enemy, Location = missCell })
    Hold(hitCaster); Hold(hitTarget); Hold(missCaster); Hold(missTarget)

    local function RaisedAt(cell)
        return Utils.Where(me.GetActorsByType("elf-redelf"),
            function(a) return not a.IsDead and a.IsInWorld and a.Location == cell end)[1]
    end

    Later(2, function()
        hitTarget.Kill()
        missTarget.Kill()
        WaitFor("both RedElf bodies are open", 10, function()
            return PwTest.Bodies(me, hitCell) == 1 and PwTest.Bodies(me, missCell) == 1
        end, function(ok)
            if not ok then return end
            PwTest.SetMana(hitCaster, 100)
            local hitBefore = PwTest.Mana(hitCaster)
            -- dy = -25 original pixels: inside the rectangle's top -33, beyond the old 20 px circle.
            PwTest.CastAtPixel(hitCaster, "resurrect", hitCell, 0, -25)
            WaitFor("Resurrect hits inside the .chr collision rectangle beyond 20 px", 120, function()
                return RaisedAt(hitCell) ~= nil
            end, function(hit)
                if not hit then return end
                local risen = RaisedAt(hitCell)
                Check(risen ~= nil and risen.Owner == me, "the body inside .chr 0x360 rises as the caster's")
                Check(PwTest.Mana(hitCaster) <= hitBefore - 80 + ManaRegenSlack,
                    "a rectangle hit costs 80 mana (" .. PwTest.Mana(hitCaster) .. " left)")
            end)

            PwTest.SetMana(missCaster, 100)
            local missBefore = PwTest.Mana(missCaster)
            -- dx = +17 original pixels: outside the rectangle's right +16, inside the old 20 px circle.
            PwTest.CastAtPixel(missCaster, "resurrect", missCell, 17, 0)
            Later(30, function()
                Check(RaisedAt(missCell) == nil,
                    "a click outside .chr 0x360 inside the old 20 px radius does not raise it")
                Check(PwTest.Bodies(me, missCell) == 1, "the missed body stays open")
                Check(PwTest.Mana(missCaster) >= missBefore,
                    "a rectangle miss costs no mana (" .. PwTest.Mana(missCaster) .. ")")
            end)
        end)
    end)
end

local function MeteorTest()
    PwTest.CompleteUpgrade(me, "elf-upgrade-meteor-manaspread-1")
    local spread = Actor.Create("elf-manaspread", true, { Owner = me, Location = At(54, 16) })
    local target = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(58, 16) })
    local house = Actor.Create("primitive-house", true, { Owner = enemy, Location = At(59, 18) })
    Hold(spread); Hold(target)
    Later(2, function()
        PwTest.CastAt(spread, "meteor", At(58, 16))
        WaitFor("Meteor kills the ManaSpread", 200, function() return spread.IsDead end, function(ok)
            if not ok then return end
            WaitFor("Meteors hurt the target", 400, function()
                return target.IsDead or target.Health < target.MaxHealth or house.Health < house.MaxHealth
            end)
        end)
    end)
end

local function KPRejectionTest()
    local q = Actor.Create("demon-warlock", true, { Owner = me, Location = At(70, 58) })
    -- Uncast controls share PwRegenerates ticks, so only an accepted cast would change the health difference.
    local qControl = Actor.Create("demon-warlock", true, { Owner = me, Location = At(60, 58) })
    local h = Actor.Create("primitive-house", true, { Owner = enemy, Location = At(73, 60) })
    Hold(q); Hold(qControl)
    Later(2, function()
        PwTest.GiveLevels(q, 1)
        q.Health = 150
        qControl.Health = 150
        PwTest.CastAt(q, "quake", At(73, 60))
        Later(20, function()
            Check(q.Health == qControl.Health and h.Health == h.MaxHealth,
                "Quake needs more KP than its 150 cost (" .. q.Health .. " vs control " .. qControl.Health .. ")")
        end)
    end)

    local n = Actor.Create("demon-warlock", true, { Owner = me, Location = At(70, 64) })
    local nControl = Actor.Create("demon-warlock", true, { Owner = me, Location = At(60, 64) })
    local v = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(73, 64) })
    Hold(n); Hold(nControl); Hold(v)
    Later(2, function()
        n.Health = 120
        nControl.Health = 120
        PwTest.CastAt(n, "noxious-gas", At(73, 64))
        Later(20, function()
            Check(n.Health == nControl.Health and v.Health == v.MaxHealth,
                "Noxious gas needs more KP than its 120 cost (" .. n.Health .. " vs control " .. nControl.Health .. ")")
        end)
    end)

    local r = Actor.Create("demon-devil", true, { Owner = me, Location = At(78, 74) })
    Hold(r)
    Later(2, function()
        local before = #me.GetActorsByTypes({ "demon-risezombie1", "demon-risezombie2" })
        r.Health = 100
        PwTest.CastSelf(r, "rise-death")
        Later(20, function()
            local after = #me.GetActorsByTypes({ "demon-risezombie1", "demon-risezombie2" })
            Check(r.Health == 100 and after == before, "Rise death needs more KP than its 100 cost")
        end)
    end)
end

local function PauseAndPoisonTest()
    local u1 = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(34, 32) })
    local u2 = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(40, 32) })
    local foe2 = Actor.Create("primitive-buildman", true, { Owner = enemy, Location = At(41, 32) })
    local u3 = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(46, 32) })
    local u4 = Actor.Create("primitive-powerman", true, { Owner = me, Location = At(52, 32) })
    local air = Actor.Create("demon-deatheye", true, { Owner = me, Location = At(58, 32) })
    for _, a in ipairs({ u1, u2, u3, u4, foe2 }) do Hold(a) end
    Later(2, function()
        PwTest.ApplyCondition(u1, "petrified", 60)
        Check(PwTest.HasCondition(u1, "petrified") and PwTest.Tinted(u1, "petrified"),
            "petrified condition and grey tint")
        Check(not u1.IsMobile, "petrified pauses movement")
        local loc = u1.Location
        PwTest.MoveOrder(u1, At(34, 38))

        PwTest.ApplyCondition(u2, "stunned", 60)
        Check(PwTest.HasCondition(u2, "stunned") and PwTest.Tinted(u2, "stunned"),
            "stunned condition and green tint")
        Check(not u2.IsMobile, "stunned pauses movement")
        PwTest.OrderOn(u2, "Attack", foe2)

        PwTest.ApplyCondition(u3, "bubbled", 60)
        Check(PwTest.HasCondition(u3, "bubbled") and not u3.IsMobile, "bubbled pauses movement")
        Check(PwTest.BubbleFrame(u3) == 12, "Powerman starts in the second bubble group")
        Later(8, function() Check(PwTest.BubbleFrame(u3) == 20, "last looping bubble frame") end)
        Later(9, function() Check(PwTest.BubbleFrame(u3) == 12, "bubble loops after nine frames") end)
        Later(37, function() Check(PwTest.BubbleFrame(u3) == 22, "bubble plays past loop on release") end)
        Later(39, function() Check(PwTest.BubbleFrame(u3) == -1, "bubble disappears after frame twelve") end)

        -- ExternalCondition expires on the first tick after its duration, here exactly on the wrap.
        PwTest.ApplyCondition(u4, "bubbled", PwTime.Ticks(9) - 1)
        Later(10, function()
            Check(not PwTest.HasCondition(u4, "bubbled") and PwTest.BubbleFrame(u4) == 22,
                "releasing on the ninth frame continues into the tail instead of wrapping")
        end)

        PwTest.ApplyCondition(u4, "illusion", 60)
        Check(PwTest.HasCondition(u4, "illusion"), "illusion condition is granted")

        PwTest.ApplyCondition(air, "petrified", 60)
        Check(PwTest.FlightPaused(air), "petrified pauses aircraft")

        Later(10, function()
            Check(u1.Location == loc, "the petrified unit does not move")
            Check(foe2.Health == foe2.MaxHealth, "a stunned attacker does not hit")
        end)
        WaitFor("petrified expires", 120, function() return not PwTest.HasCondition(u1, "petrified") end, function(ok)
            if ok then Check(u1.IsMobile, "movement resumes after petrified") end
        end)
        WaitFor("stunned expires", 120, function() return not PwTest.HasCondition(u2, "stunned") end, function(ok)
            if ok then
                Check(u2.IsMobile, "movement resumes after stunned")
                WaitFor("the attacker hits after the stun", 120, function()
                    return foe2.Health < foe2.MaxHealth
                end)
            end
        end)
        WaitFor("bubbled expires", 120, function() return not PwTest.HasCondition(u3, "bubbled") end, function(ok)
            if ok then Check(u3.IsMobile, "movement resumes after bubbled") end
        end)
        WaitFor("aircraft pause expires", 120, function() return not PwTest.FlightPaused(air) end)
    end)

    -- Poison from the Dilophos's weapon.
    local dilo = Actor.Create("tyrano-dilophos", true, { Owner = me, Location = At(64, 34) })
    local prey = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(68, 34) })
    Hold(dilo); Hold(prey)
    Later(2, function()
        PwTest.OrderOn(dilo, "Attack", prey)
        WaitFor("Poison stuns the unit hit", 200, function()
            return PwTest.HasCondition(prey, "stunned")
        end, function(ok)
            if not ok then return end
            local hitTick = DateTime.GameTime
            Check(PwTest.Tinted(prey, "stunned"), "Poison tints the stunned unit green")
            Check(not prey.IsMobile, "Poison pauses movement")
            WaitFor("Poison stun expires", 100, function()
                return not PwTest.HasCondition(prey, "stunned")
            end, function(expired)
                if expired then
                    local elapsed = DateTime.GameTime - hitTick
                    Check(elapsed == 21, "Poison stun lasts the mod's 10 original ticks (" .. elapsed .. " world ticks)")
                    WaitFor("movement resumes after the poison stun", 100, function()
                        return prey.IsMobile
                    end)
                end
            end)
        end)
    end)

    -- Hide 18 world ticks after spawning, while the shot is in flight.
    local launcher = Actor.Create("elf-bubble", true, { Owner = me, Location = At(74, 46) })
    local hidden = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(82, 46) })
    Hold(hidden)
    Later(2, function() PwTest.OrderOn(launcher, "Attack", hidden) end)
    Later(9, function() PwCampaign.SetHidden(hidden, true) end)
    WaitFor("BubbleShot traps a target hidden after launch", 25, function()
        return not hidden.IsInWorld and PwTest.HasCondition(hidden, "bubbled")
    end, function(ok)
        if not ok then return end
        PwCampaign.SetHidden(hidden, false)
        Later(2, function()
            Check(hidden.IsInWorld and hidden.Health == hidden.MaxHealth and PwTest.HasCondition(hidden, "bubbled")
                and not hidden.IsMobile, "the returning target stays trapped without losing HP")
        end)
    end)

    -- Bubble tower on an armoured target: twice attack-after-armour in original ticks.
    local tower = Actor.Create("elf-bubble", true, { Owner = me, Location = At(72, 34) })
    local trapped = Actor.Create("primitive-powerman", true, { Owner = enemy, Location = At(77, 34) })
    Hold(trapped)
    Later(2, function()
        WaitFor("the Bubble traps its armoured target", 300, function()
            return PwTest.HasCondition(trapped, "bubbled")
        end, function(ok)
            if not ok then return end
            local start = DateTime.GameTime
            Check(trapped.Health == trapped.MaxHealth, "Bubble leaves HP intact")
            Check(PwTest.BubbleFrame(trapped) == 12, "BubbleShot starts on the Powerman's first frame")
            Check(string.find(PwTest.TargetTypes(trapped), "Bubbled") ~= nil,
                "a bubbled unit carries the Bubbled target type")
            local armor = PwTest.Rule("primitive-powerman", "PwArmor", "Value")
            local expected = PwTime.Ticks(2 * math.max(1, 25 - armor))
            WaitFor("the Bubble countdown ends", 400, function()
                return not PwTest.HasCondition(trapped, "bubbled")
            end, function(expired)
                if expired then
                    local elapsed = DateTime.GameTime - start
                    Check(elapsed == expected,
                        "Bubble lasts 2 x attack-after-armour original ticks (" .. elapsed .. " == " .. expected .. ")")
                    Check(trapped.IsMobile, "the unit moves after the bubble")
                end
            end)
        end)
    end)
end

WorldLoaded = function()
    me = Player.GetPlayer("Multi0")
    enemy = Player.GetPlayer("Enemy")
    SpellTables()
    Later(5, ThunderBoltTest)
    Later(5, ShieldTest)
    Later(5, MassTemperTest)
    Later(5, TeleportJumpTest)
    Later(5, DropStoneQuakeTest)
    Later(5, FallOutTest)
    Later(5, StoneCurseTest)
    Later(5, NoxiousGasTest)
    Later(5, SuicideTest)
    Later(5, RiseDeathTest)
    Later(5, KillPointsTest)
    Later(5, FakeTest)
    Later(5, ManaRegenTest)
    Later(5, ResurrectTest)
    Later(5, ResurrectCollisionTest)
    Later(5, MeteorTest)
    Later(5, PauseAndPoisonTest)
    Later(60, KPRejectionTest)
    FinishWhenDone("SPELLS", 2500)
end
