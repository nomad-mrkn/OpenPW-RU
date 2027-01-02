hotkey-description-pw-game-menu = Open game menu
hotkey-description-pw-speed-options = Adjust game speed
hotkey-description-pw-next-group = Select next group
pw-message-prompt = Message>
pw-speed-ok = OK
pw-options-scroll-speed = Scroll speed
pw-options-music-volume = Music
pw-options-sound-volume = Sound
pw-options-latency = Latency
pw-options-pause = Pause game

## Shroud
checkbox-fog-of-war =
    .label = Fog of War
    .description = Line of sight is required to view enemy forces

checkbox-explored-map =
    .label = Explored Map
    .description = Initial map shroud is revealed

## DeveloperMode
checkbox-debug-menu =
    .label = Debug Menu
    .description = Enables cheats and developer commands

## MapStartingLocations
checkbox-separate-team-spawns =
    .label = Separate Team Spawns
    .description = Players without assigned spawn points will start as far as possible from enemy players

## SpawnStartingUnits
dropdown-starting-units =
    .label = Starting Units
    .description = The units that players start the game with

## PwExposure
checkbox-no-hq-reveal =
    .label = Reveal Without HQ
    .description = A player without a main building for 5 minutes is shown to the enemy: their units and buildings as red markers

label-no-hq-panel-title = No HQ: revealed in
label-no-hq-entry = { $player }, { $race }: { $time }
label-no-hq-entry-exposed = { $player }, { $race }: revealed
notification-no-hq-exposed = { $player } has had no HQ for 5 minutes: their army is shown
notification-no-hq-self-exposed = You have had no HQ for 5 minutes: the enemy sees your army
notification-no-hq-hidden = { $player } has an HQ again: their army is hidden

## World
options-starting-units =
    .unlabeled = Standard

## ingame-observer.yaml
options-game-speed-test = Test (5x, test maps)
label-mute-indicator = Audio Muted
button-observer-widgets-options = Options (Esc)
button-replay-player-pause-tooltip = Pause
button-replay-player-play-tooltip = Play

button-replay-player-slow =
    .tooltip = Slow speed
    .label = 50%

button-replay-player-regular =
    .tooltip = Regular speed
    .label = 100%

button-replay-player-fast =
    .tooltip = Fast speed
    .label = 200%

button-replay-player-maximum =
    .tooltip = Maximum speed
    .label = MAX

## Command panel
label-berries = { $amount }
label-ability-fall-out = Fall out ({ $cost } mana)
tooltip-ability-fall-out = Click, then click an enemy: wears its life down to 1.
label-hunt-off = Hunt (off)
label-hunt-on = Hunt (on)
tooltip-hunt = While on, idle units hunt the wild creatures around them, the dangerous ones first, and pick up their meat.
label-attack = Attack
tooltip-attack = Click a place: they walk there and attack every enemy they meet on the way, buildings included. Shift+click queues it.

label-patrol = Patrol
tooltip-patrol = Click a place: they go back and forth between where they are and there, attacking every enemy they meet, until given another order. Shift+click queues it.

label-unload = Unload
tooltip-unload = Click the ground where the transports should land or stop and let their passengers out.
tooltip-unload-empty = Nothing on board.
tooltip-command-unavailable = None of the selected units can do this.
label-hold = Hold
tooltip-hold = They stop where they are and stay, attacking only enemies within reach, until given another order.
label-guard = Guard
tooltip-guard = Stop the current order and attack nearby enemies.
label-share-meat = Share meat
tooltip-share-meat = The selected units meet and split their meat evenly: { $total } among { $units }, { $each } each.
label-ability-fall-out-locked = Fall out: research Improve Fall out for Chief at the Sanctuary
label-merge = Combine into { $name }
tooltip-merge = { $parts } meet and become one { $name }.
label-split = Split
tooltip-split = Becomes { $parts } again.
label-disguise = Disguise
tooltip-disguise = Takes the form of a wild creature of its kind: enemies take it for one and leave it alone, but it cannot attack.
tooltip-disguise-locked = Research Disguise at the TyranoNest.
label-undisguise = Turn back
label-spell-locked = Needs level { $level }.
spell-stone-curse = Stone curse ({ $cost } KP)
spell-stone-curse-desc = Click, then click an enemy unit: it turns to stone for a while and can't move or attack.
spell-noxious-gas = Noxious gas ({ $cost } KP)
spell-noxious-gas-desc = Click, then click the ground: a poisonous cloud hurts every living thing in it, friends too.
spell-suicide = Suicide
spell-suicide-desc = The Warlock blows itself up, hurting the enemies around it.
spell-quake = Quake ({ $cost } KP)
spell-quake-desc = Click, then click the ground: the earth shakes, hurting enemy units and buildings there.
spell-rise-death = Rise death ({ $cost } KP)
spell-rise-death-desc = Three zombies rise around the Devil to fight for it.
spell-thunder-bolt = Thunder bolt ({ $cost } mana)
spell-thunder-bolt-desc = Click, then click an enemy unit: a streak of lightning strikes it.
spell-shield = Shield ({ $cost } mana)
spell-shield-desc = Click, then click a friendly unit: a shield soaks up the damage it takes, until it breaks.
spell-mass-temper = Mass temper ({ $cost } mana)
spell-mass-temper-desc = Click, then click the ground: the friendly units there get a shield for a while.
spell-teleport = Teleport ({ $cost } mana)
spell-teleport-desc = Click, then click any explored place: the Ranger is there at once.
spell-jump-portal = Jump portal ({ $cost } mana)
spell-jump-portal-desc = Click, then click the ground: a portal opens there for a while and throws away the enemies that walk into it.
spell-drop-stone = Drop stone ({ $cost } mana)
spell-drop-stone-desc = Click, then click the ground: a stone falls there, crushing the enemies under it.
spell-cure = Cure ({ $cost } mana a tick)
spell-cure-desc = While the button glows, the Unicorn keeps healing a hurt friendly unit near it on its own, one at a time, while its mana lasts. Right-click to turn that off or on. Click, then click a friendly unit: it heals that one first.
spell-fake = Fake ({ $cost } mana)
spell-fake-desc = Click, then click any unit: a harmless copy of it appears, yours, for a while.
spell-fake-locked = Research Study Fake (Unicorn) at the ManaLibrary.
spell-meteor = Meteor
spell-meteor-desc = Click, then click the ground: the ManaSpread gives itself up and meteors rain down there.
spell-meteor-locked = Research Study Meteor (ManaSpread) at the ManaLibrary.
spell-resurrect = Resurrect ({ $cost } mana)
spell-resurrect-desc = Click, then click a body: the fallen unit rises again as yours, friend or foe, at half health and mana.
tooltip-undisguise = Back to its own form.
label-population = { $used } / { $limit }
notification-population-limit = Population limit reached: build more Houses or Nests.
notification-construction-completed = Construction complete: { $name }
notification-research-completed = Research complete: { $name }
notification-under-attack = We are under attack!
notification-defense-invalid-target = Invalid target
notification-training-completed = { $name } ready.

## The interface bar
tooltip-berries = Berries: gathered by workers from bushes, spent on buildings, units and research.
tooltip-population = Population in use / limit. Units take population; the main building, Houses or Nests and production buildings provide it.
tooltip-slot = { $name } ({ $cost } berries)
tooltip-build = Takes { $time } s. Click, then click where to build.
tooltip-build-needs = Needs { $needs }.
tooltip-not-enough-berries = Not enough berries. Takes { $time } s to build.
tooltip-train = Takes { $time } s. Click to queue one, Shift-click to cancel one.
button-bar-menu = Menu
button-bar-allies = Players and objectives
button-bar-msg = Messages
label-stat-hp = HP { $hp }/{ $max }
tooltip-stat-hp = Hit points. Living units heal by eating the meat they carry.
label-tag-morale = Morale
tooltip-tag-morale = The Chief improves the attack and armour of nearby allied Primitive units.
label-tag-flying = Flying
tooltip-tag-flying = Flying: only weapons that reach the air can hit it.
label-tag-hovering = Hovering
tooltip-tag-hovering = Hovering: it crosses water, but not cliffs; ground weapons reach it, Traps don't.
label-tag-invisible = Invisible
tooltip-tag-invisible = Invisible: enemies can't see it, unless a detector is near.
label-tag-detector = Detector
tooltip-tag-detector = Detector: sees invisible enemies within its sight.
label-tag-transport = Transport
tooltip-tag-transport = Transport: carries units (Unload sets them down where you click).
label-selection-level = Level { $level }
label-selection-xp = Exp. { $xp }/{ $next }
label-selection-supply = Supply { $amount }
label-stat-kp = KP { $hp }/{ $max }
tooltip-stat-kp = Kill points: a Demon's life, spent on its spells and won back by killing.
label-stat-level = Level { $level } ({ $xp }/{ $next } XP)
tooltip-stat-level = Level and experience: kills give experience; each level raises attack and armour.
label-stat-attack = OP { $attack }
tooltip-stat-attack = Damage per hit before the target's armour (with level, upgrade and morale bonuses).
label-stat-armor = DP { $armor }
tooltip-stat-armor = Taken off every hit it receives (each hit does at least 1).
label-stat-meat-amount = { $meat }
tooltip-stat-meat = Meat carried: eaten while hurt, 1 HP per meat.
tooltip-drop-meat = { $meat ->
    [0] No meat to drop.
   *[other] Drop the { $meat } meat it carries.
}
label-stat-mana = Mana { $mana }/{ $max }
label-portrait-mana = , { $mana }/{ $max } mana
tooltip-stat-mana = Mana for abilities; it refills over time.
label-stat-construction = Building { $percent }%
tooltip-stat-construction = Under construction: a Buildman inside is building it.

## The main menu
label-main-menu-version = V2.0 2001-9-12
button-main-menu-intro = Intro
tooltip-main-menu-intro-unavailable = Import the opening movies from the play disc to watch the intro.
pw-game-type = Game Type
pw-type-melee = Melee
pw-type-rank = Rank
pw-type-map = Use Map Setting
pw-type-observe = Melee Observer
pw-type-sides = Top Vs Bottom
pw-type-no-rank = Can't play rank game, need to connected server.
pw-score-product = Product
pw-score-kill = Kill
pw-score-lost = Lost
pw-score-build = Build
pw-score-ruin = Ruin
pw-score-razing = Razing
pw-score-berry = Berry
pw-score-total = Total Score
pw-score-continue = CONTINUE
button-singleplayer-menu-campaign = Campaign
button-campaign-primitive = Primitive
button-campaign-elf = Elf
button-campaign-tyrano = Tyrano
button-campaign-demon = Demon
tooltip-campaign-unavailable = This campaign is not converted yet.
label-campaign-missions = { $race } Campaign
button-campaign-mission = Mission { $number }
tooltip-campaign-mission-locked = Win mission { $previous } first.

## PwEndScreenWidget
label-end-elapsed = Elapsed time { $time }
label-end-defeat = Your tribe has fallen
label-end-continue = Click to continue

## hotkeys.yaml
hotkey-description-patrol = Patrol
hotkey-description-hold = Hold
hotkey-description-hunt = Hunt
hotkey-description-guard-alternate = Guard (alternate)

## Skirmish lobby display names (OPW-15). label-skirmish-game names the local server that
## Game.CreateLocalServer opens for a skirmish (the lobby title). map-title-<slug> and
## map-category-<slug> are the display names of converted map metadata (Title and Categories):
## the slug is the converter's map folder name (AssetInstaller/Maps.cs Slug). The patched
## engine resolves these keys and falls back to the raw metadata when a catalog omits them.
label-skirmish-game = Skirmish Game
map-category-conquest = Conquest
map-title-2-east-west = (2) East-West
map-title-2-last-war = (2) Last War
map-title-2-one-vs-one = (2) One VS One
map-title-2-three-bridge = (2) Three Bridge
map-title-3-dangerous-land = (3) Dangerous Land
map-title-4-clover = (4) Clover
map-title-4-dino-legend = (4) Dino Legend
map-title-4-four-ways = (4) Four Ways
map-title-4-go-over = (4) Go over
map-title-4-green-hill = (4) Green Hill
map-title-4-jurassic-legend-v2-0 = (4) Jurassic Legend v2.0
map-title-4-jurassic-war = (4) Jurassic War
map-title-4-the-x-cross = (4) The X Cross
map-title-6-diamond = (6) Diamond
map-title-6-dino-hunting = (6) Dino Hunting
map-title-6-dino-hunting-fixed = (6) Dino Hunting Fixed
map-title-6-hexa-war = (6) Hexa War
map-title-8-jurassic-world = (8) Jurassic World

label-stance-marker = H
label-training-next = 2
