# OPW-62 gameplay and save checks

We started from 38d22ed and followed up selected [OPW-61 topics](OPW-61-parity.md).
The 19 rows there cover broader questions than these tests.

| Area | Change | Limit |
| --- | --- | --- |
| [Melee, 6 and 7](OPW-62-melee.md) | Check rectangle contact on explicit Hold and extend the Tyranos search | Mobile targets only. Candidate ordering and building contact remain open. |
| [Campaign hunting, 13](OPW-62-hunt.md) | Require an opening base and a qualifying Creeps unit. Recover pending recruitment. | The retry can run three ticks late. Movement orders can still be pending separately. |
| [Workers, 18–20](OPW-62-expansion.md) | Count the square at each base with faction offsets and overlapping cells | This does not establish the expansion trigger. |
| [Assault and production, 20, 24 and 25](OPW-62-saves.md) | Restore assault progress, stabilize production choices and retain gathering assignments | Other squad phases and long sessions need separate checks. |
| [Campaign decisions](OPW-62-hunt.md) | Restore research requests, attack state and script counters. Stabilize construction sites. | Active alarms and script increments lack a dedicated save test. |

## Combined verification

We built Release at 35baf09 with the private patched engine. The compiler
reported the existing CS9107 warning in PwDevilArmament. Both interface
checks passed. YAML validation covered 109 maps without errors or warnings.
On Null, all 30 English test maps passed at seed 45. All 15 additional
runs passed. Eight RU runs matched the English final tick and hash.
The extra English runs covered campaign-ai-test on seeds 1, 17 and 48,
plus ai-parity-test and elf-test on 1 and 48. Local logs are under
`.runtime/OPW-58/{suite,locale}61hunter62`.

We compared eight [save pairs](../../tools/tests/BotSaveCadence/README.md)
under `.runtime/OPW-62`. The five final62 pairs covered campaign saves
at W12 and W285, skirmish saves at W285 on seeds 17 and 45 and an
assault save at W1311. The three retry pairs covered hunting on either
side of order delivery. For W128 we compared 451 unpaused samples and
validated each pause separately. The other seven pairs matched including
the pauses.

Site and production choices can differ in new games. Old saves cannot
supply missing decisions. For rollback use a separate checkout at
38d22ed with its own engine patches, rebuild and use a pre-change save.
These runs used private profiles and did not replace the installed game.
