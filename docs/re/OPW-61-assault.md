# OPW-61 ground assaults and production

## 20 and 21. Requests and attack count

We checked the four faction lists and counter tables against both executables
with `tools/test_campaign_ai.py::test_campaign_ai_tables_match_pw_exe`
(two cases). Campaign and skirmish now read the same counter table from
`PwAssaultBotModule`. See [the original tables and branches](OPW-60-skirmish.md).

The active OpenRA squad manager increments GroundAttacks when it creates
an Assault or Rush squad. Reinforcing an existing squad, creating a
protection squad or starting a naval or air attack adds nothing.
We use this event as a proxy for a successful native squad allocation.

Before that first attack the skirmish bot requests 10 of each base type,
5 of each middle type and 5 of each high type. Afterwards it selects
an opponent with the detector module's ranking and retains that opponent
until it runs out of eligible targets. For each enemy type it adds
`floor(count * (percent + min(10 * GroundAttacks, 300)) / 100)` to
the requested count of each listed counter. It rounds before summing.

Each queue prefers affordable, eligible requests above the number already
owned or queued. The bot starts at most one item per scan. Workers and research retain
priority. The bot uses its configured weights within the candidate group
and falls back to ordinary production if it cannot fill a request.
Unit limits and zero weights still apply. This approximates the native
training sequence. The original START branch, script pass boundaries
and ATTACK_WINABLE check can change when demand switches and grows.

## 24. Initial assembly

The [route and wait trace](OPW-60-waypoint.md) explains the ten positions
near 70 percent of the route and their spiral scores. We use reachable
home and target cells for the ground leader. Against buildings, the
first attack order can now send distant members to the gathering point.
The manager reorders idle stragglers and proceeds when all members are
within `32 * (floor(count / 2) + 8)` pixels or after eight waiting updates.
It clears a pending point on target change. Mobile targets and failed
route searches use the direct attack path. Once the squad leaves assembly,
it does not return on subsequent idle transitions.

The OpenRA squad update schedule, terrain costs and readiness checks
can differ from the original. Campaign waves share the route search
but use [their own wait and timeout](OPW-61-campaign.md).

## Engine and saves

The [engine patch](../../tools/patches/openra-assault-assembly.patch)
adds an optional assembly hook and stores the attack count, point,
wait counter and departure flag. The active manager also stores the
opponent and [detector assignments](OPW-61-skirmish.md) as optional
children of its existing save entry. This preserves the indices of
subsequent game-save traits. Saves without the extra fields can repeat
opening requests or assembly. The old data cannot establish prior
attack counts. The manager still omits its pending update stack and
full state machine.

We checked forward application on the earlier engine, reverse application
on the patched build and registration in make.ps1, fetch-engine.sh and
the Windows packaging script. Use the patched engine to build this mod.

## Test

In bot-medium-test the opening Red Hall trained a surplus RedElf before
the change. With the request filter it trains a WhiteElf despite weights
of 1000 to 1 favouring RedElves. The test checks the three initial tiers,
then six WhiteElves for ten MudMen after the first attack (50 + 10 percent).
It also requires two living RedElves near the intermediate point, departure
and a count of one. See [combined checks](OPW-61-parity.md) for results.
