# OPW-61 campaign opponent selection

## Item 13, hunting eligibility and strength

I checked the native scan at 0x421d60. For owned types below 96, states
3 and 4 contribute the sum of actor words +0x18, +0x1c and +0x20 to
home strength. State 5 contributes the same fields to hunter strength.
The groups in states 10–14, 15–17 and 18–20 have separate totals.
At 0x4221f2 the game computes the unsigned integer quotient
`100 * hunterStrength / (homeStrength + 1)` before adding the recruit.
At 0x422237 only a value strictly below HUNT can enter the hunting branch.

That branch also needs the player flag at 0xec2a90 and type mask 2
at 0x67743c. Initialization clears the player flag at 0x419687.
The initial scheduler path calls 0x41ff90 at 0x419317, then 0x41d1c0
at 0x41ffb2. With a null anchor the latter returns. Otherwise it looks
for the nearest active actor of owner 8 and type below 96. A match sets
the flag at 0x41d28d and stores coordinates. No match clears it at
0x41d2c7. I found no other direct call to either routine in the first
MiB of either image. Indirect accesses remain possible. The English
and Russian images match over the scheduler, scan and threshold code.

I checked the type test in both copies of `Pw.exe`. The code reads
`[0x67743c + type * 0x24bc]`. At 0x422223, `83 e2 02 85 d2 74 0f`
means `and edx, 2`, `test edx, edx`, then a branch on zero. The
immediate selects bit 1. Subtracting the table base 0x677248 gives
the [CHR flags](../formats/chr.md) at offset 0x1f4.

I verified the SHA-256 hashes of both `Jw2_09.trc` archives and their
first 64 extracted entries against the extraction manifests. The archive
hashes start with `d413b301b1c842ad` (EN) and `0d808f18f620fcc8` (RU).
Both sets agree on slot names and little-endian flag words. I skipped
the ten one-byte Null slots (15, 28–31, 45–47, 62–63).

| Test | Count | Matching slots in both editions |
|---|---:|---|
| Native `flags & 2` | 38 | 0–4, 9–13, 16–20, 25–27, 32–37, 39–40, 43–44, 48–50, 53–58, 61 |
| Alternative `flags & (1 << 2)` | 36 | 0–4, 6, 9–13, 16–21, 23, 32–37, 40, 42, 44, 48–50, 54–56, 58–60 |

The four faction rule files assign `PwLevels` to the same 38 types.
The mod defines these traits in YAML. Six types inherit `PwHunter`
with the native bit clear. They are BowMachine and EggThrower (6 and
42, 0x2a5), Squadron (7, 0x21), Flattop (8, 0xa1) and RiseZombie1/2
(59–60, 0x2e4). Warlock (55, 0x7fe) has the bit and lacks `PwHunter`.
We also checked slots 64–95. All 21 nonempty types lack the bit in
both editions. These slots contain wildlife and Aliens.

Campaign and skirmish bots now require PwLevels when recruiting a new
hunter. They still count ineligible fighters toward home strength.
Manual hunting and the checks for existing hunters have not changed.
The flag alone cannot establish that an unarmed Warlock should hunt.

We put a BowMachine ahead of a Knight in ai-parity-test and ahead of
a Dragon in campaign-ai-test. In both seed 45 controls the BowMachine
took the hunting slot and the other unit missed it. Each control failed
two assertions. See [combined results](OPW-61-parity.md) for the reruns.

Run `rtk python -B tools/tests/check_campaign_hunter_flags.py ../game-src/Jw2_09.trc ../ru-game/Jw2_09.trc`
to compare slots 0–63 with the four faction files. Both runs matched
54 actors and ten empty slots. This check reads direct declarations of
PwLevels. It does not resolve MiniYaml inheritance.

Campaign SelectHunters uses the same quotient in normal ranges and
excludes attack waves and assigned guards from the home roster. It
estimates actor fields with current health, weapon damage, armour and
bonuses. SendHunters can enable hunting without a visible prey actor.
The test map exercises this case. A visible meat source and the native
owner/type scan are different criteria. Team states and prey detection
still need comparison.

## Item 15

In the English Pw.exe, 0x41ca80 ranks enemy owners by their best actor.
The routine adds distance to 0 for types 96/112/128/144, 100000 for
other buildings and 200000 for units. It writes the winning owner to
0xebc3f0. The [detector trace](OPW-60-skirmish.md) covers the same table.

At 0x41cdf8 the game calls 0x41cc10 to find the first main building of
that owner, then the first actor with the type flag at 0x6773c4 set to 1.
If neither exists, 0x41cd30 looks for an actor without that flag and
without bit 0x80 at +0xa0. Only a failed lookup leads to 0x41ce44,
which ranks owners again and repeats the lookup.

The campaign bot now retains the owner for production, strength checks,
launch, departure and idle attackers. It uses berry drop-offs for main
buildings, building traits for the second group and live in-world actors
with health for eligibility. The port uses engine actor order and centres.
The original flags, list order, visibility, target offsets and later
orders still need comparison. Items 13, 14, 17 and 18 remain open in part.

## Private check

On campaign-ai-test, Fort starts with the only main building. Scout
starts with a closer tower and receives a closer main building at
original tick 12. Fort gets a MudMan at tick 170, after another AI turn.
The old bot missed both the Pixie and Dragon checks. The new bot passed
55 checks at world tick 10437, hash -2111494875. I used a private Release
build, Standard content, Null, 1920x1080 and seed 45. Logs are under
.runtime/OPW-61/campaign/{red,buildGreen}.

## Switch after elimination

After both counters appear, the extended fixture checks for exactly one
Pixie, removes Fort's base, towers and MudMan, then places four MudMen
for Scout. Only Scout now calls for two Pixies. In a private negative
control (`buildStale`), I blocked replacement of a previous opponent.
Only the second Pixie check failed, at world tick 18437. An initial
incremental rebuild reused that control DLL. I forced recompilation,
synced the bot modules and rules, and applied the assault assembly
patch to the private engine. The resulting Release run (`buildSwitch4`)
passed all 57 checks at world tick 11751, hash -958198629. This checks
reselection through production demand, without measuring attack orders.

In the 60-check fixture, EN seed 17 exposed a timing assumption.
The Dragon finished at original tick 5218 with zero Pixies present
(`diagnose17`). The fixture had removed Fort at that point. It now
waits for both units before checking the first quota and removing Fort.
The private Release runs passed all 60 checks on EN seed 17
(`both17`, world tick 13287, hash -329072957) and seed 45
(`both45`, world tick 11238, hash 821575336).

## Item 14, full squad arrival

The [assembly trace](OPW-60-waypoint.md) identifies 0x421561 and
0x420eab. At 0x421587 the original calls 0x418bf0 for distance. At
0x4215b3 it includes the boundary of 32 × (floor(members / 2) + 8)
pixels. The campaign bot now counts only ready members inside that
radius, using PwHunter.OriginalDistance and the gathering cell centre.
It orders distant idle units back to the point and waits for busy
members. The port approximates readiness with idle and FlyIdle states.
It retains the existing GatherTicks safeguard because the original
squad counter does not establish an exact elapsed time.

In the two-dragon test, the leader starts at (10,130), the second at
(10,6). Both head for (39,131). Previously the squad left assembly
at original tick 48 and the leader crossed x=55 while the other dragon
was still north of y=122. Only that assertion failed in redGather.
After the change the squad departed at tick 944, before the timeout.
The existing single Skeleton test still accepts the eight-cell boundary.

Private Release results under .runtime/OPW-61/campaign/greenGather
use Null, Standard content, seed 45 and 1920x1080.

| Map | Result | World tick | Sync hash |
| --- | --- | ---: | ---: |
| campaign-ai-test | 58 checks passed | 10983 | -772963010 |
| primitive-01 | Unattended loss, trigger 5 | 6872 | 1379999464 |
| primitive-09 | Unattended loss, trigger 20 | 9864 | 1969205171 |

In P01 seven Skeletons and two RiseZombie1 units received assembly
orders for (56,42) at original tick 1184 and departed at 1568.
These controls use the combined working tree. They do not isolate
mission balance changes or verify original-game victory timings.

## Item 17, alarm distance

The English executable calls 0x418bf0 for all three comparisons.
At 0x41deb6 it merges positions below 256 pixels. At 0x41d62f it
includes threats through 256 pixels. At 0x4219f5 it sends guards
farther than 128 pixels back toward the alarm.

The port uses PwHunter.OriginalDistance for these checks. A circular
prefilter would omit some diagonals. Since the formula truncates each
axis to pixels and returns at least the larger axis, an inclusive
box extending 257 × 32 − 1 world units per axis covers all candidates.
The final comparison excludes the corners outside the original range.

The attacker hits a building from (79,73) and moves to (85,67).
The six-cell diagonal measures 240 original pixels. Only the guard
response failed in redAlarm. The private buildAlarm run passed all
58 checks at world tick 10983, hash -859192692. This test covers
threat inclusion. Tower orders and fallback recruitment remain open.

## Item 18, prepaid production and building orders

Training and building decisions share a turn. Previously the planner
could spend the same budget twice because it queued a training order
without updating the cash available to Build. The engine still rejected
the unaffordable placement, but a worker could walk to the site first.

Train now deducts the queue's production cost from the planning budget
when the queue charges on entry. This covers PayUpFront and the
PwProductionQueue rules for builders, upgrades and PrepaidUnits.
The queue handles the actual charge. Units that pay over time do not
reserve the full amount. This fixes a port scheduling issue. Original
producer order and additional research goals still need comparison.

Two campaign-ai-test players each order a second Insect for 100 and
request a Tomb for 200. At original tick 14 the player starting with
200 should have 100 and an idle builder. The player starting with 300
should have 200 and a builder walking to the site. In redBudget only
the first case failed. The private Release run under buildBudget passed
60 checks at world tick 11238, hash 821575336. Both runs used the
same private engine as the alarm checks, Standard content and seed 45.
