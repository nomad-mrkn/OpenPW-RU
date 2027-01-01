# OPW-62 save diagnostics

## MedElf assault after an escort save

I reproduced the [OPW-61 escort drift](OPW-61-skirmish.md) on the private
`det61` build with the Null platform, English `bot-medium-test`, seed 45,
map UID `d43b293c5322680a576d2fe16e0ac24a20b5ae59`. I saved at world tick
1311, network frame 438. I compared the continuing game with a separate
process loading that save. Both resumed at tick 1317, frame 441.

At tick 1312 both MedElf squad managers had 23 ticks to the next attack
update, 12 to role assignment and zero minimum delay. All 45 manager
samples through tick 1350 matched, including paused frames. The assault
contained actors 40–53 in both runs. The continuing game had
`GroundUnitsAttackMoveState`. On load, `Squad.Deserialize` restored
`LeftAssembly` but kept the constructor's `GroundUnitsIdleState`.

| World tick | Continuing game | Reload before fix |
| --- | --- | --- |
| 1335 | Stop the leader to regroup | AttackMove toward the target |
| 1339 | RedElf 47 at X 70157 | RedElf 47 at X 70230 |
| 1340 | RedElf 40 at X 70156 | RedElf 40 at X 70229 |

I sampled the local order queue after each tick. Tick 1335 was the
first difference in gameplay orders. The shared RNG samples first
differed at tick 1342. The probe also saw different
`PauseGame` entries during reconstruction. Repeated samples of a queued
order do not imply multiple dispatches.

### Fix and verification

`openra-assault-resume.patch` extends the existing Assault and Rush squad
records with the ground phase, leader, last leader cell, last target
and last progress tick. The ground states use these fields to regroup
and detect stalled movement. A save without `GroundPhase` keeps the
constructor's idle state. For permanent rollback, remove the resume patch
from `fetch-engine.sh`, `make.ps1` and `packaging/windows/package-windows.ps1`
before reversing it and rebuilding. Older code cannot recover a phase
that the save omitted.

I rebuilt the private Common assembly with only this patch and repeated
the pair. Both runs queued Stop at tick 1335 and AttackMove at 1336.
All 295 observations from ticks 1312–1600 matched, including world hash,
shared RNG sample, actor count, actor digest and economy digest. All
1,180 detector and opponent records matched. I also compared the raw
actor and economy snapshots at ticks 1338–1342 byte for byte.

The completed assembly counter remained 5 in memory and 0 after load.
The bot skips that counter once `LeftAssembly` is true. This test covers
an active attack move in one scenario. It does not exercise every phase,
older saves, or the separate production divergence at tick 1207.

## Production after an early save

I saved the same map at W285, network frame 96. Both processes resumed
at W291. The first differing observation was W1207, local frame 1213,
network frame 406. The economy digests differed while the actor digests
and shared random samples still matched. At W1300 the hashes were
−773595866 and −773633936.

In a private diagnostic build I logged the candidates and weighted draw
inside `PwUnitBuilderBotModule.Choose`. At W660 the rolls 15 and 10 picked
the same unit. At W1200 MedPrim had Powerman (20) and Giant (10) in both
processes. The rolls 22 and 11 picked different units. The reload skipped
earlier local bot decisions while replaying recorded orders.

I keyed the production draw to the lobby seed, producer ID and world tick.
This keeps the weights and avoids advancing shared simulation randomness.
New games can choose different recruits from previous builds at the same
seed. This change does not recover the old local random stream.

## Combined check

I ran both [probe modes](../../tools/tests/BotSaveCadence/README.md)
against the combined private Release build on EN seed 45. The comparator
rejected the prior logs at W1207 and W1339. It checks every local frame,
including the pause and the transition from playback to live orders.

| Mode | Save | End | Matching samples | Final hash |
| --- | ---: | ---: | ---: | ---: |
| train | 285 | 1300 | 1307 | −243871282 |
| assault | 1311 | 1600 | 1607 | −139622685 |

The second save contains assault members 40–53, target 54, LeftAssembly
true and phase AttackMove. Neither optional leader nor last target was
present in this record. These checks do not cover all squad phases.
Local captures are under `.runtime/OPW-62/green` and `.runtime/OPW-62/escort`.

## Missing squad member during restore

At tick 1312 I cloned the restored MedElf assault in the private
`det61` probe. I verified that actor 999999 did not exist, inserted
that ID into the clone's save data, then called `Squad.Deserialize`
and `Squad.Update` before the manager's next cleanup. The original
save contained no such ID.

| Injected data | Before filtering missing members | After filtering |
| --- | --- | --- |
| Missing leader, 14 valid members | Update succeeded | Update succeeded |
| Missing leader, 14 valid members plus 999999 | `NullReferenceException` in `NewLeader` | Update succeeded with 14 members |
| Missing leader, only 999999 in the squad | Same exception | Zero members, update skipped |

The leader election already handles a missing leader. The failure came
from a null entry in `Units`, which counted toward `Squad.IsValid`.
The resume patch filters unresolved actor IDs when loading membership
for all squad types. I exercised the AttackMove phase only. The private
probe caught and logged each exception, so the evidence is in the
`TEST` lines of `.runtime/OPW-60/det61/missing62/{red,green}/load/stdout.log`,
not the process exit status.

## Gathering after construction

I repeated the W285 skirmish checkpoint with seed 17. The first nine
`PwGather` orders matched. At W1280 the continuing bot counted three
workers per bush. After loading it remembered only worker 23 at bush
10 among those two bushes. At W1284 worker 25 received bush 11 instead
of 10. The first sampled position difference was Y 4384 instead of
4224 at W1296. See the private `extra17scan` and `extra17ord2` logs.

The gatherer now stores worker and bush IDs under `PwGatherer` in
the existing squad record, or in the campaign record for campaign
bots. It resolves absent builders through construction sites and
ignores disabled modules, invalid IDs and workers owned by others.
The scan clock still advances during playback. Older records without
these pairs cannot reconstruct the previous crowd counts.

In `end17` the file contained workers 21, 23 and 25 at bush 10 and
22, 24 and 26 at bush 11. Both processes issued the order for bush
10 at network frame 431. All 1,307 samples matched through W1300,
hash −1654243993. The replay packets differed only in pause controls.
