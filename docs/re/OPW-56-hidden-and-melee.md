# OPW-56. Scripted returns, prepared hits and melee contact

[OPW-57](OPW-57-hidden-and-melee.md) continues the tests with changing exits,
landed Phantoms, group orders and moving targets.

This follow-up to [OPW-48n](OPW-48n-campaign-events.md) and
[OPW-49](OPW-49-integration.md) covers C08, C09 and the stationary direct
orders from the melee recordings. We used two OpenRA world ticks (W) per
original tick and 32 world units per pixel. Addresses below refer to the
English executable at image base `0x400000`.

## C08. Returning to an occupied position

Action 22 restores the saved position (`0x406141..0x40620f`). In the old
port two idle Devils shared `(8704,8704,0)` from W27 through W577. An
explicit move let each leave. The missing step was separation after return.

We followed the original update at `0x45d230`. It checks strict overlap
of the CHR rectangles at `+0x370` (`0x45ccac`) and nudges a neighbour of
an active unit by one pixel (`0x45cf94`). The idle handler at `0x45d4cb`
checks `(counter & 31) == 0` and calls `0x45cf11`. States 72 and 73 turn
and walk away (`0x45f3a5`, `0x45f40f`). A Devil has bounds
`(-18,-18,43,41)`, 49 idle frames and 16 walk frames. The step is six
pixels on an axis or four on each diagonal component. A model of two
Devils on free ground covered 49 × 49 × 8 combinations of idle phase and
direction. The first displacement occurred on ticks 1 through 32 and the
rectangles cleared on ticks 5 through 37. These are model results. We
have no live original trace for this collision.

The [physical inventory](OPW-48n-campaign-events.md) has 35 hides and
27 returns in 27 missions, covering 31 returning slots. The [act
selector](../formats/campaign.md) routes E09 to E12 and skips E09's
AngelElf. The reachable scripts have 34 hides and 26 returns in 26
missions. Of 30 returning slots, nine AngelElves and one Phantom fly.
The 20 ground slots form 16 groups in 15 missions.

| Returning unit | CHR slot | Ground slots | Idle frames | Walk steps |
|---|---:|---:|---:|---|
| Tyranos | 44 | 8 | 16 | Directional `PwGroundStride` sequences |
| BlueElf | 20 | 5 | 51 | Symmetric CHR sequences |
| Chief | 9 | 4 | 61 | Symmetric CHR sequences |
| Devil | 58 | 3 | 49 | Constant CHR steps |

[`PwHiddenActors`](../../OpenRA.Mods.Pw/Traits/World/PwHiddenActors.cs)
adds the actor at its saved coordinates. [`PwContactPush.OnReturn`](../../OpenRA.Mods.Pw/Traits/PwReturnSpacing.cs)
groups overlapping idle ground units of the same owner in that cell.
An active order, Hold, removal, or loss of mobility interrupts separation.
The group checks terrain height, passability and free subcells. With
coincident centres it draws a direction from the shared random stream.
It can try other axes without another draw in that search. It retries
when all exits are blocked. A later retry can consume another draw.

This is an adaptation to OpenRA occupancy. We have no original reference
for direction choice in a ring of blockers. The returner needs walk data.
A synthetic returning Mudman lacks these steps and stayed in place in
four controls. No reachable campaign returns a Mudman.

### Air and ground at the same position

In both editions the movement class at CHR `+0x17c` is 3 for AngelElf
(27) and Phantom (52), and 0 for Devil (58). The original dispatch at
`0x45d2b3` sends class 3 to `0x45d0c1`. The overlap search uses the
class table at `0x45cd30`. The ground branch skips class 3 at `0x45cdfc`
and the air branch accepts only class 3 at `0x45ceb4`. Neither branch
uses the altitude of the other unit. We kept the two groups separate.

In the port, two airborne AngelElves and two flying Phantoms separated
within two world ticks of returning to a shared centre. Two idle Phantoms
on the ground still shared a centre at all samples from W251 to W801.
These observations use position and targeting logs from synthetic tests.
The original air routine has a contact step, but we have no live trace
for a landed pair. Of the 26 reachable scripts with visibility commands,
only Demon 01 returns an aircraft with `IdleBehavior: Land`. That mission
has one Phantom and forbids training another.

## C09. A hit prepared before a scripted hide

The original hide and show handlers (`0x4062a2..0x4062e4` and
`0x4061ca..0x40620c`) change flags at `+0xa0` and `+0x58`. They leave
prepared attacks intact. The damage paths at `0x457cb4` and `0x4773e5`
check death (bit `0x04`) and ignore the script hide bit (`0x80`). Skeleton
Arrow (28) and Apocalypse (34) reach direct damage at `0x457d4b`.

* An attacker hidden before preparation cannot start that attack. An
  attacker hidden after preparation finishes the hit. Nine prior control
  traces, including the unoccupied return, still match. With preparation
  at W13 and the attacker absent at W14, Apocalypse dealt 115 HP at W47
  and Skeleton Arrow dealt 1 HP at W32, as in their visible controls.
* A living hidden victim used to lose the hit. A terrain impact could
  instead hurt the actor now standing there. Direct instant and tracking
  hits now retain the original victim's identity and generation. A dead
  actor, a passenger, or a captured actor with a new generation cannot
  receive the hidden hit. A second shot cannot kill a replacement.
* Direct PoisonSpit and DilophosaurusSpit keep the stun on the victim.
  The Devil's aim offset of `(+3,-27)` pixels previously put the northern
  neighbour inside the eight-pixel terrain radius. Venom Arrow keeps its
  area effect. We retained the port's 20 W poison duration. The original
  stun mechanism remains unverified.
* Bubble Shot (39) checks death at `0x477025` and uses twice the damage
  for the timer at `0x477068..0x477076`. A hidden victim returns trapped
  with unchanged HP.

## Direct melee orders

The original checks inclusive contact between the doubled attacker
rectangle and the normal target rectangle (`0x457b43..0x457bf6`).
Both editions of `Jw2_09.trc` give House (98) `(-5,-5,74,44)` at
`+0x370`, relative to the top-left footprint corner. Its bottom is
39 pixels below that corner. Buildman (0) has `(-7,-2,20,16)` and
Powerman (1) has `(-10,-12,26,24)`. In a port-only boundary check
Buildman stood still at y=43 and took a step at y=44, as predicted
by the CHR geometry.

The House keeps its normal footprint search and weapon range. For the
final approach from an adjacent position the attacker faces the closest
footprint cell and checks the rectangle. A directly ordered Powerman may
also need a step inside normal weapon range. A temporary enemy intercepting
a blocked order keeps the old range check. Applying the extra step to the
interceptor displaced a worker by 15 pixels in the regression test.

The start column gives the attacker's cell offset from the target anchor.
Travel is signed displacement in pixels before the first hit. Positive
coordinates point right and down. The HP column gives loss per hit.

| Row | Attacker | Target | Start | Travel | HP | Recorded hits |
|---:|---|---|---|---|---:|---:|
| 0 | Buildman | Buildman | -1,0 | 0,0 | 10 | 3 |
| 2 | Buildman | Buildman | 1,0 | -5,0 | 10 | 3 |
| 3 | Buildman | Buildman | 0,1 | 0,-15 | 10 | 3 |
| 4 | Buildman | Buildman | -1,-1 | 3,3 | 10 | 3 |
| 6 | Buildman | Buildman | 1,1 | -15,-15 | 10 | 3 |
| 11 | Buildman | Giant | 0,1 | 0,-10 | 5 | 3 |
| 14 | Buildman | Giant | 1,1 | -9,-9 | 5 | 3 |
| 24 | Buildman | House | -1,0 | 0,0 | 10 | 3 |
| 27 | Buildman | House | 0,1 | 0,-5 | 10 | 3 |
| 30 | Buildman | House | 2,1 | -6,-6 | 10 | 3 |
| 31 | Buildman | House | -1,1 | 6,-6 | 10 | 3 |
| 32 | Buildman | House | 1,1 | 0,-5 | 10 | 3 |
| 36 | Buildman | Insect | 1,0 | -10,0 | 10 | 3 |
| 40 | Buildman | Insect | 1,1 | -18,-18 | 10 | 3 |
| 51 | Powerman | Buildman | 0,-1 | 0,7 | 25 | 3 |
| 54 | Powerman | Buildman | -1,-1 | 8,8 | 25 | 2 |

We compared entry into state 29 with the start of attack preparation in
the port. The 14 moving attackers start preparation 2 W after the last
step. Rows 0 and 24 start on the first update after the order. The
target in row 54 moves after the second hit. All 16 displacements and
47 comparable hits agree during the stationary phase. With the target
held still the port landed another hit. In the original the attacker
pursued the moving target before landing that hit. See the
[moving target checks](OPW-58-return-and-contact.md#recovery-and-pursuit).

| Base unit | CHR step at +0x247c | First loss in original ticks | FireDelay in W, old to new | Raw W from preparation | Repeat in W |
|---|---:|---:|---:|---:|---:|
| Buildman | 7 | 8 | 14 to 16 | 15 | 58 |
| Powerman | 4 | 5 | 8 to 10 | 9 | 60 |

OpenRA counts the preparation update as the first delay tick. Sampling
every 2 W from preparation gives the recorded 8 and 5 original ticks.
The recordings cannot resolve a one-W difference. Restoring 14 and 8
failed exactly the 16 first-hit checks. Shield of Peace retains its
8 W FireDelay and inherits the final approach check. None of the 16
recordings covers that form.
Seven longer approaches to a House retained the previous port traces.
We lack matching original runs for those starts, moving targets and
group orders.

## Verification

We built Release in a private copy, used Null with isolated support
directories and ran all 30 test maps with English content and seed 45.
All passed. We repeated the four maps below with English seeds 1 and 48
and Russian content and UI on seed 45. At seed 45 both languages gave
the same final ticks and hashes.

| Map | Checks | Final W | Sync hash at seed 45 |
|---|---:|---:|---:|
| [campaign-triggers-test](../../mods/pw/maps/campaign-triggers-test/test.lua) | 75 | 6866 | 965934260 |
| [combat-parity-test](../../mods/pw/maps/combat-parity-test/test.lua) | 133 | 231 | 1529613816 |
| [combat-test](../../mods/pw/maps/combat-test/test.lua) | 361 | 1876 | -1307266227 |
| [spells-test](../../mods/pw/maps/spells-test/test.lua) | 349 | 1937 | 1093181476 |

Additional private checks covered 48 trios, 48 single-exit pairs, 48
delayed openings and eight changes of exit. We also tested mixed pairs
in the field and at the map edge. In the C08 save and replay probe all
41 events agreed and all 100 sampled world states after reload matched
through W181. We recorded and replayed a closed ring, a ring that opened
and a Hold order. Each replay matched 241 of 241 checksums. Each reload
from W210 matched all 511 states from W211 through W721. Only the open
ring allowed the pair to separate.

We tested four private copies of Demon 01 with the original mission ID
and confirmed the `deca` and `a-tamantar` conditions. We moved Deca
(`Unit2`) to cell (38,6) and killed `Unit34` and `Unit24` to fire the
normal return trigger. Deca and the empty Phantom (`Unit103`) shared
`(39424,6656,0)` at each sample from W1352 to W1751 without orders.
In separate runs Deca walked to (36,8), the Phantom flew to (45,10),
and Deca boarded the Phantom and disembarked at (37,5). The two
[selection rectangles](../../mods/pw/rules/selection.yaml) each have
an exclusive region. We tested Lua orders in Null. Mouse selection
remains untested.

In a private Demon 05 copy we killed team 1 to trigger the scene.
All five BlueElves moved and reached their previous endpoints. The
Devil was absent at W871 and back at its original position with 900 HP
at W1013. The probe did not sample the exact return tick. All 134
observations matched the earlier run, including hash `-1273463798` at W1173.

Three direct-hit replays each matched 20 of 20 checksums.
Two reloads preserved the W60 results of 785 HP after Apocalypse and
899 HP after Skeleton Arrow, starting from 900.

In 12 additional port scenarios (98 checks) Skeleton Arrow struck at
W30 from four cells away. The controls stayed visible. We hid the other
victims at W10 or W26. A flying AngelElf returned at W34 with 699 of
700 HP and an empty landed Phantom with 278 of 300 HP. With 1 HP each
died once and stayed dead. In all eight hidden cases a second unit of
the same type occupied the impact point and kept full health.

Another 12 cases (144 checks) issued both visibility commands before
impact in the same update. We varied the initial state and command
order. AngelElf and Phantom took one hit at W30 and Devil took one at
W31. The last command determined visibility on the next update. No
neighbour took damage. The visible flyers could drift within their cell.

Six further cases covered lethal hits, a pending return and mission
outcomes. The last hidden unit still counted as alive on W31. A Skeleton
Arrow killed it on W32. We counted one death, one kill and one loss.
The script could not return the dead unit. Separate win and loss cases
reached their expected outcomes. These checks use a private fixture
and do not exercise the special Primitive 08 rule.

The combat tests read the enabled armament's reload state directly.
In a private timer comparison this exposed preparation one update before
the old condition observer and moved the scripted hide one update earlier.
With the same observer on both builds all 32 Venom Arrow records agreed.

The YAML check covered 109 maps with no errors or warnings. Both
interface checks passed. The build retained warnings CS9107 in
`PwDevilArmament` and CA1050 in the CampaignRoutes test hook.

Compared with OPW-55, 19 of 30 maps kept their final tick and hash.
Four test scenarios changed. Restoring the old delays recovered the
prior results for crowd, primitive, unit AI and wildlife. Restoring
the previous melee approach as well recovered bot modules. Campaign AI
also exposed two stray impacts. With the same melee rules the Powerman
died at W8701. Two arrows meant for it took 1 and 2 HP from a nearby
WhiteElf at W8717 and W8722. With the direct-hit fix the WhiteElf kept
all 8 remaining HP. We isolated this comparison because the new melee
timing changes the fight before W8651. Event announcements wait ten seconds
of wall time, so the final world tick varies across runs. Use the same
build for replay checks.

### Evidence identifiers

| Input or output | SHA-256 |
|---|---|
| English Pw.exe | `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5` |
| OPW-46i receipt for the original tick logs | `4a72313ef1bfb67dd77b97d8c2018d535fcf3951580f0f9be2f29593937928cf` |
| OPW-47lem1 melee observations | `49f6cf57718beca28c9d874b9b01ae2588b895a70042e00698f46cf244c39c0f` |
| OPW-56 final-release2 OpenRA.Mods.Pw.dll | `1deb48d57495dfebc23e48a24ed2497b9e4019dd3c97d2e753d84557ebfeb9bf` |
