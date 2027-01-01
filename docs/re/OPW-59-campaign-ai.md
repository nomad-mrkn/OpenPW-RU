# OPW-59 campaign AI, items 12–18

## Evidence and scope

See [campaign AI audit](../audit/campaign-ai.md#L85) and [script fields and P01 observations](../formats/text.md#L50).
For the original routines, this change uses the existing reports in the sibling
`primitive-wars-goal/docs/re/` checkout, specifically `ai_script.md` lines 250–259,
`ai_subsystems.md` lines 61–139 and `ai-upgrade-gate.md`. All times below use
original ticks unless prefixed with W. One original tick takes two world ticks.

| Item | Implementation and remaining limits |
| --- | --- |
| 12 | Follow the dispatcher at `004192a0`. Evaluate all bots at tick 1, then slot `(tick / 16) % 8` at multiples of 16. Read the original slot from the validated eight-row campaign order, then use the map reference color for older conversions. Custom maps can fall back to combatant order. Production still uses the port's queue logic. |
| 13 | Compare current hunter strength to home strength before each assignment using integer `hunters * 100 / (home + 1) < HUNT` (`00421d60`, `00421f30`). Keep existing assignments and exclude the new attack squad before issuing hunt orders. The port approximates the original state buckets and unit weights with its own eligibility and strength rules. The type bit and gate at `00ec2a90` remain unresolved. |
| 14 | Choose a percentage along a ground path for mobile troops. Air-only groups retain the straight line. Check idle stragglers against radius `members / 2 + 8`. Keep the eight-cycle timeout. Path endpoints, target refresh and ordering can differ. The port favors troops near home while `00421b00` uses active order. |
| 15 | Enemy selection remains heuristic. The port lacks a verified equivalent of the table at `00ebc3f0` and routine `0041cde0`. |
| 16 | Include ManaSpread and Warlock in campaign force and attack calculations without changing global army classification. |
| 17 | No change. The ten defense positions in `0041df80`, spiral in `0041d2f0`, map bit 29 and alarm handling need further mapping. The reports do not identify a direct consumer of `DEFENSE_TOWER`. |
| 18 | No change. `00422540` gates an upgrade target via `SET_UPGRADE_BERY`. It does not establish when to order research. The cost, ordering and expansion rules remain open. |

## Local verification

Use the headless runner in `tools/tests/trigger_pairs.py` with seed 45 and
the Standard v0.7.5-RU content. Run `campaign-ai-test` through completion,
then observe `primitive-01` without player commands through game end.
Local logs live under `.runtime/OPW-59/campaign/<run>/<map>/` in
`stdout.log` and `logs/debug.log`.

* The intermediate `direct` run failed the route and radius checks (2/34).
  The `phaseRed` run failed four of 39 checks before the slot and hunter changes.
  The private Release build in `phaseGreen` passed 39/39 at W9927, sync hash
  `-958953777`. Slot 2 gathers at tick 160 at (54,27) and leaves at 288.
* Across 48 Standard maps, 231 player references matched campaign order by
  color. All 229 references on 48 older local maps without order files mapped
  to distinct slots within each map.
* No `map.yaml` containing `PwCampaignBotModule` used the removed `ScanInterval`
  or `GatherRadius` fields in the local release tree (144 files), AppData OpenRA
  (48) or sibling research checkout (14,828 files including duplicates).
* In `hunterRed2`, the new recruit joined the second attack at tick 416 but
  failed the hunting-state check. The pending hunt order reached the unit
  after squad selection. The revised bot filters the party after selection.
  The private Release build `d197b04833` passed 40/40 at W9927 for seeds
  1, 45 and 48 in `hunterGreen1`, `hunterGreen45` and `hunterGreen48`.
  Sync hashes were -1160052154, -957625427 and 1817371716 respectively.
* The optional Python integration tests in `tools/test_campaign_ai.py` skipped
  both cases because their executable and converter environment was unset.

| P01 observation | First gather | Departure | Second gather | End |
| --- | --- | --- | --- | --- |
| `p01old17`, DLL SHA-256 prefix `17de314a5a` | 960 at (53,43) | 1290 | 1410 | Loss at W4964 |
| `p01phase`, DLL SHA-256 prefix `fb5459571a` | 1184 at (57,43) | 1312 | 1440 | Tick limit W6500 |
| `p01long`, same build | 1184 at (57,43) | 1312 | 1440 | Loss at W10872 after 12 waves |
| `p01fixed`, DLL SHA-256 prefix `d197b04833` | 1184 at (57,43) | 1312 | 1440 | Loss at W5266 after 4 waves |

All builds sent seven Skeletons and two RiseZombie1 units first, then one
Skeleton. The first composition matches the recorded P01 observation. The
later waves still differ from the reported three and five Skeletons followed
by Kelpa. Neither observation establishes mission balance or a successful
playthrough.

Diagnostic copies of the old and revised module (`probeOldRun`, `probeNewRun`)
issued the first four Skeleton production orders at ticks 60/90/660/690 and
32/160/416/928 respectively. Insect orders compete with Skeletons for the
single order per evaluation. Both bots launched at nine units and strength
1080 when `ATTACK_WINABLE` reached 120%. At tick 1440 the revised bot counted
ten units toward `ATTACK_COUNTER`, including nine already attacking. One
remained at home. In `probeHunterRun` the bot chose the same recruit to hunt
and attack at 1440. Thirty later evaluations saw a hunting attacker. This
run reproduced the W10872 loss and hash 585858931. The final fix preserves
the first four wave sizes and changes the no-input defeat to W5266 (982671297).
