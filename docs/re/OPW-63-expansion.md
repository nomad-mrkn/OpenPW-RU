# OPW-63. Can the original AI place a second main building?

**The ordinary AI construction loop cannot place any of the four main
buildings with the shipped placement table.** The script author specified
10% in `Jw2_14/Ai_00.txt` line 31. I found no effective percentage trigger
in this path. Even an explicit order to increase the desired count would
leave the site search without a valid origin.

## Inputs and scope

I checked both local `Pw.exe` files with REA `inspect_artifact` and read
their x86 instructions and data with pefile and Capstone 5.0.7. Addresses
below are virtual addresses. I did not run the original game.

| Local directory | SHA-256 |
| --- | --- |
| `game-src` | `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5` |
| `ru-game` | `15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8` |

I compared the following byte ranges across the two files, with exclusive
end addresses. All matched.

| Range | Purpose |
| --- | --- |
| `0x415610–0x415863` | Alternate worker and construction handlers |
| `0x417680–0x417820` | AI entry and branch around the old worker loop |
| `0x417c60–0x417d20` | Construction order helper |
| `0x4192a0–0x422770` | AI dispatcher, commands, resource scans, construction and site search |
| `0x549394–0x5494bc` | 74 placement classes for building types 96 through 169 |
| `0x418c40–0x418c97` | Placement validation wrapper |
| `0x46c653–0x46c707` | Map bounds and footprint checks |

## Which values reach the construction loop?

The initializer writes 10 at `0x419499`. SET stores its argument at
`0x419be0`. ADD and SUB compare against the command's second argument
at `0x419c13` and `0x419c54` to clamp the result. Neither comparison
reads the berry stock. See [OPW-62](OPW-62-expansion.md) for the separate
worker survey and script variants.

I searched the full code section of each PE for direct relative calls.
The only call to the per-base survey `0x41e230` occurs at `0x41930b`,
on the branch where the counter at `0x54ab90` equals 1 (`0x4192b8`).
The recurring branch at `0x419371` skips that survey and calls production
at `0x4193d0`. The shared berry counter `0x41e530` has just two direct
call sites, in the opening survey and the worker survey. The latter
has three callers at `0x419a13`, `0x419acb` and `0x419b83`.

The production loop at `0x41f33f–0x41f4b8` visits types 96 through 169.
At `0x41f3bb` it compares desired count against owned count plus workers
already building that type (`0x41fae0`). If demand exceeds this total,
the loop calls the site finder at `0x41f3d6`. It skips the type if X
still equals −1. The eventual build call is at `0x41f486`.

## Why the site search fails

1. At `0x41fb99–0x41fba6` the function fills its 31 local words with
   `0xcccccccc`. It writes −1 to the caller's output X at `0x41fbab`.
   Insufficient funds or a missing worker can end the search here.
2. At `0x41fc91` the function reads a 32-bit class from
   `0x549214 + 4 * type`. Of the 74 entries, only types 96, 112, 128
   and 144 have class zero. These are Sanctuary, Heaven, Tyrano Nest
   and Demon Den. All other entries lie between 1 and 5.
3. At `0x41fcba–0x41fcca` the function subtracts one and applies an
   unsigned upper bound of four. Zero wraps to `0xffffffff` and branches
   to `0x41fd9d`, skipping the five cases that supply the origin.
   Both X and Y locals at `[ebp-0x28]` and `[ebp-0x24]` retain the fill.
4. The spiral at `0x41fd9d–0x41ff65` tries 30 rounds. For odd lengths
   1 through 59 it increments X then Y by that many single steps and
   decrements X then Y by one more step each. It tests after each step.
   The four calls are at `0x41fe00`, `0x41fe65`, `0x41fed3` and `0x41ff35`.
5. Each coordinate goes through a 32-bit left shift by five and an
   arithmetic right shift by five at `0x46c653–0x46c656`. I enumerated
   all 3,660 candidates with those shifts. Both axes span −53,687,122
   through −53,687,062. As unsigned cells these run from `0xfcccccae`
   through `0xfcccccea`. Even the first width check at `0x46c65f`
   rejects every candidate on the game's maps.
6. The failure path at `0x46c703` returns zero with carry set. The
   wrapper at `0x418c70–0x418c7c` converts that to one. No candidate
   reaches an output write. The caller sees −1 and skips the build.

## Other construction paths

I checked both code sections for direct near calls and jumps (`E8` and
`E9` with signed 32-bit displacements). Two findings matter here.

- The order helper at `0x417c60` accepts a worker, a building index and
  coordinates. Its only two direct calls are the production call above
  and `0x41584a`. The latter takes explicit X, Y and type from a 24-byte
  record. Its caller chain goes through `0x41770e → 0x415610` and
  `0x415788 → 0x4157f0`. However, the entry at `0x417680`, called from
  `0x456a96`, calls the AI dispatcher at `0x417698` and then jumps at
  `0x41769d` straight to the epilogue at `0x417815`. That skips the
  loop containing `0x41770e`. I found no external direct near call or
  jump into the skipped interval.
- The other four calls to the placement wrapper occur in `0x420930`.
  The caller at `0x4208de` does pass type 96. This routine counts valid
  positions. At `0x4208f7–0x420915` its caller keeps the best score and
  coordinates across up to 15 steps. All five direct calls to this
  selector come from the opening routine at `0x41ff90`, called at
  `0x419317`. I found no build order from that search.

## Controlled OpenPW runs

I ran English `bot-medium-test` on seed 45 with the Null platform in
six private profiles under `.runtime/OPW-63/expand`. I copied the
`spacingReplay` engine and used the same `OpenRA.Mods.Pw.dll` in all
six runs (SHA-256
`88d8c34add29cdbcad8f1c13337d4907a68c38d3d4aa4ac3841b765b3b6820aa`).
The pre-change Medium rules set a 13,500 world tick delay. The test map
overrides that value with 600. All rows use world ticks.

| Profile | Medium rule | Map override | Checks passed | Last tick | Sync hash |
| --- | ---: | ---: | ---: | ---: | ---: |
| `default-45` | 13500 | absent | 12/12 | 21000 | 522699802 |
| `zero-45` | 13500 | 0 | 11/12 | 21000 | −1492738749 |
| `short-45` | 13500 | 600 | 11/11 | 2950 | −1064677397 |
| `optin-45` | absent | 600 | 11/11 | 2950 | −1064677397 |
| `final-45` | absent | absent | 12/12 | 21000 | −1492738749 |
| `enabled-45` | absent | 600 | 11/11 | 2950 | −1064677397 |

For the first two rows I replaced the short expansion wait with the same
per-tick observation through W21000. The maps differed only in the delay
override. I counted live, in-world Sanctuaries and recorded the first
site and first full health within ten cells of (41, 6). Both runs had one
Sanctuary and 3,759 cash at W13500. In `default-45` I saw a second
Sanctuary at (40, 11) on W13607 with 40 HP. It reached 4,000 HP on
W16901. Both buildings remained at W21000. In `zero-45` I saw no distant
site and counted one Sanctuary at W21000. Only the positive expansion
assertion failed, as expected for this control.

The third and fourth rows use the unmodified test map. In `optin-45` I removed
the 13,500 setting from the private rules. The map still requested the
feature and produced the same final hash. The short test therefore covers
explicit opt-in independently of the default. It checks the appearance
of the site. The long positive control also checked full health.

For the last two runs I verified both private copies of `ai.yaml` against
the updated repository file byte for byte. In `final-45` I removed the
map override and checked each tick for a second live Sanctuary or a
distant site. I saw neither through W21000 and counted one Sanctuary at
the end. The hash matched `zero-45`. In `enabled-45` I kept the original
map and its 600-tick override. The hash matched `short-45`.

## Implementation boundary

Keep timed expansion available as an OpenPW feature. The
[project history](../history/plan.md#L696) describes the second base,
and [bot-medium-test](../../mods/pw/maps/bot-medium-test/test.lua#L56)
requires a second Sanctuary beside the distant bushes. The
[map override](../../mods/pw/maps/bot-medium-test/map.yaml#L209)
sets a delay of 600 world ticks. Disable the historical 13,500-tick
timer by default for Medium. Maps can still opt in with a positive
`ExpansionDelay`. Both fixed delays are OpenPW gameplay choices.

Keep the original 10% setting open in the
[parity tracker](OPW-59-parity.md). I found no conversion from that
percentage to world ticks and no evidence for a depletion trigger.
Disabling the timer leaves the percentage behavior unresolved.

This conclusion assumes the on-disk classes at lookup time. It concerns
the ordinary AI loop. I did not exclude runtime table rewrites, alternate
mission triggers or direct player orders. The percentage denominator and
any indirect use of the script field remain unknown.
