# Recorded encounter checks

Use Python 3.10+ to run the checks in this directory against recorded logs.
Run `sources.py` for TECH-012, TECH-015 and TECH-018 and `placed.py` for TECH-014.
Run `python encounters.py PATH_TO_RUNTIME/tech-deep-072` for the paired log
checker. It fails on a changed candidate snapshot, missing sample or control
hash mismatch. A successful run can still report differences from stock.
These are forensic snapshots, not acceptance tolerances.

For fresh logs use the installed OpenPW v0.7.2-RU EN release, seed 17 and 45,
no orders, Null platform, uncapped, Launch.MaxTicks=754. Keep separate support,
log and replay directories. For the second run append observe.lua to a private
copy of mods/pw/scripts/campaign.lua and point Engine.ModSearchPaths at the copy.
Store stdout under {direct,audit}/<map>-01-en-<seed>-754/stdout.log.
The expected end is TestTickLimit. The harness does not run the reference game.

Stock columns use audit4-full-20261226/lanes/encounters/{cases.py,autonomy.py,
integer_pairs.csv}. Candidate columns hold raw first Lua observation W for loss,
movement and zero (dead or absent). Compare at approximately (W-1)/2 stock ticks,
with half-tick sampling uncertainty. hpN reads the last value through W=2N+1.
Coordinates use the recorded grid, center divided by 32 minus 32 pixels per axis.
Last live centers and recorded death coordinates can refer to different frames.
The external seed is unknown. Equal final hashes check the observer against
unmodified OpenPW for that seed, not against an external run.

## TECH-005 · repair position replay

Run `python repair.py PATH_TO_RUNTIME` on the six Null runs in
`tech-deep-072/recheck/<fixture>-<locale>-<seed>/game.log`. Copy the two
maps from audit4-full-20261226/lanes/economy/runtime/mods/pw/maps to a private
OpenPW game directory. Replay the corresponding runs/*/command.json game
options with isolated support, replay and log directories. Use EN and RU,
seed 17 for wizdetail and seeds 17 and 45 for e1-wizards-southeast.

All six runs match the 14 gain batches and HP at W=2t. Only E1-26 records
cash. All four E1-26 runs match it. E1-22 matches 375/375 positions per run,
E1-26 matches 185/370. At t536, slots 39 and 40 start with five pixels in
the recording and four in OpenPW. Slot 42 starts with four in both. Changing
the common gait phase would break that control. The fixture begins after the
prior walk and lacks each worker's animation state.

## TECH-012 · partial

Both seeds retain the 54, 20, 19 order and the undamaged Tomb. The first two
disappear about one and three ticks early. All three last live centers differ.
Skeleton 36 starts five pixels west of the recorded position and moves at W151.
It has 66 instead of 74 HP at t25 and recovers to 54 at t74. Check contact paths
before changing hit timing. For source attribution repeat the W754 runs
with origin.lua instead of observe.lua and store stdout under origin/
instead of audit/. Run `python sources.py PATH_TO_RUNTIME/tech-deep-072`.
The damage callback runs one W tick before the HP poll. It covers named
slots 1 to 200 present at W1. Slot 19 hits 36 at W25, then 20 and 54
each hit 36 at W43. Each hit costs eight HP. The external trace lacks
the attackers needed to identify which contact differs.

## TECH-014 · partial

Giant 17 moves at W6 while the recorded Giant stays still through t300.
The Wizard loses one HP at W41 and recovers at W57. Slots 107 and 111
disappear in reverse order. Slot 105 first moves at W208 and disappears
about 32 ticks late. The earlier 77.5-tick figure does not reproduce.
The HP changes do not establish which attacker selected which target at t7.
Keep the existing recovery logic and investigate approach and aim together.

### D01 after importing the starting levels

Build tools/tests/PlacedLevels against the patched engine, point
`DOTNET_STARTUP_HOOKS` at PlacedLevels.dll and launch OpenPW demon-01
with Game.Platform=Null. The hook tests the OBC reader, campaign serializer,
actor creation and first promotion before exiting at W0. Unset the hook
for the following comparison.

On a private copy of the release map, set PwStats.Level on Unit17, Unit19
and Unit101 to 5, 3 and 5 per docs/formats/map.md. Repeat the two W754
runs with the rebuilt binaries and extend observe.lua's position cutoff
to W601. Save stdout under recheck/d01-placed/<seed>/stdout.log and run
`python placed.py PATH_TO_RUNTIME/tech-deep-072`. Both runs keep Giant 17 at
(2509,2527) through t300 and restore the removal order. Slot 105 disappears
5.5 ticks late and still moves at W208. At t15 slots 111 and 106 still have
90 and 99 HP against 2 and 75 recorded. At W34 they have 3 and 69 HP.

Existing maps lack these levels. Reconvert affected maps for new games.
Retain old packages for replays because changing map.yaml changes the UID.
Check the elf-01 speaker and replay UID pins if its package changes.

## TECH-015 · partial

Opening removals differ by at most half a tick. At t32 slots 57 and 58
differ by +1 and -3 HP. Six structures differ at t255 and t300. Nest 40
loses 25 HP twice at W24 and W25 versus t11 and t23, yet matches at t255.
The source probe identifies attackers 43 and 44 at W23 and W24. Each
hits again 64 W ticks later. This pair does not show an early reload.

## TECH-018 · partial

Both D01 runs retain all four t255 controls. The first drops on 33 and 97
depend on the seed. Subsequent drops remain 42 and 30 ticks apart. At W551
slot 57 takes damage for seed 17 and slot 58 for seed 45. The next hit follows
at W611. In P01 slot 39 loses 22 HP at W588 for seed 17 and slot 22 at W597
for seed 45. Both animals retain full HP through t300 in the recorded run.
One external late trace cannot establish a preferred prey or a probability.
The source probe identifies the same attacker across both seeds in each
mission. D01 slot 28 hits 57 or 58. P01 slot 36 hits 39 or 22.
