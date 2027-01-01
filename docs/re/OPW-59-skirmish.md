# OPW-59 skirmish AI, items 19–26

Scope covers the two skirmish bot levels. The original-side evidence comes
from [Ai_00](opw47k-lane-ai-skirmish.md)
and [the script readers](../formats/text.md#training-against-the-enemy-d-2026-11-29).
No new original-game trace was collected.

## Production and squad decisions

| Item | Original evidence | Current skirmish behavior and missing evidence |
| --- | --- | --- |
| 19 | `SET_NEW_BASE_BERY 10` | Medium waits 13,500 world ticks then applies the cluster and distance checks in `PwBaseBuilderBotModule.ExpansionSpot`. Easy has zero expansion delay, which disables expansion. The source table gives no reader or unit for the 10. |
| 20 | Base, middle and high counts 10/5/5, reset in ATT3 | `PwUnitBuilderBotModule` uses weights and limits. Replacing weights needs the per-race tier membership at 0x5476f4, 0x547734 and 0x547794 and a skirmish ATT3 transition tied to actual launches. |
| 21 | `UNIT_BY_ENEMY` starts at 0, ATT3 adds 10 up to 300. Production and the attack decision read different weights for the third counter. | The campaign has a counter table. The skirmish squad manager lacks the matching attack-count transition and strength tests. Applying a fixed counter weight would change the opening. |
| 22 | Defense position 15% toward the enemy, up to four alarm points, replace within eight cells, dispatch twice the threat strength | `PwDefenseBotModule` responds within 14 cells of a victim. It lacks retained alarm positions, shared allied threat totals and the original defense squad assignment. Tower limits already enforce zero. |
| 23 | `SET_HUNT 70` tests the current hunter share when assigning a new unit to a squad (0x421f30). | `PwHuntingBotModule` toggles eligible units within 14 cells. A periodic quota over nearby actors would change the denominator and assignment time. The campaign truncates a percentage of eligible home hunters. The source does not establish equivalent skirmish rounding or roster membership. |
| 24 | `SET_ATTACK_MOVE 70` gathers along the path, waits up to eight AI turns, then attacks. | Both levels set squad size eight. The engine squad manager lacks the original path index and states 10–14. A straight-line waypoint can cross an obstacle. |
| 25 | The production manager at 0x41e670 counts type 50 for one selected opponent, independently of `UNIT_BY_ENEMY`. | Both levels now request detectors using this count. See the scope below. |

### Detector demand

For zero enemy MudMen, request zero. Otherwise request
`floor(count / 4) + 1`. The zero gate and nearest live enemy selection
follow `PwCampaignBotModule.Wanted` and `EnemyPlayer`. The original
lookup uses a chosen opponent. Its multiplayer tie-breaking and choice
of opponent have no paired trace here.

`PwDetectorBotModule` counts owned detectors even outside a posting role,
checks the production queue, and retains the existing affordability and
population checks. `PwMergeBotModule` uses the same demand for
TwinRhamphos. A positive `Into` value caps that demand. Zero leaves the
map cap open. Dropping demand releases surplus roles. It does not destroy
units, revoke an order in flight or cancel production. The existing home,
edge and escort positions remain mod choices. Demand can exceed these
three roles.

## 26. Demon spell decisions

The [OPW-47k inventory](opw47k-lane-ai-skirmish.md) supplies no AI cast
priority, timing or target traces. Both skirmish allowlists remain unchanged.
The player cast rules in `mods/pw/rules/demon/units.yaml` and the bot's
`PwSpellBotModule.Choose` support the following assessment. All costs
require HP strictly greater than the cost (`PwSpell.IsReady`).

| Spell | Caster, cost in HP | Bot behavior if enabled and remaining gap |
| --- | --- | --- |
| Stone curse | Kelpa, 85, internal level 1 | The unit selector can target an enemy and validate its mask. No evidence for target priority or recasting on a petrified unit. |
| Rise death | Devil, 100 | The summon branch chooses the caster in combat. The record requests a ground target, and `PwSpell.Raise` places up to three zombies around the caster. No evidence for the AI's chosen point. |
| Noxious gas | Warlock, 120 | The area selector counts enemies without excluding allies. Gas affects allied living units for 144 pulses. A friendly unit can enter after casting. |
| Suicide | Warlock, 1 plus caster death | The self target does not enter the ground branch that checks the sacrifice threshold. No original self-sacrifice decision was found. |
| Quake | Warlock, 150, internal level 1 | The area selector considers groups of enemy units and omits buildings as candidate centers. Quake can hit buildings. No evidence for the AI's health reserve or choice of center. |

The unarmed Warlock also needs a positive production weight in
`PwUnitBuilderBotModule`. Neither level supplies one. Adding a spell to
the allowlist alone would leave this production gap.

## Checks

- With four MudMen, four Rhamphos and a map limit of one TwinRhamphos,
  the private Release build failed only the new cap check on seed 45.
  After applying the lower of demand and the map limit, all 12 checks in
  `ai-parity-test` passed on seeds 1, 45 and 48 at world tick 6602.
  See `.runtime/OPW-59/skirmish/mergeRed` and `mergeGreen`.

- On the prior DLL `17de314a`, seed 45, `ai-parity-test` failed three of
  eleven checks. Medium overproduced at zero and three enemy MudMen.
  Easy failed to train against one. The four-MudMan control passed.
  Raw log under `.runtime/OPW-59/skirmish/redEasy/ai-parity-test-en-45/stdout.log`.
- The updated `bot-medium-test` supplies four and eight enemy MudMen for
  the two Revolver posts and the Pixie escort. The old DLL passed all
  four control checks.
- The integrated build passed `ai-parity-test` (11 checks),
  `bot-medium-test` (4) and `bot-modules-test` (19), including the Easy
  transport case. See `.runtime/OPW-58/first59/*-en-45/stdout.log`.
- `rtk python -B tools/tests/AiSkirmishParity/test_skirmish_spell_safety.py`
  passed on the working rules. Private copies adding gas, suicide or quake
  failed the policy check. This only verifies rule selection.
- The historical static audit requires the absent sibling
  `codex-opw47i-stats-2345/.runtime/OPW-47i/db/ai.json`.
