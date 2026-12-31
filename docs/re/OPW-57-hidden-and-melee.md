# OPW-57. Returning units and melee pursuit

We continued [OPW-56](OPW-56-hidden-and-melee.md) on isolated Null maps.
W denotes an OpenRA world tick. One original update takes 2 W and one
pixel spans 32 world units. Addresses refer to the English executable
identified in OPW-56.

## Changing exits and landed aircraft

Two Devils used to stay together if the northwest exit closed after a
partial step and the southwest exit opened later. The next diagonal
step hit a blocked side before reaching the open corner. In
[`PwReturnSpacing`](../../OpenRA.Mods.Pw/Traits/PwReturnSpacing.cs)
the actor can now take the component that stays in its own cell while
the diagonal exit remains clear. We tested this in
[campaign-triggers-test](../../mods/pw/maps/campaign-triggers-test/test.lua).

In both languages the Phantom (slot 52) has movement class 3 at CHR
`+0x17c` and bounds `(-22,-20,47,31)` at `+0x370`. The original calls
`0x45d0c1` from `0x45d2b3`. The overlap search at `0x45ccac` separates
class 3 from ground units at `0x45cdfc` and `0x45ceb4`. An aircraft on
the ground still belongs to class 3.

Two idle Phantoms landed at the same point now move one pixel per axis
per original update until their rectangles stop overlapping. At a cell
boundary we check landing eligibility and transfer the reservation before
updating position. A blocked craft can turn along the boundary if the
step increases its distance from the other craft. An order interrupts
the separation. Ordinary combat pushes ignore the unarmed transport.

* [demon-test](../../mods/pw/maps/demon-test/test.lua) checks the original
  return point, the first displacement, the 47 or 31 pixel threshold,
  occupied cells and a later flight. The enclosed pair clears contact
  without entering a neighbour's cell.
* During development we tested 216 pairs, including 72 at map edges
  and corners. All 648 reservation checks and 30 Gargoyle controls passed.
* In four private copies of Demon 01 we compared 268 observations with
  OPW-56. All agreed, including boarding, flight and disembarkation.
  Deca and the single Phantom can still occupy the same point. The
  mission has no second Phantom. The paired landing and changing exit
  cases have no live original recording.

## Attack command on an owned combatant

In OPW-46i recording `4-group`, the driver pressed and released A at
1677 and 1678, then clicked at 1681. It sent no
modifier. The log cannot exclude a physical key held during capture.
All three actors are owner 0 Buildmen. At 1682 the two attackers had
state 30, target offset 12064 (slot 26 times 464) and point (1744,1734).
At 1691 the nearer worker had moved from (1712,1712) to (1715,1715),
the helper from x=1616 to 1666 and the victim had lost 10 of 100 HP.

We interpret this input as an explicit attack on a visible, armed,
owned ground unit. A followed by an unmodified left click can damage
that unit. The victim cannot attack itself. Context clicks and modified
ground commands retain their own handling. The
[input fixture](../../tools/tests/Opw41TargetFeedback/Program.cs)
checks the cursor, both orders, the click offset and a single group
confirmation. We ran both the default mode and `--own-mobile`.

For direct force attacks between friendly workers, the attacker uses
the clicked point within the victim's cell and begins contact pushes on
the first full walk frame. [combat-parity-test](../../mods/pw/maps/combat-parity-test/test.lua)
checks the hit at W19, positions at W20 and the later contact sequence.
The next command in the recording starts at 1711. All 180 samples from
1681 through 1710 agreed across two starting phases and seeds 1, 45
and 48. Giant and Insect rows 11, 14, 36 and 40 matched 444 samples
per ownership variant with the recorded subcell offsets.

## Pursuit on direct orders

For Powerman against Buildman, subtracting the attacker position from
the target position gives inclusive limits of [-33,39] pixels on X and
[-38,26] on Y (`0x457b43..0x457bf6`). Weapon range alone allowed a new
swing at a gap of 33 pixels to the south. We now check both limits
before each new swing by a foot attacker with rectangle data. A hit
prepared in contact still lands if the target steps away.

[combat-test](../../mods/pw/maps/combat-test/test.lua) exercises continuous
movement, a short turn, a detour, a delayed opening and a blocked target
with a repeated order. In the long chase the victim had walked 40 of
160 pixels at first damage. Both southern detours started the next swing
at offset (0,-17). A closed route cannot grant another swing. A new or
queued move can interrupt the wait. At `e46049d` a temporary interceptor
kept its previous reach. We have no live original trace of these pursuits.

In 28 private cases we hid or transferred an actor during an attack.
Hiding an attacker before preparation prevented the swing. Hiding it
after preparation allowed one hit. Changing the victim's owner invalidated
the hit. Changing the attacker's owner preserved an existing swing in
both the visible and hidden controls. Neighbours took no damage.

## Verification at `e46049d`

We built a private Release from the OPW-57 sources. SHA-256 of
`OpenRA.Mods.Pw.dll` was
`a6f826c04a85fcd80db7683807cdab6b31146d81dfd322629fb8237e97aa104d`.
All 30 English maps passed with seed 45. We repeated five maps on
English seeds 1 and 48 and Russian seed 45. Each language gave the
same final tick and sync hash at seed 45.

| Map | Checks | Final W | Sync hash |
|---|---:|---:|---:|
| campaign-triggers-test | 79 | 6866 | 1926515779 |
| demon-test | 49 | 920 | -1078687506 |
| combat-parity-test | 159 | 231 | 416071266 |
| combat-test | 394 | 1876 | 244976354 |
| spells-test | 349 | 1937 | 1093181476 |

In private instrumented copies we saved at W400 in the ring and W274
in the two landing cases. Reload caught up at W408 and W282. We found
no differences in the tick observations or the replay checksums.

| Case | Observations | Replay checksums | Final hash |
|---|---:|---:|---:|
| Changing exit | 6866/6866 | 2289/2289 | 1926515779 |
| Landed pair | 920/920 | 307/307 | -1078687506 |
| Flight order during separation | 920/920 | 307/307 | -1078399186 |

Both trait interface checks passed. The YAML check covered 109 maps
with zero warnings and zero errors. The build retained CS9107 in
`PwDevilArmament` and CA1050 in the CampaignRoutes hook.

Against OPW-56, 24 maps kept their final tick and hash. We changed
four test fixtures. Event announcements wait on wall time. In
wildlife-test a Powerman receives a direct order against the second
Stegosaurus. At W1220 it now steps seven pixels south in pursuit.
Omitting just the new foot pursuit restored the OPW-56 hash 1375935390
in place of 1123710274. Both runs passed 58 checks at W1413.

This build still exhibited three follow-up cases. A second hide after
crossing a landing cell boundary could interrupt separation. A Buildman
already in contact started preparation at W1 on stationary rows 0 and
24. The first independent auto-attack after a move could start 47 pixels
south of the attacker behind blockers.

## A second hide during separation

In [demon-test](../../mods/pw/maps/demon-test/test.lua) two landed Phantoms
overlapped after a return. At W427 they were 32 pixels apart in cells
(6,23) and (5,23). The script hid both and returned them in reverse
order. The old code only looked in the return cell. The pair stayed
32 pixels apart even though their 47-pixel rectangles still overlapped.

For an interrupted pair of idle aircraft we now remember the other
actor's ID and generation on both sides. On return we require reciprocal
identities, the same owner, landing eligibility and overlap. A flight
order interrupts separation. We tested captures, death, replacement
and ordinary adjacent landings in private copies. None restarted the
old separation. The installed campaign scripts have no paired Phantom
return. We use this case to exercise the landing and visibility code.

We also tested a copy of Primitive 04 with seed 48. We teleported the
Knight after the Chief disappeared, moved a transferred Unicorn near
the objective by teleport and issued a move to (21,11). The Chief
returned at W1527 at (22272,12192,0) with 600/600 HP. At W1596 the
Chief occupied (22,11) and the Unicorn occupied (21,11) with 200/200 HP.
All ten triggers ran once. The mission recorded a win at mission tick
994. During the ending a visible Mudman dealt 105 damage at W5923
and W5997, killing the Unicorn. We finished at W8603 with sync hash
`-864998765`. This run tested the trigger sequence with assisted movement.

## Timing a direct order from contact

We compared the first reload of the active weapon against the time from
mouse down to state 29 on all 16 stationary rows in [OPW-56](OPW-56-hidden-and-melee.md#direct-melee-orders).
In rows 0 and 24 a Buildman started preparation one W early when already
in contact with another Buildman or a House. With a ready weapon it now
starts at W2 and deals damage at W17, W75, W133 and W191. An immediate
repeat on the same actor generation preserves the first step. Waiting
or targeting another actor starts a new approach.

[combat-test](../../mods/pw/maps/combat-test/test.lua) checks all 16
preparation times and 47 hits. It also issues two orders at W0, then
one per W through W64. The first two hits must still occur at W17 and
W75. A separate case hides and returns the target during a queued wait.
The first hit after the queue callback now takes 16 W instead of 15 W.
The repeated orders and queue are port regression tests.

In a longer private comparison all 1,682 samples matched the recorded
displacements of both actors and the victim's HP. We used the recorded
Insect offsets in rows 36 and 40 and measured House displacement from
its starting point. We sampled from mouse down through original tick
110 at most. We stopped before a missing tick, an attacker leaving
states 29/30, a moving or dead victim, or a mobile victim leaving
state 1. All 61 changes in recorded HP agreed with damage events on
the port's sampling grid. For sample `i` at W = `2i` the event occurs
at W = `2i - 1`. The recording cannot locate an event within that
two-W window. The previous build differed at eight samples in rows
0 and 24.

## Autonomous attacks and holding position at `6d724b5`

In the original idle handler the calls at `0x45d56e` and `0x45d60b`
check contact through `0x457ac3` after the target search. The routine
rejects hidden targets (flag `0x80`) and checks the attack rectangles
at `0x457b43..0x457bf6`. With contact the idle handler selects state
4. Outside contact a unit that can move may enter state 3.

Outside campaigns, Powerman, Shield of Peace and Ranger now require
rectangle contact and weapon range for the first mobile target they
acquire on their own. In the blocked approach test the old Powerman
started two swings with a gap of (0,47) pixels after a move. It now
waits for the southwest exit to open and starts at (+32,-17).
With no path it checks for a better target at the retry interval
(30 W by default). In a private test it rejected a switch at W1719,
found a better target at W1749 and damaged it at W1763. The first
target took no damage. The normal ranking can still prefer a closer
blocked target. At this revision group replacements, temporary interceptors,
campaign scans, AttackMove and Hunt kept their previous rules.

For an idle defender or a unit holding position we filter out a
Buildman at (0,+32) before ranking the reachable one at (+32,-32).
ReturnFire needs an actual hit. Two aggressors striking in the same
W now elicit a response only against the one in contact, in either
order. If an aggressor enters contact after its hit, the defender
needs another hit to respond. Moving away after preparation still
allows one hit to land. We have no live original trace for these
autonomous attacks or the detours.

## Verification of interrupted returns and autonomous attacks

We built a fresh private Release. The SHA-256 of `OpenRA.Mods.Pw.dll` was
`c151cb948ade65c5dfdbc39e75da0f89a9bfcc44043bc7596bcb27181f020830`.
All 516 files in the source comparison matched. We passed 30/30 English
maps on seed 45 and 18/18 extra runs of the following six maps on
English seeds 1 and 48 and Russian seed 45. Both languages agreed at
seed 45. Both interface checks, the three input probes and the YAML
check (109 maps, no errors or warnings) passed. The build still reported
CS9107 and CA1050.

| Map | Checks | Final W | Sync hash at seed 45 |
|---|---:|---:|---:|
| campaign-triggers-test | 79 | 6866 | 1926515779 |
| combat-parity-test | 159 | 231 | 416071266 |
| combat-test | 428 | 1876 | -662011002 |
| crowd-test | 10 | 6002 | -796916737 |
| demon-test | 53 | 920 | 1856848001 |
| spells-test | 349 | 1937 | 1093181476 |

Against `e46049d`, 25 maps kept the same tick and hash. We changed
combat-test and demon-test. Event announcements use wall time. Removing
only the initial automatic target check restored the old hashes on
crowd-test and elf-test. In the crowd run we counted 16 checks outside
contact, starting at W279 for actors 33 and 30. The crowd metrics
agreed. In the elf run Ranger 37 approached Buildman 44 at (-32,+32)
at W63. Neither run selected a better target during the wait.

On seed 45 we saved demon-test at W428 with both Phantoms hidden and
an instrumented copy at W430 after the first return. Two reloads each
caught up at W435 and W438 respectively. The original run, both
reloads and solo replay matched through W920 in each case. Both
replays verified 307/307 checksums. The pair reached a gap of (47,14)
pixels. On seeds 1 and 48 the pair cleared vertically before the
second hide. Those seeds did not exercise the interrupted crossing.

For a separate save and replay test we copied the melee section of
combat-test into a private map and started it at original tick 10
instead of 800. We saved at W50 with a worker hidden and at W136 with
a blocked approach. The loads resumed at W57 and W144. All six runs
passed 208/208 checks at W240 with sync hash `-1509212751`. Each
comparison matched 240/240 observations and each replay verified
80/80 checksums.

The full combat-test map also tests player widgets. A W1630 save
resumed at W1638 with matching simulation samples through W1876, but
14 UI checks failed during catch-up on both builds. The game hides
`INGAME_ROOT` until loading finishes. In a private diagnostic build
that kept it visible all 428 checks passed. Solo playback of the
full map on both builds stopped at W13 with no `SELECTION_PANEL`.
Playback uses the observer layout. We left the interface checks
intact and do not count either full-map experiment as a pass.

## Interrupted groups and changes of target in v0.7.5-RU

When a script hides one of two overlapping Devils in adjacent cells,
the pair can resume separating after the return. A third ally can rejoin
if it belongs to the same interrupted group and keeps its identity,
generation, owner, position and idle state. We exercised 121 interruptions
on 32 seeds and checked 38 cases with a replacement for the third actor.

Powerman, Shield of Peace and Ranger now check the current mobile victim
for rectangle contact and weapon range. This covers temporary interceptors
on direct orders, as well as group replacements and attack-move outside
campaigns. We kept the campaign auto-target and hunting rules. In the
pond case a shield bearer strikes a hovering Warlock from the west bank.
The detour checks the centre of its destination cell so that passing
through contact does not end the approach on an unusable cell.

In crowd-test on seeds 1, 45 and 48 we sampled Powerman against Powerman
at the start of swings that caused damage. We counted 26 starts outside
contact in 1,360 hits before the change and none in 1,345 afterward.
The winning side changed on seed 1. These simulations test the contact
rule. We have no matched recording of the same fights in the original.

We passed 30 English test maps on seed 45 and repeated seven maps on
English seeds 1 and 48 and Russian seed 45. On seed 48 the grazer's
first flee attempt ended in the same cell. The old test reported a
failure before trying again. The revised fixture allows an idle retry
and still fails after four attempts without movement. Removing the flee
trait in a private copy produced that failure. Both languages finished
the corrected case at W4177 with sync hash `465609697`.

We checked the following private saves and solo replays on seed 45.
Each comparison matched through the final tick. The melee case isolates
the combat section from the player widgets described above.

| Case | Save W | Final W | Checksums per replay | Final sync hash |
|---|---|---:|---:|---:|
| Ground pair and trio | 936, 1288 | 6866 | 2289/2289 | -21239365 |
| Landed Phantoms | 428, 430 | 920 | 307/307 | 1287114 |
| Melee pursuit | 50, 136 | 258 | 86/86 | -1258591654 |
