# OPW-66m skirmish parity, rows 22–24

Base 8e0b584. Static evidence and OpenPW regressions only. No original
skirmish runtime trace exists. A paired trace is still required.

## 23. Hunting

The proposed correction to OPW-60/61 reverses the actual table mapping.
In both executables the 19 bytes at 0x421f1a start with 00 01 01 02 06.
0x421e0e subtracts two from the state. The jump table at 0x421efe maps
index 1 to 0x421e42 (argument +0x10) and 2 to 0x421e62 (+0x14).
0x4221ce–0x4221ea passes the locals at -0x24 and -0x28 respectively.
Thus states **3 and 4 are home, 5 is hunting**. State 2 counts units.
States 6–9 skip accumulation and 10–14, 15–17 and 18–20 have separate sums.

PwHuntingBotModule drops the 14-cell cutoff. Assigned nonhunters stay
home regardless of distance. Active manager squads and alarm guards
leave both sums. Each recruit tests prey, the existing level flag proxy
for CHR mask 2 and floor(100 × hunting / (home + 1)) < 70 before assignment
(0x4221f2–0x422237). Without prey a recruit joins home. OpenRA roles
approximate squad states. The separate 1/2/6/8 routes at 0x421f30 have no
verified one-to-one CHR mapping here. Workers remain excluded by default.

## 22. Defense

PwDefenseBotModule scans on impact and periodically. Four owner slots
merge below 256 pixels and retain existing points on overflow (0x41dde0,
0x41de40). Enemy mobile threats include the boundary (0x41d63c).
The OpenRA filter uses positionable nonbuildings and excludes unarmed
wildlife as a proxy for native type below 0x60. An empty scan releases the
slot and roster (0x41d678). Coverage at least equal to threat suppresses
recruitment (0x41d795). Otherwise available army members including hunters
join up to twice threat (0x41d827–0x41d835, 0x41d91e–0x41d923).
Distance orders candidates but no longer excludes them. The six-unit
cap and idle/range filters remain only for proactive wildlife patrols.

At 0x41d941–0x41dabb an active ally whose mask includes the victim can
allocate a squad. OpenPW counts valid manager squads and hosted alarms
against 32 slots and reserves the first available allied bot slot on
local exhaustion. The victim commands its guards. This is provisional.
0x41dadc–0x41dae9 indexes 0xec4710 by actor owner, while 0x41db66 and
0x41db95 use the victim for bookkeeping. Exhausting local recruits can
also reach that loop. A 2v2 trace must settle ownership, multiple allies
and timing. No test forced slot exhaustion. State-2 fallback at 0x41dcb8
requires a verified worker squad mapping and remains unimplemented.

## 24. Assembly

PwAssaultBotModule retains the terrain spiral and first positive maximum
over ten steps starting at max(0, steps × 70 / 100 − 10) (0x41d09b–0x41d15f).
Unit targets, failed routes and zero scores use the target cell. Each
update counts current members within 32 × (floor(size / 2) + 8) pixels.
Full arrival or wait update nine releases the squad and resets the counter
(0x420eab–0x420f8f). Idle status only controls repeat move orders.
GroundUnitsIdleState owns target validation and reselection. Its no-target
idle path approximates state 3. Native timeout reselection at 0x420f95
even for a still-valid target is not reproduced. Eight squad updates may
differ from eight original AI turns.

## Verification and rollback

Spot-checked EN and RU bytes at 0x421f1a, 0x4221f2, 0x41d91e, 0x41d09b
and 0x420f87. All matched. Private patched engine, Debug win-x64 build (0 errors, 316 warnings),
`pw --check-yaml` exit 0 with the make.ps1 environment,
seed 45, null platform, separate EN and RU support directories.

| Map | Checks per edition | EN and RU final tick | EN and RU sync hash |
| --- | ---: | ---: | ---: |
| bot-modules-test | 37 | 3575 | 1267382175 |
| bot-medium-test | 15 | 2957 | 1782948913 |

The modules map checks distant recruits, strict quota, fighter versus
worker damage, separate guard pairs, reinforcement and release. Damage
follows fighter destruction by one tick so the actor has left the world.
The medium map checks full and partial arrival, updates eight and nine,
window clamping, ties and zero clearance on a synthetic path. A live
unreachable route and target loss during assembly remain untested.

Revert the OPW-66m commit and rebuild the mod to roll back. No engine
patch, generated content or save format change is required.
