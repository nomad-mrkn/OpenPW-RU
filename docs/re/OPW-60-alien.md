# OPW-60 item 29, Alien3 projectile

## Evidence

I checked the EN and RU game archives with the sibling research checkout's
`tools.extract.trc` reader. Both P08 conversions place five Alien3 actors
(units 109–111 and 159–160). In both `Jw2_09.trc` archives, Alien3 record 85
has weapon 42 at both `+0x1a0` and `+0x1a4`, and range 32 at `+0x1b0`.
In both `Jw2_12.trc` archives, record 42 is `Alien.wpn`. Its reach flag,
target mask, mode, steps per tick, splash radius, flight frame count and
impact frame count are 1, 31, 0, 0, 0, 8 and 5 respectively. See
[weapon record offsets](../formats/effect.md).

REA identified the EN executable. Its native byte reader lacked a provider,
so I used pefile and Capstone on the local files. The EN and RU executables
have the following SHA-256 digests in that order.

```text
11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5
15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8
```

Both images use base `0x400000`. I compared these code spans and table
entries byte for byte. They match.

| Address and length in hex | Observation |
| --- | --- |
| `457a83+11`, `477927+26` | Load both weapon IDs. Select the second for movement class 3, the first otherwise. |
| `477c6c+4`, `477b4f+4c`, `47ab24+c0` | Launch table `477bc4[42]` selects `477b4f`. On successful allocation the handler saves weapon 42, owner and target data and sets up a flight path. |
| `4774e4+4`, `477347+f4` | Update table `47743c[42]` selects `477347`. The loop steps at `477388` before decrementing the counter at `47738f`. Zero wraps on the first decrement. The endpoint or the separate lifetime limit stops the loop in this update. |
| `47acd6+20f` | Mode 0 measures the distance to a fixed point at `47aeb8`. Once distance stops decreasing, `47ae8a` sets impact flag `0x80`, restores the preceding position and returns carry. The caller enters `4773d5`, resets the frame and checks the target before applying damage at `477434`. |
| `477563+20` | Advance the impact frame until the weapon's `+0x228` count. |

## Port and checks

`Alien3Hit` now uses the shared Alien artwork and fixed-endpoint projectile.
`CompleteOnFirstUpdate` advances through the closest step in the first batch.
OpenRA's base bullet constructor divides by speed, so the template retains
its positive speed. This option overrides the step budget for Alien3 alone.
Alien1 and Alien2 use the same source record but retain their prior timing.

I ran the Null platform with seed 45. The private logs are under
`.runtime/OPW-60/campaign/`. In `buildAlienRed`, the melee version passed
the air damage check but failed the new projectile check. With the default
delay, the preliminary `buildAlienImpact` passed all 136 unit AI checks at world tick 4004.
The test observed a live projectile from Alien3, damage two world ticks
later and a `weapon-alien` sprite effect with sequence `impact` on that update.
The `alienControls` runs passed 58 wildlife, 159 combat parity and 470 combat
checks. These tests cover the port. I did not capture a rendered P08 attack
in the original, so the exact launch-to-update delay and visible frames
in that game remain unverified.
