# Living units during campaign events (OPW-48m and OPW-48n)

## Why Deca lost the first Demon mission

D01 assigns Deca (Unit2) to team 2. Trigger 35 (display name Trigger 36)
uses condition 17 on this team and action 4 to end the mission in defeat.
The script used to count only actors on the map. Boarding the Phantom
removed Deca from the world, so the next survival check found an empty team.

The campaign now counts living passengers and hidden actors for conditions
17 and 18. Location checks still need an actor on the map. Killing Deca,
including a death inside a destroyed transport, still loses D01.

## How to read the original data

I checked the two local editions of `Jw2_06.trc` against the installed maps.
For each of the 48 missions, I matched active `P_SCRIP` records, prerequisite
triggers and team slots to `mission.lua`. I followed the active object list
from `JW2` through `OBC` and matched the slots to the actor classes in
`map.yaml`. Both editions agree on the 62 events below.

This table inventories physical records. The [act selector](../formats/campaign.md) routes
the E09 briefing to the E12 map and script. With that selector, players encounter scripts
with 34 hides and 26 returns in 26 missions. The E09 row below describes its unused script.

Static checks of the English and Russian executables give these addresses
at image base `0x400000`. The [campaign format](../formats/campaign.md)
describes the script records.

| Operation | Evidence in the original |
|---|---|
| Remove dead team members | The team scan at `0x404532` tests mask `0x04` at unit offset `+0xa0`. |
| Hide a living team | Action 23 at `0x406219` sets `0x80` and clears `0x01` at `+0xa0`. It clears `0x20` at `+0x58`. |
| Bring the team back | Action 22 at `0x406141` reverses these changes on the same slots. Neither handler changes position or health. |
| Exclude hidden units | Draw list `0x459635`, minimap `0x470639`, sight `0x4675f0`, selection `0x476251` and a collision check at `0x45cf48` skip units with `0x80` set. |
| Board and unload | Boarding at `0x45ee58` and `0x45efd7` changes the same presence bits. Unloading at `0x45ff64` reverses them. |

OpenPW previously ignored actions 22 and 23. The campaign now removes and
returns the same living actor at frame end. Only the script that hid an
actor can return it. A return skips dead actors and passengers. The last
request for an actor in a frame wins. Camera, sight and scripted orders can
address a speaker off the map, including D05's order before the reveal.
A hidden required unit still counts when checking for a wiped-out player.

## All 35 hides and 27 returns in 27 missions

P, E, T and D stand for Primitive, Elf, Tyrano and Demon. Unit numbers are
map slots. The numbers after # are **zero-based script indices**, in file
order. For example, D02 #7 runs at the start before #4, and P06 #24 runs
before #17. Each entry gives the condition that starts the chain and, if
applicable, the last prerequisite. A line ends on completion or interruption.
One original tick spans two simulation ticks in OpenPW. Victory here means
the victory trigger can run before the final objective completes.

| Mission | Placed units | Script events |
|---|---|---|
| P01 | primitive-chief 128 | #3 hide (victory, after line #2) |
| E01 | elf-angelelf 116 | #1 hide (start, after line #4 + 24 ticks) / #3 show (victory, after camera cut #2) |
| D01 | demon-phantom 103 | #2 hide (start) / #3 show (group 0 dead) |
| E02 | demon-devil 177 | #1 hide (start, after line #0) |
| E02 | elf-angelelf 176 | #2 hide (start) / #4 show (victory, after camera cut #3) |
| T02 | tyrano-tyranos 137 | #5 hide (start) / #7 show (victory, after camera cut #6) |
| D02 | demon-warlock 1 | #3 hide (member of group 0 enters area 0, after line #2) |
| D02 | demon-devil 45 | #4 show (member of group 0 enters area 0, after hide #3) / #7 hide (start) |
| E03 | elf-angelelf 175 | #9 hide (start) / #11 show (victory) |
| T03 | tyrano-tyranos 228 | #2 hide (start, after line #1) / #5 show (victory, after camera cut #4) |
| D03 | primitive-chief 244 | #0 hide (start) / #12 show (group 0 dead, after camera cut #11) / #14 hide (group 0 dead, after line #13) |
| P04 | primitive-chief 232 | #5 hide (start, after line #4) / #7 show (member of group 2 enters area 0) |
| T04 | tyrano-tyranos 231 | #3 hide (start, after line #2) / #5 show (victory, after camera cut #4) |
| D04 | demon-devil 163 | #3 hide (tick 32, after line #2) / #4 show (victory) |
| P05 | elf-angelelf 248 | #0 hide (start) / #8 show (victory, after camera cut #7) |
| P05 | primitive-chief 247 | #6 hide (member of group 2 enters area 0, after line #5) / #9 show (victory, after show #8) |
| E05 | primitive-knight 222, elf-whiteelf 221 | #6 hide (member of group 0 enters area 1) |
| E05 | elf-angelelf 223 | #10 hide (start) / #12 show (victory, after camera cut #11) |
| T05 | tyrano-tyranos 99 | #3 hide (start, after line #2) / #5 show (victory, after camera cut #4) |
| D05 | demon-devil 231 | #6 hide (tick 48, after line #5) / #10 show (group 1 dead, after camera cut #9) / #12 hide (group 1 dead, after line #11) |
| D05 | elf-blueelf 232, 233, 234, 235, 236 | #14 hide (start) / #15 show (group 1 dead) |
| P06 | elf-angelelf 227 | #17 show (victory, after line #16) / #24 hide (start) |
| P06 | primitive-chief 223 | #22 hide (member of group 0 enters area 0, after line #13) |
| T06 | tyrano-tyranos 341 | #3 hide (start, after line #2) / #8 show (victory, after camera cut #7) |
| D06 | demon-kingdemon 1 | #17 hide (group 3 dead, after line #16) |
| E07 | elf-angelelf 285 | #4 hide (start, after line #3) / #9 show (victory, after line #5) |
| P08 | primitive-chief 190 | #8 hide (group 1 dead, after line #7) / #13 show (counter reaches 3, after camera cut #12) |
| E08 | elf-angelelf 366 | #2 hide (start, after line #1) / #7 show (victory, after camera cut #6) |
| T08 | tyrano-tyranos 294 | #5 hide (start, after line #4) / #7 show (victory, after camera cut #6) |
| E09 | elf-angelelf 138 | #6 hide (start) / #8 show (victory, after camera cut #7) |
| T09 | tyrano-tyranos 122 | #2 hide (start, after line #1) / #4 show (victory, after camera cut #3) |
| E10 | elf-angelelf 343 | #1 hide (start, after line #0) / #3 show (victory, after camera cut #2) |
| T10 | tyrano-tyranos 570 | #1 hide (start, after line #0) / #4 show (victory, after camera cut #3) |

## Checks and limits

The automated maps `campaign-transport-test` and `campaign-triggers-test`
cover boarding during a hide, unloading, actual death, carrying a passenger
through a hide and return, location checks, same-frame requests, sight and
the last required unit on either side. The local coordinator also ran seven
seed-45 headless probes on copies of installed missions with their original
`mission.lua`. The probe supplied the conditions below where needed. Times
are observations in these OpenPW runs, not fixed times in the original.

| Mission | Setup and observation |
|---|---|
| D01 | The Phantom stayed hidden after the probe killed the Giant (34). It returned after the Powerman (24) also died. The probe moved the Phantom near Deca, who boarded at tick 36 and survived 20 ticks. Destroying the transport killed him and triggered defeat at tick 57. |
| D02 | The probe moved Stuma into area 0. After two lines Stuma left the map alive and Deca appeared by tick 424. |
| D03 | After the opening dialogue the probe cleared group 0. The chief appeared at tick 1010 and left alive at 1137 after his 127-tick line. |
| D05 | After the probe cleared group 1, all five Blue Elves appeared and moved on their earlier order. |
| E01 | The speaker left 24 ticks after line #4. After the probe eliminated the enemies, the same actor returned at the same position with 700 HP. |
| E05 | The Knight and White Elf followed the scripted order without help. Both left alive by tick 988 after a member entered area 1. |
| P08 | With all other human forces removed, the hidden chief still counted as alive. The probe cleared all three alien groups to bring him back. Without a way to kill those groups the player could be stuck. The original game's outcome in that extreme case remains unverified. |

Two synthetic probes also exposed limits. A melee hit prepared before
removal still landed while the attacker was off the map. Returning two
allied ground actors to the same cell left them overlapping until each
received a move order. Both reached separate destinations with full health.
The probes do not establish how the original handles these two cases.

[OPW-56](OPW-56-hidden-and-melee.md) followed the original handlers for these two cases.
The port now separates idle returning ground units from overlapping allies and preserves
the victim of a prepared direct hit through a scripted hide. The first frame still uses
the saved position.

The original checks were static. The probes did not compare rendered frames,
test old saves or play the campaigns to completion. The local verifier and
logs live under `.runtime/OPW-48n/` and `.runtime/OPW-48m/`. No original
game data is part of this report.
