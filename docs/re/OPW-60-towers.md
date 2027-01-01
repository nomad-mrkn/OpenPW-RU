# OPW-60 #17. Campaign defense

I checked the [EN executable](OPW-60-defense.md) and both extracted
JW2_16 collections. Each collection has 384 scripts. Counting lines
whose first token matches the command yielded 91 SET_DEFENSE_TOWER
and 91 SET_DEFENSE_POS instructions in each language. The tower
arguments range from 3 to 50. Script counts include unused slots.

## Tower and position evidence

The initializer at 0x4196c5 writes 20 to 0xec2e50 + 4 × player.
I searched for the little-endian literal 0xec2e50 in the executable
through file offset 0x110000. All ten matches occur in initialization
or the SET/ADD/SUB handlers between 0x41ad71 and 0x41ae29.
I found no direct reader in production or construction. An indirect
consumer remains possible. The mod does not convert this number
into a build order.

At 0x420855 the AI calls 0x41df80. It multiplies route length by
SET_DEFENSE_POS (0xec2bb0) and uses the [ten-step window and spiral](OPW-60-waypoint.md)
with the same 80-leg cap. The code at 0x41e078 and 0x41e08a stores
the chosen XY in pixels at 0xec2bd0 + 48 × player. The only other
literal reference I found to this XY pair initializes the buffer
at 0x4196b7. Ten candidates yield one position per invocation.
The alarm code uses a separate array.

## Campaign alarm path

The AI dispatch at 0x4192a0 runs a script and checks 0xeb8ff0 on
the initial turn. On later turns it selects a player by tick and
checks the same passive flag. Both active branches call the attack
decision, then 0x41d490 (0x419353 and 0x4193e8), then squad orders.
Neither alarm call tests SET_DEFENSE_TOWER or the selected position.

The [damage and point handling](OPW-60-defense.md) also applies to
the campaign. The merge check at 0x41dec8 uses strictly less than
256 pixels. The threat check at 0x41d63c includes 256 pixels.
At 0x41d647 the AI sums each threat's +0x18, +0x1c and +0x20.
It clears an empty point at 0x41d685. If the current squad already
matches the threat, 0x41d798 skips recruitment. Otherwise the AI
recruits from states 3–5 until strength reaches twice the threat
at 0x41d920 or the pool runs out. State 18 sends members farther
than 128 pixels toward the alarm (0x4219d9–0x421a19).

PwCampaignDefense tracks four independent positions per player.
It ignores friendly damage, uses the existing campaign strength
estimate and only recruits idle home units. It leaves active and
pending hunters, mission reserves and attack waves alone. An empty
point frees its guards for later decisions. The mod uses enemy
mobile actors in place of the original type and flag checks.
Allied reinforcements, reassignment of active hunters and the
fallback recruitment branch at 0x41dc47 remain outside this change.

## Reproduction

The campaign-ai-test PopBot has its attack triggers off. A friendly
worker damages the den while an enemy stands next to the worker.
The same enemy hits a fighter. The guard must remain at home.
When the enemy hits the den, the guard must approach the attacker
and the hunter must retain its assignment. In the private Release
control run on EN seed 45 the guard failed to move, the sole failure
among 55 checks. With the alarm code, all 55 passed on EN seeds 1
and 45 and RU seed 48. EN seed 45 also passed campaign-items-test,
campaign-lose-test, campaign-lose5-test, campaign-transport-test,
campaign-triggers-test (147 checks) and campaign-wipeout-test.
The private logs are under `.runtime/OPW-60/skirmish/alarmGreen`.
