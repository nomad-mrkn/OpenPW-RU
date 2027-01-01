# OPW-58. Scripted returns and melee contact in campaigns

We used the v0.7.5-RU source at `35d2cf3` as the baseline. The tests below
use OpenRA Null with private support directories and Russian game content.
EN and RU identify the interface language. W denotes a world tick. Two
world ticks correspond to one original update.

## Interrupted ground groups

In [campaign-triggers-test](../../mods/pw/maps/campaign-triggers-test/test.lua)
we returned two Devils before a third. At (14,74) the last unit stayed
overlapped. Reversing the order at (24,74) happened to work. A separate
case returned the third unit one tick before a step could bring it back
into contact. Checking contact only on the return tick missed that case.

The first fix retained the identity of the group that resumed. Hiding a
member again before the final return then broke both the three-unit and
four-unit cases on seeds 1, 2 and 45. In the four-unit probe, the last two
centres ended 17 pixels apart instead of the control's 45. Their horizontal
contact threshold is 43 pixels.

[Return spacing](../../OpenRA.Mods.Pw/Traits/PwReturnSpacing.cs) now keeps
the original IDs and generations while the returning subset shares the
same group. Each participant stores its own interruption position. A
replacement at the saved coordinates stays outside the old group. We
also checked a teleported sibling. Its position after the command did
not change during the separation.

The combined fixture passed on EN seeds 1 through 6, 45 and 48, and RU
seed 45. The fixture runs 116 fixed checks and one per observed delayed
return. Seeds 2 and 4 exercised six such returns, the others seven.

## Aircraft at different heights

[OPW-56](OPW-56-hidden-and-melee.md#air-and-ground-at-the-same-position)
documents the original class 3 contact test. OpenRA's flying actor ignores
lower aircraft during repulsion, and a hovering ally has no landing cell.
In [demon-test](../../mods/pw/maps/demon-test/test.lua), both return orders
left the AngelElf directly above the Phantom with a vertical offset of 16
world units and zero horizontal distance.

We move the idle hoverer by one pixel per original update while preserving
its altitude. The landed transport retains its reservation. This choice of
which unit moves is specific to the port. We have no matched recording of
this pair in the original. We found no such same-owner pair among the
initial units of the relevant missions in either Standard or HD. Demon 01
has a single Phantom. A ground unit and a landed transport still use
different movement classes. Native repulsion still handles two flyers.

Private controls on seeds 1, 45 and 48 covered simultaneous returns in
both orders, a different owner, a ground Devil, landing reservations and
interruptions by Hold and Move. All 186 checks passed. Another 39 checks
covered hiding or removing a flyer after the first step. Both transports
retained one reservation apiece. The returning AngelElf finished 35
pixels east of its transport.

## Stationary melee in missions

The [earlier analysis](OPW-57-hidden-and-melee.md) traced the contact
check before preparation. We found no evidence of a mission exception.
In an isolated fixture we toggled only the world trait `PwBriefing`.
With it enabled, a Powerman could hit a worker 32 pixels south despite
a six-pixel gap. Defend and Hold missed the reachable worker to the
northeast. In Return Fire the first, unreachable attacker could block a
response to a second attacker on the same tick.

We removed the mission exclusion from `StationaryReach`. On seeds 1, 45
and 48, mission checks improved from 6/30 to 30/30. The control passed
30/30 on both builds. Another 144 directional checks covered Powerman,
Shield of Peace and Ranger under Hold. We did not record a live original
Powerman encounter under Hold.

We also tested a target hidden before preparation, after preparation and
one world tick before impact. The 1,026 checks included hiding both actors
and putting a replacement in the target's cell. A prepared hit still
damaged the original once. Hiding the target before preparation prevented
the hit. On return, Hold and Defend reacquired the target. Return Fire
waited for a fresh attack. These checks cover existing C09 behaviour.
The return fixes above address C08.

## Pursuit in missions

In a second comparison we used the pursuit, interception and target
replacement cases from [combat-test](../../mods/pw/maps/combat-test/test.lua).
The control passed 56 checks. With `PwBriefing` present, 13 of 58 failed
on seed 45. Extra swings produce extra checks. In particular, Powerman
started attacks across a blocked approach at gaps of 47 and 48 pixels.
On switching workers he started a swing at 32 pixels south. The southern
limit for this pair is 26 pixels.

We removed the campaign exception when choosing `FootAttack` in
[MeleeAttack](../../OpenRA.Mods.Pw/Activities/MeleeAttack.cs). We kept
the initial campaign target selection. A blocked attacker can rescan
for a better target. The attacker checks contact with the current victim
before starting a swing. On seeds 1, 45 and 48, both configurations
passed 56 checks each. In the permanent campaign fixture, automatic
pursuit and attack-move both closed the gap to 25 pixels on seed 45.
The change preserves hunting and the timing of prepared hits.

## Orders behind an automatic attack

We placed a Ranger two cells from a Buildman and filled all eight
adjacent cells around the Buildman with neutral units. On seeds 45 and
48 the Ranger acquired the worker, then ignored a move queued at mission
tick 15. The test checks arrival at tick 85, before the script removes
the target at tick 90. A private test with Shield of Peace and Ranger
failed four of 26 checks, then passed all 26 after the first fix.

Checking for a literal `Move` missed three cases. A Lua callback before
the move stalled in both seeds. A queued attack-move waited until W181
to start. An off-centre Buildman attacking a surrounded Powerman had an
`AlignStart` step before the move and stayed at (30,50) through mission
tick 165. Lua's direct `Move` skips that alignment. We reproduced the
worker case by passing a queued order to the order handlers without
simulating keyboard input.

An independent automatic attack now yields to the next activity when
it finds neither a free attack position nor another target it can fight.
We keep the source of each attack so an explicit order or an attack
inside attack-move can wait for an opening. The callback ran once and
the Buildman reached (35,44) by tick 85. The queued attack-move took
control at W34 and waited for the same target. The direct attack waited
until W181 to start moving. These are port queue rules. We have no
matched original recording of this scenario.

### A free cell inside a closed ring

We then placed a second worker inside a five-by-five ring of stationary
neutral units. The eight cells next to this worker were free. The Ranger
treated the worker as reachable but could not cross the ring. On the
build at `9216cab` we counted 603 distinct walk activities under the same
attack through W1220. The Ranger still had a queued move at mission tick
600. Neither worker lost any health.

For an independent automatic attack with a queued action, we now check
the path to free attack cells for out-of-range fallback candidates.
At this revision we skip that check for the primary target. We ignore moving units
on the route and continue searching in distance and actor ID order
if a stationary unit blocks the only entrance. This extra path search
does not run for each idle scan or direct attack.

In the closed case we counted eight walks before the order and none
after it. The Ranger switched to the move at W32. Opening one cell in
the ring preserved the first hit at mission tick 26 and the W1220 hash
`581591984` on both builds. A private third case added another worker
farther away with an open approach. On EN seeds 1, 45 and 48 the Ranger
left the first two workers at 100 health each, reduced the third to 40
by W170 and reached the queued destination by W320.

## Campaign controls

We compared seed 45 with and without the moving pursuit change in
`d6f3a6e`. Without player orders, Primitive 01 and Elf 03 ended in defeat
at W4964 and W4986 on both builds. Elf 10 and Demon 01 matched through
the W6000 limit without an outcome.

Primitive 09 ended in defeat at W4688 (hash `1774207192`) before the
change and W4814 (hash `-215510112`) after it. The same six units died
in the same order. Trigger 20 checked team 4's remaining strength.
We have no original recording to establish the expected defeat tick.

The historical `Elf09Melee` probe expects a specific engagement near
W4170. Both builds reached W6000 with hash `-619452752` without that
engagement. The [campaign selector](../formats/campaign.md) loads the
Elf 12 map after the Elf 09 briefing. Its actors differ from the old
fixture. We also tried the archived Elf 09 map with current content.
Both changes of target there involved a living first target.

The [isolated observer mode](../../tools/tests/Elf09Melee/README.md)
reproduces the required sequence under one attack. By W11 the first victim
was gone. At W18 the attack still referenced it. At W19 the Ranger selected a surrounded replacement
and approached an accessible worker. The same approach continued at W20.
At W100 only the accessible worker had taken damage. In a negative
control we shifted both workers' IDs. Lua still reported success but
the observer rejected the run. The historical mode still rejects the
current map.

## Saves, replays and interface checks

We compared uninterrupted and resumed runs on seed 45. The first table
covers intermediate builds before adding the two pursuit cases. Each
row reports the request tick, the first resumed tick and the checksums
per solo replay.

| Map | Requested W | Resumed W | Final W | Checksums | Final hash |
|---|---|---|---:|---:|---:|
| campaign-triggers-test | 3236, 3239 | 3243, 3246 | 6866 | 2288/2288 | 244010694 |
| demon-test | 581, 589, 600 | 588, 597, 606 | 920 | 306/306 | -507003541 |
| combat-test | 30, 1630 | 36, 1638 | 1876 | 624/624 | 1338983924 |

The second campaign save request falls between the second hide at W3238
and the return at W3240. The first Demon load resumes before the mixed
return at W590. Each comparison matched at every sampled tick.

The development engine lacked five patches already listed in the
v0.7.5-RU installers. On that engine, a passing test ending in defeat
failed solo verification despite matching every checksum. We applied
the two campaign menu patches and the three solo replay patches to a
private engine copy and rebuilt it. The transport replay passed with
21/21 orders and 20/20 checksums at W62. A copy with a false victory
still failed. The transport save at W24 resumed at W30 with Deca aboard.

On the patched engine with the pursuit fix, the campaign fixture passed
129 checks on EN seeds 1, 45 and 48 and RU seed 45. Both languages
finished seed 45 at W6866 with hash `-1826277661`. The W3239 save
resumed at W3246 and matched all 6,866 observations. Solo replay verified
2,289 orders and 2,289 checksums. The earlier Demon and Combat recordings
also passed on this build with the hashes in the table.

The full combat map performs 469 checks. Replay and late save catch-up
omit 14 player-interface checks while keeping the simulated orders and
their effects. The early load performs 456 checks, including the H hotkey
after resuming. The private probe had to click Resume to close the menu.
Unpausing the simulation alone left the menu consuming the key.

We also tested a mouse press followed by Enter and a release over Continue.
The release no longer skips the next briefing page. A drag within one page
still works. The briefing hook passed the first mission of each faction
in both interface languages. We corrected the HUD test's placement and
message assertions at 800×600, 1280×720 and 1920×1080 in both languages.
The HUD layout itself did not change.

## Verification at `9216cab`

We used the private development engine with all 26 development patches.
The mod DLL SHA-256 was
`19e53ca3df1390985ab9510b6d981c588eeaa26f02dc484d6317422a758cb33f`.
All 30 test maps passed on EN seed 45. The YAML check covered 109 maps
with zero errors or warnings. Both interface checks passed. The separate
pursuit comparison passed 336 checks across both configurations.

The expanded campaign fixture passed 133 checks on EN seeds 1 and 45
and RU seed 45, and 132 on EN seed 48. The number of delayed returns
varies by seed. Both languages finished seed 45 at W6866 with hash
`-26070016`. The previous build reached the same final hash on this
seed while failing the callback at tick 85. The intermediate assertion
is necessary.

We requested saves at W30 and W3239. The runs resumed at W36 and W3246
respectively. Each matched all 6,866 observations. Each solo replay
verified 2,289 of 2,289 orders and 2,289 of 2,289 checksums.

## Verification at `702a764`

The mod DLL SHA-256 was
`798e2496c9b5ae40df0673d02637ddd8fe92b96dfe7eff25c2f0290a44f771a8`.
All 201 C# source files matched the private build. All 30 test maps
passed. The pursuit matrix passed 336 checks. The interface checks
and the YAML check of 109 maps reported no issues.

After adding checks for acquisition and arrival to the ring cases,
the campaign fixture passed 138 checks on EN seeds 1 and 48 and 137
on seed 45 in both languages. Both seed 45 runs finished at W6866
with hash `1301469355`.

We saved at W30 and W3239 and resumed at W36 and W3246. Both runs
matched all 6,866 observations. Both solo replays verified 2,289 orders
and 2,289 checksums each. All six runs passed 137 checks.

On seed 45 we repeated two campaign controls. In Tyrano 01 (RU) we
issued 16 move orders and won at mission tick 839 after 15 triggers.
The run ended at W8293 with hash `-1300121165`. In Primitive 09 (EN)
we issued no orders and lost at mission tick 2407 after 12 triggers.
The result matched the pursuit build at W4814 with hash `-215510112`.

## Missing or busy neighbours at `f5dd49f`

We mirrored the replacement at (34,74) to (44,74). The middle Devil
had saved the right Devil as its partner. When that partner stayed
hidden, the left and middle Devils remained in contact on seeds 1, 45
and 48. The replacement in the right cell kept its own identity.

The first fix still failed if the saved partner was present but busy.
We isolated this case at (5,74) after a trace revealed another group
at our first test location. Both outer Devils returned first. We gave
the right Devil a move order before returning the middle one. On seeds
1 and 45 the right Devil reached its destination, but the idle pair
failed to separate.

We now prefer the saved partner among eligible members of the interrupted
group. If that partner is unavailable, an idle neighbour in contact can
resume the separation with the returning unit. In two mirrored controls
with both neighbours idle, we observed the saved partner on the right
and left respectively at W1869. Both groups were clear by W2200.
Private checks on seeds 1, 2 and 45 also covered removing the third
member before the return, with and without a replacement. A different
unit in a neighbouring cell can still overlap the middle Devil. It
does not join the old group. We have no matching original recording.

We tested the private build with mod DLL SHA-256
`70672cd543346a6926dc5b6642f1426148eacfa57062d2f7c9f2ae573a8a513d`.
All 30 test maps passed. Both interface checks passed and the YAML check
reported no warnings or errors across 109 maps. The campaign fixture
passed 144 checks on EN seeds 5 and 6, and 145 on EN seeds 1 to 4, 45
and 48 and RU seed 45. Both languages finished seed 45 at W6866 with
hash `-425584239`. We saved at W1865 between the hide and the returns.
The run resumed at W1872 and matched all 6,866 observations. Solo replay
verified all 2,289 orders and 2,289 checksums.

## Recovery and pursuit

We checked the OPW-46i receipt listed in [OPW-56](OPW-56-hidden-and-melee.md)
and its tick and event logs. The driver used A on friendly actors.
The following times are original ticks. W denotes OpenRA world ticks.

| Recording | First attack state 29 | Hits before pursuit | State 30 | First step | Next hit |
| --- | ---: | --- | ---: | --- | ---: |
| pilot 51 | 1634 | 1639, 1669, 1699 | 1724 | 1725, east 7 px | 1759 |
| pilot 54 | 1658 | 1663, 1693 | 1718 | 1719, east 7 px | 1740 |
| motion 3-cross0 | 552 | 560 | 581 | 582, west 5 px | 598 |

Both pilot targets started moving at 1711. In row 54 the Powerman kept
the same target through a second pursuit at 1765 and a lethal hit at
1797. The first follow-up hits in 51 and 54 landed at offsets (58,-9)
and (59,-40). These are impact positions. They do not establish a
larger range for starting a swing.

We reproduced the early departure using hostile direct orders. In
`combat-test` we moved each pilot target toward a nearby cell. The
Powermen took their first steps at W174 and W120 after the orders.
After the fix they stepped seven pixels east at W185 and W127. The
later paths differ from the recording. The hostile 3-cross0 control
matches both positions and target HP at all 51 samples from 548 to 598.
The initial approach took three steps north. Before the fix preparation
began at W33 instead of W8 and the first impact at W48 instead of W23.

The direct attack waits for the end of a cycle that it started. The
actor can still accept a new move order. The engine handles loss of
visibility before the recovery check and may move toward the last
known position. We have no matching fog recording.

On DLL `6d08faacc7c534eaeeac948b5200c6b4156f68a9d6dc2ab6021393d31e8082a4`
all 30 maps passed. Both interface checks and YAML checks on 109 maps
passed. EN seeds 1, 45 and 48 and RU seed 45 passed 484 combat checks
each. Saves at W1718, W1735 and W1766 resumed at W1725, W1743 and
W1773. Each run matched 1,876 observations and verified 626 orders and
626 checksums. Reloads and replays skipped 14 interface checks.

## Returning part of a square

Four Devils returned to one cell and then moved into a two-by-two square.
We hid A, B, C and D in sequence and returned only A and B. They still
overlapped by 11 pixels after 1,000 original ticks. Reversing the hide
order cleared the pair. The previous code lost members as the first
actors left the group. At `bc45121` we save the full membership before
detaching the first actor and still prefer a mutual pair.

We counted overlaps even when the private test reported success.
Before the change 18 of 36 immediate and 24 of 36 delayed cases retained
an overlap. After the change both counts were zero. We have no original
recording of this square. The permanent campaign test checks both orders.

## A worker crossing the clicked position

The OPW-46i driver ordered a Buildman to attack a worker owned by the
same player. The click was ten pixels above the target's centre. The
target had already walked west for 20 original ticks. We kept the hostile
control and added both friendly orders to `combat-test`. On `6d08faac`
both friendly approaches diverged at W4. Times below count from the order.

| Recording | Old preparation / hit (W) | New preparation / hit (W) | Original samples matched |
| --- | --- | --- | --- |
| motion 3-cross0 | 33 / 48 | 8 / 23 | 51/51, ticks 548 to 598 |
| diagonal 6-cross0 | 44 / 59 | 42 / 57 | 71/71, ticks 168 to 238 |

In the diagonal case the attacker took ten steps northwest of three
pixels on each axis, two north of five pixels and eight west of five
pixels. It stopped at (1466,1400). The approach now turns on the
original cell boundaries and updates its destination before stepping
past the click. Occupancy checks still use the OpenRA grid.

On seeds 1, 45 and 48 we compared both positions and target HP against
the tick logs using the hashes in the OPW-46i receipt (SHA-256
`4a72313ef1bfb67dd77b97d8c2018d535fcf3951580f0f9be2f29593937928cf`).
The diagonal comparison includes 20 samples before the order. The
permanent tests compare 51 samples from the order in both cases.
The diagonal recording does not cover an order against an enemy.
Separate checks covered hiding or killing the target and replacing
the attack with Move. With one obstacle the attacker found a detour.
With a complete ring raised during the approach the order ended at W33.
Opening the ring at W70 required a fresh order. We lack a matching
recording for this obstruction.

We also repeated pilot 51 and 54 with friendly targets on `6d08faac`.
The first pursuit steps matched the hostile controls at W185 and W127.
The later paths remain unverified against equivalent movement orders.

## Combined checks

On DLL `400ed830153ec24aea49bd33f054f7f962c4d6377168e5fd6768ed64266ff7c0`
we passed 30 test maps, both interface checks and YAML checks on 109 maps.
EN seeds 1, 45 and 48 and RU seed 45 passed 488 combat and 147 campaign
trigger checks each. Both languages passed 159 combat parity checks on
seed 45. We compared save and load observations and verified solo replays.

| Map | Save W | Resume W | Matching observations per run | Verified checksums per replay | Final hash |
| --- | --- | --- | ---: | ---: | ---: |
| combat-test | 1700, 1718, 1766 | 1707, 1725, 1773 | 1876/1876 | 626/626 | -1816634316 |
| campaign-triggers-test | 3233 | 3240 | 6866/6866 | 2289/2289 | -1397837124 |

The W3233 save falls between the hide at W3232 and returns at W3236.
Combat reloads and replays ran 474 checks, skipping 14 interface checks.
On both interfaces Tyrano 01 won at W8293 with the same 16 orders and
15 trigger events. Primitive 09 lost at W4814 without orders and matched
all 12 events from the previous pursuit build.

## Pursuit after a forced strike

We replayed the exact movement orders from OPW-46i pilot 51 and 54.
Both workers moved at tick 1710, by (351, -65) and (225, -83) pixels.
The pursuit goals in the recording include the worker's step on ticks
1718, 1724, 1731, 1738 and 1748. We created the worker first to reproduce
that update order. On DLL `400ed830` the first differences occurred at
1733 and 1728 respectively. In 51 the worker survived tick 1759.

The old approach abandoned the walk when the target moved out of reach
of the initial goal. The cell path then moved the attacker back towards
a cell centre. For a forced strike against a worker of the same owner,
the foot attacker now starts a full walk frame after recovery and turns
at the last useful step towards each goal. The swing in 54 starts at
offset (38, -34) on tick 1735. The attack rectangles meet there, outside
the 48-pixel radius. Only the check at the end of this pursuit can use
that contact to start the next swing. The normal weapon radius is unchanged.

On DLL `8daa03adb9d954fa91d7584e35603f5a347723cc430753073a99999b64852999`
we compared both positions, HP and the attack cycle against the same
receipt as 6-cross0. We used reload as a proxy for state 29 while both
actors were alive.

| Pilot | Samples | Original ticks | Next swing | Hit |
| --- | ---: | --- | ---: | ---: |
| 51 | 127/127 | 1632–1758 | 1754 | 1759, lethal |
| 54 | 93/93 | 1655–1747 | 1735 | 1740, 25 HP left |

The isolated pair in 54 omits the neighbours pushing the worker from
1748 onward. With the attacker updating first, the paths diverged at
1737 and 1730 and the hits came four ticks and one tick early. We have
no original trace with that update order. In a separate six-against-one
enemy pursuit, the old and new builds both finished with hash -6322882.
Both actor orders passed 55 checks each covering interruption, hiding,
death and obstacles.

All 30 test maps passed. Both interface checks and YAML checks on 109
maps passed. Combat passed 493 checks on EN seeds 1, 45 and 48 and RU
seed 45. Saves during 54 and 51 at W1752 and W1798 resumed at W1758 and
W1806. Each matched 1876 observations and 626 replay checksums. Loads and
replays skipped 14 UI checks. The final hash was 765045932 on seed 45.
In EN and RU, T01 and P09 reproduced the outcomes and hashes above.

## Primitive 08 and the chief's last strike

We isolated Unit190 and Unit128 on a copy of Primitive 08. With an
attack order at W1800, trigger 8 hid the chief at W1808. The old script
declared defeat on mission tick 905 before the hit killed the last
alien later in W1810. No projectile existed when the script checked.

The defeat check now uses the existing strike deadline on a living
hidden attacker owned by the player. This leaves the damage timing
unchanged. The mission checks the three alien teams before deciding
whether to end the game. We have no original recording for this setup.

On DLL `17de314a`, six lethal cases returned the chief, including a
two-hit case. The latest successful order at W1807 hit at W1817.
Triggers 11 through 13 ran on mission tick 909 and the chief was visible
at W1820. A W1808 order and no order both produced defeat on tick 905.
A surviving alien with 125 HP produced defeat on tick 909.

Both new cases in `tools/tests/p08_last_shot.py` lost on tick 905
with the old script. With the fix, the lethal case won on tick 1502
and the nonlethal case lost on tick 909 after the hit. The four
existing checks for stranded units, arrows and cargo also passed.

Saving at W1809 and resuming at W1815 matched all 1820 observations.
The replay matched 607/607 checksums and ended at hash 1759770229.
All 30 English test maps and four Russian runs passed. The event
announcements test waits ten seconds of wall time. Its 38 checks passed
with a different final world tick. The other 29 English runs matched
the preceding build's final ticks and hashes.
