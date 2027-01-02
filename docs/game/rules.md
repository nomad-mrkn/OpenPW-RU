# Game rules

The mechanics shared by all races, recovered from `Pw.exe` and the data files. Per-race numbers are in
[primitive.md](primitive.md) and [tyrano.md](tyrano.md). Confidence: **C** confirmed in code, **D** deduced from the
data.

## Time

The game advances in ticks of `ms = speedTable[speed]`, a table of 16 speeds at `0x563ac4`: 45, 47, 50, 52, 55,
58, 62, 66, **71**, 76, 83, 90, 100, 111, 125, 142 ms. The default index is 8 (**71 ms, about 14 ticks a second**);
the options slider shows `15 − index` (C, `0x456a1d`, `0x42a5e2`).

All durations in the data are ticks: training and construction (`.chr` 0x18c), upgrades (`Upgrade.upi` 0x204),
items. Animations advance one sequence step per tick. A walking unit moves each tick by the walk step for its
facing and current frame, plus the speed upgrade's bonus on each moving axis (C, `0x45d1a0`). So the "speed"
in the race tables is pixels per tick: Soldier 5.8 px per tick, about 82 px per second at the default speed.

The mod runs two world ticks for each original tick (`PwTime.TicksPerOriginal`,
[tickrate-plan.md](../history/tickrate-plan.md)): its game speeds are half the table's (36 ms at normal speed, close to
OpenRA's 40), so the rules hold durations twice the original's and speeds per tick half (Soldier 2.9 px per world tick),
and every animation frame lasts two world ticks. The tables in docs/game keep the original's ticks.

## Resources

- **Berries** are the resource. Every player starts with 400 (`P_PLAYE` 0x144) in sixteen of the seventeen skirmish
  maps; `(4) Jurassic War.jw2` gives 1000. Campaign scenarios set their own amounts per player (P01: human 1000, AI
  500; [campaign.md](../formats/campaign.md)). The installer exports each skirmish map's amount as its
  `PlayerResources.DefaultCash` (`Maps.cs`); campaign missions apply `Mission.Cash`.
- Each berry bush starts with its own stock, set per bush in the map: 219 to 60,000 in the original maps, most
  skirmish bushes 4,000 (C, [map.md](../formats/map.md#map3-objects)). Hovering over either of its cells shows what
  is left. The art changes at 1,500, 1,000 and 500 left (C, `FUN_0045bb14`).
  As in the original, workers consume the stock permanently. In OpenPW the empty bush stays on the map.
  Players see the count only while the bush is in sight ("Berries: 1500"). The original shows the count from
  when the player last saw it.
  **Mod change:** in campaign missions, skirmish and multiplayer, players can use "Berries per Bush" to set
  the same starting stock for all bushes: 1,000, 4,000, 8,000, 12,000, 16,000 or 20,000 (`PwBerryStock`).
  Map Default keeps each bush's own stock.
- **One worker gathers a bush at a time** (C, hand-written assembly in `Pw.exe`): a worker holds the bush for its
  gather animation (a "taken" bit in its `MAP3` word, `0x10000000`, set at `0x45bb89` with a table of holders at
  `0x54cb5c`/`0x54cb60`, freed at `0x45bc0b` when the animation ends, or at `0x45bc58` when it stops gathering).
  Arriving at a held bush (`0x45b832`), it goes to the nearest free bush within 5 cells (`0x45ba99`, an 11 × 11
  search) or waits there. Elf Wizards hold it while casting and let go before the berries fly (`0x45f5e8`). So a bush
  yields at most 12 berries per gather animation. In the mod: `BerryBush.MaxGatherers: 1`, `GatherBerries`.
- A worker plays its gather animation once (`Buildman`: 48 steps), then carries **12 berries**, plus the
  gathering upgrade (+4) (C, `FUN_00476e88`: `12 + bonus[player][type]`). It delivers to the main building.
  **Mod change:** a main building can't be placed near a berry bush: two free cells between them
  (`AcceptsBerries.BushClearance`, checked in `Builder.CanPlace` for players and the AI alike).
- A **second resource** exists (`P_PLAYE` 0x194, 1,000 at start; type cost 0x194; upgrade cost +0x22c), but every
  unit, building and upgrade costs 0 of it in the shipped data. The mod can leave it out.
- Elf Wizards don't carry: they stay at the bush, and each trip's berries fly to the Heaven on their own (Berry fly,
  `JW2_11` record 16: 16 flight frames, 4 px per tick).
- Repair costs 2 berries per +5 HP (C, `0x459379`). Cancelling refunds the full cost (C, `0x4572dc`).

## Message-box cheats

In the original single-player campaign, press Enter to open the message box, type the command as shown and
press Enter again. The dispatcher at `0x473877` looks up the input length and a checksum in the table at
`0x6690d8`. For the checksum, it XORs each byte with the number of bytes remaining, including that byte, and
sums the results. On success the message box closes silently at `0x4737fe`. An input that misses the table
continues to ordinary message handling at `0x4737a6`. Different inputs can share the same length and checksum
(D).

In this section, **C** marks effects observed in original game state and **D** marks behavior traced in the
decompiled executable.

| Input | Effect | Evidence in `Pw.exe` |
|---|---|---|
| `eat berry berry.` | Adds 10,000 berries to the current player, as observed in P01. | C/D, `0x473afb` |
| `i got a power.` | Sets the player's primary selected unit to displayed level 10. Adds 100 to each of current HP, maximum HP, attack and armour, plus current and maximum mana for units with a mana pool. Repeating the command adds the bonuses again. | C/D, `0x473b0d` |
| `where am i ?` | Reveals the map. Enter it again to restore fog while keeping the map explored. | D, `0x4738cb`, `0x467d14` |
| `skip the scenario.` | Takes the win transition for the current campaign stage. | D, `0x4738b8`, `0x456b6c` |
| `go stage #1` through `go stage #12` | Jumps to the numbered stage in the current tribe's campaign. Use unpadded numbers with no trailing period. | D, dispatch slots 19–30 at `0x4738d9` through `0x473aa7` |
| `show ending story.` | Takes the final-stage ending path for the current tribe and exits the campaign loop. | D, `0x473ad1`, `0x456b94`–`0x456b99` |

`PwReleaseCheats` matches the listed case, spaces and punctuation exactly in release builds. The berry,
power and reveal commands are available in local campaign and skirmish sessions with one human player.
The power command raises the strongest eligible selected unit using health, mana, attack and armour.
Ties go to the oldest unit. In the campaign, skipping marks the current mission as won, jumping marks
the mission before the destination as won, and the ending command marks the final mission as won.
Test maps leave campaign progress unchanged.

In those OpenPW sessions, enter `unlock buildings.` to unlock the invoking player's worker rosters for the
rest of the game. Workers can build entries with unmet tech requirements or campaign building restrictions.
Placement rules, berry costs, training and research requirements, and campaign progression still apply.

## Orders

The original's manual (`Unitcontrol.htm`, `ShortKey.htm`) lists the orders every unit takes: Move (right click, past
enemies and prey), Attack (A, then a click: walk there and attack what turns up; on a unit or building, attack it),
Hunt (Z: an H mark, hunt the wild creatures in sight; enemies only in reply), Patrol (P, then a click: back and forth,
fighting enemies, not prey) and Stop or Hold (H: stop where it is and stay, attacking only what is within reach,
until the next order). OpenPW's Hold does that through the Defend stance, put back by the next order (`PwHold`); a
holding unit doesn't hunt. Control groups work as in the manual too: Ctrl+number makes one of the
selected units, the number selects it again (a double press also centres the view on it).

A group sent somewhere with a right click gets a cell for each unit around the place, in the arrangement the units
already have (`PwGroupMove`; the original gives each its own target too, seen in OpenPW-RU's capture of P01's three BuildMen). A unit others
stopped on the way goes on once they have moved (`PwMoveFinish`): OpenRA's move ends for good where the unit is blocked
within 8 cells of its destination.

The command panel shows them in two groups: the Orders (Attack, Hunt, Patrol, Guard, Hold, and Share meat when it can
be done), always in the same places and greyed out where none of the selected units can use one, and then the unit's
own actions (build list, training, abilities and spells, Unload, the Tyrano commands). A building selected alone has no
Orders: what it trains starts at the panel's left. The icons are the original's
`Action.trt` buttons. In the original Stage I samples across all four races, players saw Guard in slot 4 and
Hold Position in slot 5. Under Guard, Jarrmyn pursued a hostile and stayed at the combat position for 290 observed
idle ticks after the kill. In OpenPW, Guard (G or D) stops the unit and allows pursuit without assigning an
escort or a return destination. Hold (H) stops the unit and permits attacks in reach. Both commands cancel
pending targeting. See the [Guard and Hold checks](../re/OPW-59-guard.md).
The camera jump to the base, H in OpenRA, moves to Home, as H is Hold.

## Combat

Damage per hit (C, `0x457cc4`):

    damage = max(1, attacker attack + attack upgrades − (target armour + armour upgrades))

- The attacker's side is ×1.5, rounded down, under the Chief's morale (unit flags 0x1f000; [The Chief](#the-chief)).
- The target's armour is raised by a percentage under a shield effect (flags 0xc00).
- A melee unit stands still through impact (`PwStandToStrike`). For a direct attack on a moving unit
  with known bounds, Buildman, Powerman (including Shield of Peace) and Ranger finish the attack cycle
  before pursuing the same visible target. A new move order can interrupt recovery. Ranged units shoot on the move.
- Weapons with a splash radius (weapon record 0x1f8) hit everything inside it
  ([effect.md](../formats/effect.md)).
- Whether a weapon can hit a unit is the bit of its target mask (weapon 0x154) for the unit's movement class (`.chr`
  0x17c; C, `FUN_00457c40`): bit 0 ground, 1 buildings, 2 hovering units (Insect, Rhamphos, Warlock), 3 air. Every
  weapon that hits ground units also hits hovering ones, except the Trap's (mask 1); the Phoenix's fire hits only air
  (mask 8). Hovering units move as ground units that can also cross water ([map.md](../formats/map.md)).
- For weapons with a nonzero `JW2_12` 0x14c, attack range is `.chr` 0x1b0 (0x1b4 against air), plus the level bonus.
  At zero, the original doubles the attacker's rectangle at `.chr` 0x370 and tests it against the target's
  unscaled rectangle. Touching edges count (C, `Pw.exe` 0x457b43–0x457bf6). Reach depends on both actors and
  the direction. At 32 px per cell a Powerman can hit a Giant in all eight neighbouring cells. A Buildman can
  hit another Buildman one cell east, but must move closer if the target stands one cell west or on a diagonal.
- **Mod change.** OpenPW's `^Melee` template uses `Range: 1c512` and `InstantHit`. From cell centres this covers
  all eight neighbours of a one-cell target. The earlier `1c256` approximation covered the four sides.
  Neither radius reproduces the original rectangles for every pair.
  On direct orders, Buildman, Kelpa, Velocis, Tyranos, Triceratops and Picatyrano use the rectangles against units listed in
  `rules/reach.yaml`. A Triceratops can hit a Galimimus 32 px east and 64 px north, but must approach one
  32 px east and 64 px south. On direct orders against listed mobile targets, Powerman (including Shield
  of Peace) and Ranger normally check both weapon range and rectangle contact, including against
  temporary interceptors. When forced to attack their own worker, they follow successive movement goals
  after a strike. Rectangle contact alone can start the next swing at the end of that pursuit.
  In campaigns and skirmishes they also check pursuit of automatic targets, replacements in the same
  group and targets found during attack-move. They can take a final step inside
  weapon range or walk around a blocked side. If an independent automatic attack finds no free
  attack position against its target and cannot reach another enemy, the unit starts its next queued action. A direct attack
  or an active attack-move keeps waiting for an opening. Defend and Hold Position
  prefer a reachable enemy over a closer one outside contact. Return Fire requires an attacker in contact.
  Moving out of contact after preparation does not cancel the hit.
  A Buildman with a ready weapon waits one original tick before starting preparation for a direct attack
  from contact with a stationary target. An immediate repeat on the same target preserves that first tick.
  When ordered to attack another of its owner's workers, a Buildman approaches the clicked pixel in the
  target's cell. If the worker moves, the attacker keeps that heading until a turn at a cell boundary
  or a step that would carry it past the click. It then aims for the worker's current position.
  See [the pursuit and timing checks](../re/OPW-57-hidden-and-melee.md) and
  [the campaign contact tests](../re/OPW-58-return-and-contact.md).
  Against buildings, attackers use the footprint and some can start a swing during approach at their own
  `StructureReach`. For a House, the final step from an adjacent position also checks the attack rectangle
  relative to the top-left footprint corner. The Trap overrides the template with `2c0`. Kelpa keeps a
  separate `2c0` weapon for cases outside the [rectangle checks](../re/OPW-59-guard.md#kelpa).
- The time between attacks is the attack delay at 0x13cc, reduced by the level bonus.

**Poison.** The poison weapons (`JW2_12` "Poison arrows", record 20: the Dilophos and the wild Dilophosaurus;
"poison-arrow", record 44: the Soldier's Venom arrow) stun the unit they hit for a moment, as in the original. The mod
stuns for 10 original ticks (`^Poison`, `Duration: 20` world ticks): the unit can't move or attack, tinted green. How the original
does it is not traced in `Pw.exe`; the record's 0x150, once taken for a damage kind, is the effect's draw style (C,
`FUN_0047a8e0` picks the draw routine by it).

**Scripted hiding.** An attacker can finish a prepared hit after leaving the map. A direct hit keeps its
living target through a scripted hide. A replacement on the same spot receives neither that hit nor the
direct poison stun. Bubble Shot also keeps its victim. Venom Arrow still affects an area.
In Primitive 08, the defeat check waits for a strike the chief prepared before disappearing.
If it kills the last alien, the mission triggers can return the chief.
Idle ground units and landed Phantoms can resume separating across a cell boundary after a second
scripted hide. An idle ally returning late can rejoin its original group at the saved position,
including after another interruption. If the previous neighbour remains hidden or starts moving,
two idle members still touching across adjacent cells can resume separating without it.
The first member to hide saves the full group before anyone leaves, so the order of successive
hides does not split a group of four into unrelated pairs.
When a hovering AngelElf and a landed Phantom of the same
owner overlap on return, the AngelElf moves aside at flight height. The Phantom keeps its landing cell.
See [OPW-56](../re/OPW-56-hidden-and-melee.md), [OPW-57](../re/OPW-57-hidden-and-melee.md)
and [OPW-58](../re/OPW-58-return-and-contact.md) for the tests and the limits of the comparison.

### Observed attack timing

These measurements (C) come from recorded actor and weapon states in the original game. Weapon indices were
checked against the `.chr` and [`JW2_12`](../formats/effect.md) records. Times use original ticks. The first-hit
clock starts at attack state entry. Flight measures from the first sampled in-flight record to the first sampled
impact. Hit intervals describe the listed encounters.

| Encounter | First hit (ticks) | Observed HP loss per hit | Weapon behavior |
|---|---:|---|---|
| Direct order, Buildman → Buildman, Giant, Insect or House | 8 | 5 against Giant, otherwise 10 | Hits repeated every 29 ticks against stationary targets. |
| Direct order, Powerman → Buildman | 5 | 25 | Hits repeated every 30 ticks against stationary targets. |
| Primitive 1, Jarrmyn → RiseZombie1 | 6 | 40 | Direct hit (weapon 8) |
| Elf 1, RedElf → Galimimus | 13 | 20 | Weapon 10 flew for 5 ticks on each of the first two hits. Those impacts were 27 ticks apart. |
| Elf 1, RedElf → Pteranodon | 10 | 20 | Weapon 10 hit the air target five times. Flights took 2–5 ticks. |
| Tyrano 1, Dilophos → Dilophosaurus | 10 | 30 | Weapon 20 flew for 2 ticks at separation 122–123 px. Four impacts were spaced 29 ticks apart. |
| Custom game, Darkbat → Galimimus | 13 | 26 | Weapon 33 flew for 2–4 ticks. Impacts were 43 and 49 ticks apart, with renewed pursuit in the longer interval. |
| Elf 4, AngelElf → Galimimus | 10 | 150 (lethal) | Weapon 16 was in flight one tick before impact. The target had 150 HP. |
| Demon 1, Deca → Velociraptor or Ceratosaurus | 19 | 150 on nonlethal hits | Weapon 34 started in impact state. Impacts were 41 ticks apart in both the ordered attack on the Velociraptor and the retaliation against the Ceratosaurus. |

An attack order can bind the target before the attacker enters its attack state. In Primitive 1, a PowerMan
bound a Galimimus at 257 px and entered the attack state at 39 px (C). The distance in these samples is the
larger axis gap plus the integer quarter of the smaller gap. Exact firing and disengagement thresholds and
unprovoked acquisition require separate observations.

## Invisibility and detection

- Units whose type has `.chr` 0x1f8 bit 0x2 are invisible from the start (unit flag 0x40, set when the unit is made
  or comes out of a transport; C, `0x460118`, `0x4573d6`): the Primitive Trap, the Elf Pixie, the Demon MudMan and
  DeathEye. The Vanishing spell (record 7) would do the same for a while, but no unit has it.
- An invisible unit is seen by its owner and allies, and by any other player only where one of that player's
  detectors covers its cell (C, `0x4682e0`). Attacking doesn't reveal it.
- Detectors mark their whole sight for this (C, `0x46832b`): the types with 0x1f8 bit 0x1 (Primitive Revolver and
  Trap, Tyrano TwinRhamphos and Ascomoid, Elf Pixie, Demon DeathEye), and the units whose detection research their
  owner has (Improve StoneTower Detection, Study Bubble Detection Secret, Learn Volcano Detection: the towers detect
  nothing before). Buildings detect once finished.
- **Mod change (no HQ):** a player without a finished main building (Sanctuary, TyranoNest, Heaven, DemonDen) for
  4,225 ticks (5 minutes at the default speed) is exposed: each enemy sees a red marker on every unit and building of
  theirs it can't see itself, in the fog, in the shroud, or invisible out of detection. The marker shows where, on the
  map and the minimap; it reveals nothing else, and an invisible unit still needs a detector to be attacked. A box at
  the top left lists every player counting down, with name, race and time left (the viewer's own row red, allies'
  orange, enemies' green). A finished main building hides them again and restarts the count (`PwExposure`; a lobby
  checkbox, on by default; off in the campaign missions).

## Meat and healing

- A wild creature (owner 8, type kind 1) killed leaves meat worth its cost (`.chr` 0x190) plus a random part in
  0..cost/4−1, as a ground item of type 1-4 (Food small, middle, large, big: at most 500, 1000, 2500 and above)
  (C, `0x462ea6`, `0x4694d0`). It drops on the first free walkable cell of an expanding square up to radius 14 cells
  (`0x462b64`); the drop is never deleted.
- A unit on the meat's cell takes all of it into its carried store (unit +0x2c) (C, `FUN_004630b3`); an idle unit
  with Hunt on looks for items within 192 px on the larger axis, newest first (C, `FUN_004631f6`, called from the
  Hunt branch at `0x45d522`).
- A hurt unit that can heal (`.chr` 0x1c8 = 1) eats one portion per 8 ticks for 1 HP (C, `0x46089a`, called on the
  global `tick & 7 == 0` pulse from `0x45d293`). Without meat, units with 0x1cc = 0 heal 1 HP every 32 ticks (the
  wild creatures and the other 0x1cc = 0 units); living Primitive and other 0x1cc = 1 units only by eating; units
  with 0x1c8 = 0, such as machines, don't heal. Buildings with 0x1c8 = 1 heal 1 HP every 64 ticks (`0x456c51`).
- Items on the ground count down every 32 ticks from a per-type period (table `0x5675fc`): Food 1, so meat loses 1
  per 32 ticks until gone; the other items 400 (C, `FUN_00462a30`). The mod keeps the other items until picked up.
- Dead wild creatures come back, as in the original (C, `Pw.exe` 0x460b2a-0x460c5f, 2026-11-22): once a wild
  creature's body is gone (below), it waits its type's `.chr` 0x18c in ticks (the training time field: Velociraptor
  1920, Tyranosaurus 9600, Psittacosaurus 640), then stands again on the place where it was first put, wild (owner 8)
  and whole. Resurrect takes it out of the dead for good. The mod (`PwRespawns`, each creature's `Delay` in
  rules/wild.yaml) waits the same total from the death: fall, original body time and wait (Psittacosaurus 970 ticks,
  about 69 seconds at the default speed; Velociraptor 2254, about 2 min 40 s; Tyranosaurus 10098, about 12 min).

## Dead units and bodies

A unit that dies goes to a list of dead units (C, `FUN_00462061`) and plays its die animation (`.chr` group 3), one
frame a tick (C, `0x460ac0`). A ground unit then lies on the animation's last frame for its type's `.chr` 0x13d0
ticks (C, `0x460b10` → `0x461faa`): 320 for most ground units, 480 for the Tyranosaurus and PicaTyrano, 0 for every
flyer, the hovering Rhamphos and ManaSpread, the BowMachine and the Wizard, which vanish once they have fallen. Then
the body is no longer drawn (unit 0x6c = 1, `FUN_004597ca`) and the unit leaves the list. The body fades over its
whole `.chr` 0x13d0 time in 32 alpha levels (`0x45a2da`). A Fake copy (unit flag 0x10) leaves no body and no grave.
While a unit falls or lies, Resurrect can raise it; a flyer, the Rhamphos, the ManaSpread or the Wizard vanishes
once it has fallen and can no longer be raised. `PwBody` (on `^Unit`) draws the fall and body and records it in
`PwGraveyard` with the type's `.chr` 0x360 collision rectangle.

## Repairs

A Buildman, Dinos or Wizard can repair a finished, damaged friendly building. On each fourth original tick each
worker in range spends 2 berries to restore up to 5 HP, including the last partial step. Workers stop once the owner
cannot pay or the building reaches full health. A Sanctuary missing 70 HP takes 14 steps and 28 berries.

Insects cannot repair a DemonDen. Every building with `.chr` 0x1c8 = 1 (for example DemonDen, Tomb, Tyrano Nest,
DeathDen and the other Demon buildings, and the rooted plants) restores 1 HP every 64 original ticks at no cost
(0x456c51). Every unit with 0x1c8 = 1 and 0x1cc = 0 (the wild creatures, most Tyrano units, AngelElf, DeathEye,
Phantom, Warlock and the raised zombies) restores 1 HP every 32 original ticks. While the unit carries meat, it
eats one portion every 8 original ticks for 1 HP in place of that slower healing. Campaign units keep the meat
recorded in the mission's OBC record at offset `0x2c`.

## The Chief

- Morale (help file, Special Abilities: "the Morale of chiefs can add to nearby primitive units"): every 16 ticks the
  Chief (`.chr` 0x1f8 bit 0x8) marks the friendly units within 288 px, 9 cells (0x19c), that can take it (0x1f4 bit
  0x400: most living units of every race; not the BowMachine, nor the Chief himself), and a marked unit attacks with half
  as much again, rounded down, before armour (C, `FUN_00457480`, `0x4576d7`, `0x457d29`). It gives no armour: the armour
  bonus next to it in the code has its own flag (0xc00, set at `0x47850d`). OpenPW-RU keeps the original's bonus,
  range and cross-race scope. In same-owner duels at 3 cells the Ranger hit the Chief for
  30 + 15 - 40 = 5 and Velocis for 35 + 17 - 40 = 12. Primitive units under morale display the ring (^Morale).
  The Chief and BowMachine receive neither the bonus nor the ring.
- Fall out (`JW2_11` `Fall out.maz`, unlocked by the upgrade Improve Fall out for Chief): aimed at an enemy unit for
  80 mana (record 0x1e4); it wears the target's HP down to 1 (1 HP per tick) without killing it. The Chief has 100
  mana (`.chr` stat 4), regained at 1 every 16 ticks, as every unit with mana (C, `0x46090a`).

## Population

Units use population (`.chr` 0x184), and Houses, Nests and the main building provide it (main 9, House or Nest
10) (D).

## Levels

Units with flag bit 1 (0x1f4 & 2) gain levels 0–9 (C, `FUN_00458b2c`). Players see them as 1–10, as the original's
help file counts them (`Levelup.htm`), and so does OpenPW's selection panel and spell tooltips; these docs use the
data's 0–9 unless they say otherwise. The original shows a unit's level on its portrait too. **Mod change:** OpenPW's
is plain text, the level from 1 in the portrait's top-right corner, large and in a group, in one font (FreeSans) and
colour for every race; buildings and units without levels have none. In a group, a unit with mana also has a blue
mana bar on its portrait, over the health bar, with its mana in the tooltip (OpenPW's).

- Experience comes from kills only: the killing blow (`FUN_00457d4b`, when HP reaches 0) calls `FUN_00458adc`,
  which gives the killer the victim's population (`.chr` 0x184), unless the victim is allied or a building (move
  class 1). Machines and wild creatures count like any unit. The remainder carries over to the next level. OpenPW
  keeps no experience at the top level: what is left over from the last level-up goes too.

- A level costs `xp_per_level − reduction` experience. The reduction comes from the "Reduce Level Up Exp."
  upgrade, 2 per level, kept per player at `0x54de20`.
- Each level raises HP, attack, armour and two more stats by an even share of `cap − base`, so at level 9 each
  stat reaches its cap (`.chr` 0x168–0x178): `gain(L) = ⌊d·(L+1)/9⌋ − ⌊d·L/9⌋`, `d = cap − base`. HP has
  cap = base for every unit, so HP does not grow.
- `Level.lvt` adds a per-type bonus row (170 types × 8 rows × levels 0–9) (C, `FUN_004594d2`,
  `FUN_00459527`):
  - row 0: % reduction of the value at `.chr` 0x13cc, which is the attack delay (D);
  - row 1: attack range bonus in pixels, also against air;
  - row 2: spell power: the spell's effect is raised by this % (C, `0x478db8` reads the table at `0xe5e0b8` + 0x50);
  - rows 4 and 5 (Dilophos; MudMan and Gargoyle): no code reads them, so they have no effect.

In the mod, a unit that gains a level shows the Level Up art (`JW2_11` record 23, played twice as fast as the
original's frames) and its sound, only where the viewer can see the unit (`PwLevels`).

## Upgrades (`Upgrade.upi`)

64 records of 0x394 bytes after a `u32` 100. Each building lists the upgrades it researches (`.chr` 0x2c8 count,
0x2cc list).

| Offset | Content |
|---|---|
| 0x00 | Name |
| 0x41 | "Improve at <building>" text |
| 0x84, 0x88 | Number and list of affected unit types |
| 0xc8 | Levels (1, 3 or 5) |
| 0xcc + 0x14·s | Bonus per level for stat *s*: HP, mana, attack (0xf4), armour (0x108), 2 unknown, range (0x144), speed (0x158), sight (0x16c), transport (0x180), gathering (0x194), ability (0x1a8), detection (0x1bc), skill (0x1d0) |
| 0x1e4 | Hotkey (ASCII: `G`athering, `W`eapon, `A`rmour, …). The button icon is the record number: `Upgrade.trt` has one per record (48) |
| 0x204 | Time per level (ticks) |
| 0x218 | Cost per level (berries) (C, `0x476e2e`) |
| 0x22c | Second-resource cost per level |
| 0x240 + 4·k | Level *k* has a required building |
| 0x254 + 0x40·k | That building's type (only when the flag is set; the other entries are leftovers) |

## Items (`Item.itm`)

32 records of 0x174 bytes: name, cost (0x40), time (0x48), the unit type that can equip it (0x50), the type it
becomes (0x90), attack bonus (0xd4) and armour bonus (0xd8), hotkey (0xf4, ASCII; the button icon is the record
number in `Item.trt`). On the ground an item is `JW2_07` `I<nn>.spz` (palette `Item.pnt`). The Blacksmith sells the four Primitive
items (`.chr` 0x30f count, 0x310 bytes). Equipping is permanent: the unit becomes the equipped type.

In play (from the original game): the Blacksmith makes the item, which appears on the ground beside it, even when
every cell there is taken. The player selects a unit of the item's type and clicks the item; the unit walks over,
picks it up and becomes the equipped type, keeping its level and experience. The other
items (Medical Herb, the Dragon's Pearl, …) have no target type and belong to the campaign.

## Tech tree (`.chr`)

| Offset | Content |
|---|---|
| 0x1fc, 0x200 | Number and list of required buildings |
| 0x240, 0x244 | Workers: buildings they can build |
| 0x284, 0x288 | Buildings: units they train |
| 0x2c8, 0x2cc | Buildings: upgrades they research |
| 0x30f, 0x310 | Buildings: items they sell (bytes) |
| 0x330, 0x334 | Building footprint in 32-pixel cells |
| 0x188 | Transport size (1 for workers, 2 for soldiers) (C, `0x45f334`) |

## Merging (Tyrano)

The command panel offers a merge when the selection holds (C, `0x4716d1`):

| Ingredients | Result |
|---|---|
| 2 × Velocis | TwinVelocis |
| 2 × Rhamphos | TwinRhamphos |
| Dilophos + Pteras + Trices | Mutant |

Each recipe also passes an availability check (`FUN_0047259e`), where the result's own requirements apply:
TwinVelocis needs a LandNest, and Mutant needs the "Mutant Morphosis" upgrade (D). The merged unit keeps the
originals and releases them when it changes back (C, `0x45ff60`). Units carry flag 0x800 when they can merge.

In the mod (`PwMerge` on the parts, `PwMerged` on the result): the parts meet at the one nearest their middle and
become the merged unit there, with their mean health and their lowest level. Split, they come back with the merged
unit's health share and their own levels. If one of them is lost, ordered elsewhere, or doesn't arrive within 400
ticks, nothing happens. The population adds up (TwinVelocis 4 = 2 + 2, Mutant 11 = 2 + 4 + 5); a TwinRhamphos takes 2
of its parts' 4.

Two Velocis have 400 HP in total and each deals 35 damage every 29 original ticks. After merging,
a TwinVelocis has 350 HP and deals 55 every 40 ticks. The Mutant has 550 HP and deals 100 splash
damage every 64 ticks. Its three parts have 730 HP in total.
The TwinRhamphos has no attack (`.chr` attack 0 and no weapon; the help file lists it with no ground or sky attack):
it is a scout, and a detector.

The AI (`PwMergeBotModule`) merges the Tyrano units waiting at its base that aren't in an attack or defence squad:
every TwinVelocis and Mutant it can, the closest parts together, and one TwinRhamphos to see invisible units. With a
part of the Mutant and no Mutant Morphosis, it researches it. Its Ground Dino Mutation Armor and Weapon research come
before more units once it has four (`PwUnitBuilderBotModule.PriorityResearch`): Tyrano units have no armour of their
own.

## Disguise (Tyrano)

The help file (Special Abilities): "Tyranos are mutated dinosaurs. They have the ability to revert to their original
forms. They often use this ability to sneak past sentries as hunting game … it has a disadvantage of not being able
to attack." The Disguise research (`Upgrade.upi` 42, at the TyranoNest) lists Velocis, Dilophos, Rhamphos,
TwinRhamphos, Pteras and Trices.

In the mod (`PwDisguise`): the unit takes the look of the wild creature of its kind (Velociraptor, Dilophosaurus,
Rhamphorhynchus, Pteranodon for both pterosaurs, Triceratops) and back, keeping its own health, speed, level and
experience. Disguised, it cannot attack; enemies see the creature's name and the Creeps' colours, and nothing attacks
it on its own (it has the Wild target type), though it can still be attacked by order. The original's stats in
disguise are not known.

## Spells (`JW2_11`)

Which spells a unit has is its type's spell bitmask, `.chr` 0x1f0 (bit *n* = record *n*), copied to the unit when it
is made (C, `0x460108`, `0x4615cf`). A spell button is usable (C, `FUN_0046c3a5`) when the owner has the research
of record 0x15c (−1 none; Fall out 1, Fake 15, Meteor 18), the unit's level (counted from 0) is at least record
0x160 (Thunder bolt 1, Mass temper 3, Jump portal 3, Stone curse 1, Quake 1; the help file counts levels from 1),
and its mana covers the cost.

A spell record's costs (C, `FUN_00478cd5` checks them, `FUN_00478db8` pays them): 0x1e4 mana (Primitive and Elf:
Fall out 80, Thunder bolt 40, …) and 0x1e0 health (Demon: Stone curse 85, Noxious gas 120, Quake 150, Rise death
100, Suicide 1). The caster needs more health than the cost. The effect (0x1e8, negative = damage) is raised by the
caster's spell power. Area effects hit within the radius (0x1f8) on the effect frames listed at 0x8bc (count 0x8b8),
one frame a tick (C, docs/formats/effect.md), until the effect ends: Noxious gas on every frame for its duration (0x1f4, 144
ticks: 144 blows), Quake on its frames 0-24 (25 blows), Suicide once. Meteo's 60 meteors (0x1ec) each fall after a
random 1 to 0x1f0 (48) ticks, within 80 px of the place, and hit on their frame 6 (C, `0x478eea`). Stone curse sets
the target's petrified flag (unit flags 0x20) and a stone counter of its 66 (unit 0xa0, `0x461faa`) on its hit frame;
the unit's update counts it down and clears the flag at 0 (C, `0x461b37`), every tick (D).

Elf spells in the mod (`PwSpell`): Thunder bolt 80 damage to a unit; Shield a 480-point damage shield on a friendly
unit (the shield pool of `0x478db8`, drained by damage in `FUN_00457d4b`), Mass temper 160 for 300 ticks to the
friendly units within 56 px; Teleport the Ranger to any explored place; Jump portal open 54 ticks (0x1e8, counted every
tick, `0x478b6e`), throwing enemies that walk in every 4 ticks (`0x478a40`) 12 cells away (the landing is the mod's); Drop stone 200 within 64 px; Cure (below); Fake a copy of a unit, the caster's own, harmless, gone on the 30th global 32-tick boundary (Fake's 0x1ec 30 ×
32: the original's timer for summoned units); Meteor 60 meteors of 30 within 64 px, falling within 80 px of the
place 7 to 54 ticks after the cast, the ManaSpread lost; Resurrect (below). The ManaSpread's passive (.chr 0x1f8 bit 0x4, and its name) transfers one mana per recipient (Mana fill, 0x478619 and 0x47861f).
The range and interval are the mod's. Magic.trt holds 16 icons (records 0-15): Cure, record 18, takes Vanishing's.

**Rise death** (record 15, the Devil; target type 1, a place; hotkey R; 100 kill points) opens its place-targeting
mode when R is pressed (world mode 53, the pink 56-63 loop at 100 ms) and casts on the clicked place; the mod raises
its three zombies around the Devil (see [OPW-48d](../re/OPW-48d-targeting.md)).

**Resurrect** (record 10, the AngelElf; target type 4, a fallen unit; 80 mana) raises one body (C, `Pw.exe`,
2026-11-22). The target is the dead unit under the cursor (C, `FUN_00475104`): any unit type (not a building) that
is dead, still in the dead list and seen by the player, whoever owned it; the click is hit-tested against the type's
`.chr` 0x360 collision rectangle, newest dead unit first. The cast (C, `0x479397`) returns the same dead unit to the
active list for the caster's player, keeping its type, position, facing, level and experience, with 0x1e8 (50)
percent of its most health and 0x1ec (50) percent of its most mana. With no body under the click the spell is not
cast.

**Cure** (record 18, the Unicorn) is cast on its own, as a passive (C, `Pw.exe`, 2026-11-22):

- Every 16 ticks, staggered between units (`(tick & 15) == (unit slot & 15)`, `0x457730`), a unit whose type has
  flag 0x10 (`0x677440`) and more mana than one tick's cost looks for a target: an allied unit, not itself, of a
  type that can be healed (`0x67743c` flag 0x10), hurt, within its range (`0x6773e4`, the Unicorn's 96 px). It
  picks the lowest per-type value at `0x677408` (`.chr` offset 0x1c0). The first match wins ties. The routine is skipped while the unit has state flags 0xb0 (dead, stone, …).
- It casts Cure at the target (`0x478db8`, 1 mana) and again at itself (`0x478cd5`: its 6-frame glow and the
  sound, record 0x834). Each cast is its own spell object from a shared pool (`FUN_0047b1c0`); nothing limits how
  many a caster has.
- The target's Cure heals from its first tick, for 15 ticks (record 0x228 frames, `0x478839`): each tick, if the
  caster has 1 mana and the target is hurt, 1 mana for 2 HP, capped at full health (`0x478649`; not raised by spell
  power). So one target at a time, 15 ticks out of every 16.

OpenPW uses the same rhythm and amounts. The player's last explicit target takes precedence while hurt and in range.
For automatic selection, `PwSpell` sorts eligible living allies by `CurePriority` (50, 75 or 100), then by
`ActorID` as an approximation of the original slot order. Stone, stun and Bubble pause Cure. The sound
plays at half volume and cannot overlap itself. Right-click the glowing Cure button to toggle automatic casting
(`PwSpellAutoCast`). Manual orders remain available with automatic casting off.

## Kill points (Demon)

The help file (Special Abilities): "Demons, who were conceived from evil, gain KP (Kill Points) by destroying living
creatures. KP are the source of strength in a Demon, and serve as HP and MP. Being damaged or casting spells will
reduce KP. … Any units killed, even friendly units, will replenish KP."

- KP is the unit's health; spells cost health (above).
- A kill gives the killer a quarter of the victim's full health, up to its own, when the killer's type has
  `.chr` 0x1f8 bit 0x20 (every Demon unit but the DeathEye and the Imp) and the victim's has 0x1f4 bit 0x10 (living:
  not machines, buildings or the raised zombies) (C, `FUN_004578a9`, called on the killing blow).
- Healing follows 0x1c8/0x1cc as for the others (C, `FUN_0046089a`): Demon units with 0x1cc = 1 don't heal over time
  and heal by eating meat.

In the mod (`PwKillPoints`, `PwLiving`, `PwSpell`): as above. Stone curse lasts 66 ticks (its stone counter, counted every
tick: D), raised by spell power; the spell levels of the help file (Kelpa Stone curse at level 2, Warlock Quake at 2)
count from 1, ours from 0. The raised zombies stay until killed: the only timed units in the original are the Fake
spell's illusions (unit flag 0x10 and a lifetime from Fake's 0x1ec, counted down every 32 ticks; C, `0x4792c2`,
`FUN_0046089a`).

## Music (`JW2_15`)

`JW2_15` holds 19 MP3s (128 kbps, 44.1 kHz). Most of the names are masked; the named ones are `01af01`,
`02af02`, `04elf01`, `05elf02`, `07ty01`, `08ty02`. `Pw.exe` plays them by entry number through Miles
(`mss32.dll`, `Mp3dec.asi`), or CD audio track number + 2 when the MP3 decoder is missing (C, `FUN_00403b90`,
`FUN_004621fa`). Races are numbered Primitive 0, Elf 1, Tyrano 2, Demon 3.

| Entry | Length | Played |
|---|---|---|
| 0 | 59 s | the menus and the start of the program (C, `0x403e22`, `0x46883c`, `0x46a158`) |
| 3 × race + 1, + 2 | 3-6 min | the battle: the two tracks of the player's race in turn, each time one ends (C, `FUN_00462150`) |
| 13 + race | 40-106 s | the start of a game and the race choice (C, `FUN_004665f0`) |
| 17 | 57 s | the score screen after a defeat (C, `FUN_00412230`, outcomes 1 and 3) |
| 4 × race + 3 | varies | the score screen after a victory (`0x412344`). Primitive uses 3, Elf 7, Tyrano 11 and Demon 15. |
| 6, 9, 12, 18 | 21-175 s | not played by the skirmish game; perhaps the campaign |

In the mod (`MusicPlaylist`, `PwRaceMusic`, `music/pw.yaml`): the installer writes them as `music/<name>.mp3`
(`AssetInstaller/Music.cs`). The menu plays track 0; a game plays the race's start tune and then its battle
tracks, and the victory or defeat tune at the end. The battle tracks and track 18 are in the music player; the
others are hidden. Observers hear the plain playlist. During a campaign briefing the player hears the race's
start tune and the map narration together. If the tune ends before the player dismisses the briefing, the
first battle track waits until the player continues. The victory cue plays before the ending narration.
Campaign victory silences new combat sounds and attack warnings while the story plays.
The current faction tune can finish under the victory cue or ending narration. The next track starts on the
score screen. In a stock Elf 01 run the opening tune finished just before the narration and the score screen
started track 7.

## Open

None of these affect the races' play:

- where petrification (Stone curse) ends, and Jump portal's landing place;
- `.chr` 0x2410;
- the two unused upgrade stat blocks.
