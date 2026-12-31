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
queued move can interrupt the wait. A temporary interceptor keeps its
previous reach. We have no live original trace of these pursuits.

In 28 private cases we hid or transferred an actor during an attack.
Hiding an attacker before preparation prevented the swing. Hiding it
after preparation allowed one hit. Changing the victim's owner invalidated
the hit. Changing the attacker's owner preserved an existing swing in
both the visible and hidden controls. Neighbours took no damage.

## Verification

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
