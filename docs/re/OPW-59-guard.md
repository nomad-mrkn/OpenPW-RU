# OPW-59. Guard, Hold and Kelpa

## Position orders

The [OPW-45 comparison](opw45-guard-reconciliation.md) describes a panel
that offered an escort. At `8beaa5c`, the panel already issues `PwGuard`
without a target. The player can use G or D to stop and allow pursuit, or H
to stop and fire within reach. In the unit row, `CommandPanelLogic.GridCell`
draws Guard fourth and Hold fifth. The internal widget IDs remain
`SLOT_4` and `SLOT_3`, respectively. Tests that inspect the logical widget
list alone cannot verify the order on screen.

In the Null platform's Primitive 01, we selected a moving Powerman,
pressed Attack, then pressed Hold. The unit received Hold but the panel
left the attack cursor active. The next map click could issue another
attack. Both position buttons now cancel pending targeting before issuing
orders to live units under the player's control. With no target pending,
they leave the default order generator in place.

We ran [UnitPositionCommands](../../tools/tests/UnitPositionCommands/Program.cs)
on Null. The new check failed at “Hold clears pending Attack targeting”
before the fix. Afterward the Primitive and Demon checks passed, including
screen order, Patrol followed by Guard, and Attack followed by Hold.
The [combat fixture](../../mods/pw/maps/combat-test/test.lua) also checked
that the Chief stayed at the fight for 290 original ticks after a Guard
kill and returned on Move. The original Jarrmyn sample covers this interval
only. We have no matched scout encounter for the precise pursuit distance.

## Kelpa

The [weapon record](../game/demon.md) selects rectangle reach. From
[CHR bounds](../../mods/pw/rules/reach.yaml), Kelpa's doubled rectangle
spans x = −44 to 58 and y = −34 to 46 pixels. A Powerman spans x = −10 to
16 and y = −12 to 12 relative to its centre. Including contact at an edge,
the target's centre can lie at x = −60 to 68 and y = −46 to 58.

We placed stationary Powermen at offsets (64, 32) and (−64, 0) relative
to separate Kelpas. With the previous YAML on seed 45 both checks failed.
The first Kelpa moved and the second stood still. With `PwRectangleArmament`
the first fired in place and the second approached. The test uses separate
Melee and MeleeFoe owners to keep other fighters away. The existing moving
target case also checked flight time and splash damage after the target moved.

We ran 499 combat checks per run on EN seeds 1, 45 and 48 and RU seed 45.
All passed, as did 61 Demon checks on EN seed 45. These are tests against
the recorded rule and bounds. We have no original trace of these two shots.
The change covers direct mobile targets with known bounds and the existing
campaign rectangle path. Hold, hunting and ordinary skirmish scans can still
use weapon range. Buildings retain footprint logic. Other attackers retain
their rules, including the additional weapon radius for most Powerman and
Ranger swings. The rectangle data alone do not establish when an idle
fighter should acquire or abandon a target.
