# OPW-60 campaign AI

## Changes since [OPW-59](OPW-59-campaign-ai.md)

* **13 and 14, membership and assembly.** The bot drops dead, absent and
  transferred actors from its attack and gathering lists using the same
  ownership check as its hunting roster. An empty gathering group no longer
  consumes the next evaluation. A replacement can join the next wave without
  also receiving a hunting order.
* **14, selection order.** The sibling research checkout documents the
  active-list scan at `00421b00` in `docs/re/ai_subsystems.md`, lines 61–70.
  The port now takes eligible actors in `World.Actors` order (ascending actor
  ID). The original list can differ. The research model takes a force count
  from its caller. It does not resolve which teams enter that count, so the
  percentage still uses the home roster. Team states, hunter eligibility,
  unit weights and route endpoints remain approximate.
* **15, enemy choice.** Counter production, the strength comparison and the
  launch now share the same target on a given turn. The port keeps its launch
  preference for the nearest enemy building, then the nearest enemy unit if
  no building remains. This fixes inconsistent decisions when a second enemy
  has a closer scout. It remains a heuristic. The two target pairs in
  `docs/re/oracle_results_units.md`, lines 143–154 of the sibling checkout,
  do not identify the owner lookup at `00ebc3f0` or explain `0041cde0`.
  At departure and when idle, troops can still choose a new target.
* **14 and 15, follow-up.** The [ground route](OPW-60-waypoint.md)
  now scores ten candidates using a spiral. The [detector trace](OPW-60-skirmish.md)
  identifies the enemy owner table and the main-building preference.
  Campaign target selection still uses the heuristic above.
* **17 and 18.** We added [four alarm positions](OPW-60-towers.md)
  and [gathering and Morphosis research](OPW-60-research.md).
  Tower placement and other research goals remain open.

## Early checks before the alarm, waypoint and research changes

I used `tools/tests/trigger_pairs.py` with the Null platform, seed 45 and
the local AppData content. The logs sit under `.runtime/OPW-60/campaign/`.
In the preliminary `red2` fixture, GroupBot picked the nearer Red Elves
and Sieger missed both the Pixie and Dragon quotas. In `red3` the new
recruit missed the attack at original tick 544. The first version of the
transfer test also gave a Skeleton to a player whose existing check required
zero Skeletons. I moved the transfer to PassiveTyrano and kept Scout last
in the player list to preserve the existing schedule.

The private Release build (Pw DLL SHA-256 prefix `9d88e6a75ab9`) passed
44 checks in `green/campaign-ai-test`, world tick 9927, hash 1898880201.
In `p01/primitive-01` the first group gathered at (57,43) at original tick
1440 with eight Skeletons and two RiseZombie1 units. It departed at 1568.
The next two groups had one Skeleton each. With no player commands the
mission ended in defeat at world tick 5776, hash 586153889. The local
AppData maps differ from the Standard content used for OPW-59. These
results do not establish original mission timing or balance.

## Item 4, Kalma

I checked the converted maps under `v0.7.5-RU/Standard/game/Support/Content/pw/maps`
against the handlers in `mods/pw/scripts/campaign.lua`. Both placements
belong to allied campaign bots. The human controls `Primitive`.

| Mission | Placed actor and owner | Script use |
| --- | --- | --- |
| P10 | Unit291 at (68,142), Demon2 | Team 0 contains only Kalma. Actions 16 in triggers 5 and 6 move that team to locations 1 and 0 in turn. Trigger 7 checks its arrival at location 0. |
| P11 | Unit591 at (163,102), Demon7 | Team 4 contains only Kalma. Trigger 15 uses action 20 to reveal terrain around the first team member to the human. Trigger 16 checks team 0 at location 4, a different operation. |

Trigger numbers use the zero-based keys in each `mission.lua`. The older
AppData conversion calls the two owners Primitive2 and Primitive7. Both
conversions retain the same actor IDs, team indices and operations above.
The other Standard map references in D01, E03 and T03 disable buildability.
The AppData conversion also disables it in E05. These scripts establish a guide and a sight reveal. They
provide no player order for creating Kalma. The original summon question
remains open.
