# OPW-60 #24. Assault assembly

I traced the x86 executable identified in [the skirmish notes](OPW-60-skirmish.md)
and compared it with the campaign and skirmish bot modules.

## Route and clearance

For an enemy unit without a building target, 0x41ce78 copies the target
position to both the assembly and attack coordinates. For a building
the code at 0x41cec9 stores the final target and looks up a home base.
With no home base it uses that final target for assembly too.

The route search at 0x41d07c calls 0x48f9d0 with the enemy anchor at
0x12ba2f8 and home centre at 0x1297aa0. Reconstruction at 0x48fffa
starts at home, tests for arrival at 0x490019, appends each next cell
at 0x490135 and writes the step count at 0x4901dd. The array omits
the start. OpenRA returns the reverse order and includes the start.

At 0x41d09b the game computes the first zero-based index as
`max(0, floor(steps * ATTACK_MOVE / 100) - 10)`. Ai_00 uses 70.
It tests ten consecutive entries. The mod limits the window to actual
steps on short routes. At 0x41d105 each candidate gets a score from
0x41d2f0. Walk east one cell, south one, west two, north two, east
three and so on. Count completed legs before the first cell without
[MAP1 bit 29](../formats/map.md), up to 80 legs. The unsigned test at
0x41d116 retains the first strictly positive maximum. A failed search
or zero maximum falls back to the target (0x41d15f).

## Waiting

The unit dispatch table at 0x421ab2 routes states 10 and 11 to
0x421561. Only members passing the 0x4178a0 check with result 1
contribute to the arrival count. At 0x421587–0x4215f7 the game sends
distant members toward the assembly point and counts arrivals within
`32 * (floor(memberCount / 2) + 8)` pixels, including the boundary.

The squad dispatch at 0x420d50 routes 10 and 11 to 0x420eab.
When arrivals reach the full count the squad enters state 12 and
copies the attack coordinates. The counter at 0xebc61c increments
at 0x420f58. Values through eight bypass target reselection. Above
eight, 0x420f99 calls 0x41cde0 and switches to state 12 with a
target or state 3 without one. This is a counter test, not proof
of a fixed wall-clock delay from the first movement order.

## Implementation scope

The campaign ground route now uses PwGatheringPoint for the window
and spiral. The mod uses reachable endpoints and the walker's terrain
cost. Buildings affect the route but do not enter the spiral test.
Flying squads retain their existing interpolation. The campaign still
uses its existing timeout and checks idle stragglers. It does not
reproduce the original full-member arrival counter.

Easy and Medium use the stock SquadManagerBotModule. Its internal
GroundUnitsIdleState sends an assault straight to its target.
The engine exposes no public transition for a mod to pause that
state until assembly completes. This change leaves both skirmish
levels unchanged. A second bot sending competing movement orders
could interrupt retreats and defense assignments.

## Verification

The campaign-ai-test detour has 30 ground steps. At 50% the old
midpoint was (54,27). The test now checks (47,34), the first best
clearing among steps 6 through 15. I moved the three successive
Skeleton spawns from (45,36) to (45,41) so the shorter approach
still lets the test observe movement at each launch. The test kept
the launch checks at original ticks 160, 416 and 544. All 52 checks
passed on EN seeds 1 and 45 and RU seed 48 in the private Release
build under `.runtime/OPW-60/skirmish/pointGreen`.
