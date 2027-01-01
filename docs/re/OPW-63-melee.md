# OPW-63. Choosing between melee targets on Hold

## Original scan

I identified both [Pw.exe builds](OPW-60-defense.md#native-evidence)
with the local REA server and compared the x86 instructions with Capstone.
The EN and RU bytes match at virtual addresses [0x458c53, 0x458ddf),
[0x459510, 0x459527), [0x457c40, 0x457cae), [0x468389, 0x4683a7)
and [0x461fc8, 0x462013). This extends the
[single-target contact analysis](OPW-62-melee.md).

For ordinary visible ground units, let `a` be the larger absolute
position delta in pixels and `q` the smaller delta divided by four,
rounded down.

1. At 0x459521 the distance routine leaves `q` in ECX and returns
   `a + q` in EAX. The radius comparison at 0x458cdf uses EAX.
2. At 0x458ceb the scan adds EAX to ECX. That gives **`a + 2q`**
   for ranking. On the Tyranos path, 0x457c40 leaves ECX intact,
   0x458d63–0x458d71 saves and restores it around 0x4682e0, and
   0x468389 does not write it. I excluded cloaking types because
   the extra check at 0x4682fa overwrites ECX.
3. The comparison at 0x458d96 prefers the smaller unsigned CHR
   priority at +0x1c0. With equal priority, 0x458da0 compares the
   previous score against ECX. The unsigned branch at 0x458da6
   skips only a worse candidate. A tie replaces the previous target.
4. The scan starts at the head at 0x54abc0 and follows +0x1cc at
   0x458dc0. The allocation path at 0x461fc8 takes a free slot and
   inserts it at the head at 0x462009. For two fresh spawns the
   earlier spawn comes last in the scan and wins an exact tie.

I checked Tyranos in both editions of `Jw2_09.trc` (slot 44, movement
class 0, priority 50). Each offset below is inside both the original
352-pixel search radius and the Tyranos contact rectangle.

| Offset in cells | Offset in pixels | Radius check | Ranking score |
| --- | --- | ---: | ---: |
| (4, 0) | (128, 0) | 128 | 128 |
| (−3, 2) | (−96, 64) | 112 | 128 |
| (−2, 2) | (−64, 64) | 80 | 96 |

## OpenPW scope

The [engine patch](../../tools/patches/openra-hold-order.patch) retains
the closest target while evaluating an optional alternative among the
highest-priority candidates. [PwMeleeAttack](../../OpenRA.Mods.Pw/Traits/Attack/PwMeleeAttack.cs)
uses the alternative only on explicit Hold for rectangle contact
against mobile actors of the same type and owner without `CloakInfo`.
A mixed group falls back to the engine choice for the whole priority.
Defend and pursuit keep their previous selection rules.

OpenRA assigns increasing actor IDs at construction. We use the lower
ID to represent the older spawn. We did not establish equivalent list
order for preplaced actors or actors that leave and rejoin the active
list. We also did not port native priorities across types or change
the [order of contact filtering](OPW-62-melee.md#openpw-scope).
The native comparison comes from static analysis, without an original
gameplay capture.

## Checks

I ran private Null builds under `.runtime/OPW-63/melee`. The
[combat test](../../mods/pw/maps/combat-test/test.lua) records the first
victim damaged by each attacker. Before the change, EN seed 45 failed
one of 511 checks in `tieRed`. OpenRA chose (−3, 2) even when (4, 0)
spawned first. Reversing creation order passed. I added a third check
where the younger target wins with score 96.

In `final`, EN seeds 1, 45 and 48 and RU seed 45 passed all 512 checks.
Both seed 45 runs ended at world tick 1876 with sync hash −515593034.
EN seed 45 also passed combat-parity-test (159), unit-ai-test (156),
wildlife-test (58) and campaign-triggers-test (147).

In the private `mixed` control, a Giant at (3, 0) and a Tyranos at
(−2, 2) score 96 each. The attacker chose the nearer Tyranos despite
the Giant spawning first. Another pair used ordinary Defend outside
weapon range and neither victim took a hit from the test attacker.
All 512 checks passed on EN seed 45.

To roll back, revert the ranking hook, its registration in the three
engine setup scripts, the mod implementation and the three new checks.
Reverse `openra-hold-order.patch` on an existing patched engine before
rebuilding. Keep `openra-hold-contact.patch` for the prior contact fix.
