# Mutant splash at an offset target

## Recorded first loss

In the OPW-45af `skirm-ground1/trace.json` capture, the player ordered CHR 43 to attack CHR 75
at tick 468 (pair index 38). The Mutant stayed at (4496, 2288) and the Galimimus at (4590, 2224)
through the first loss, from 150 HP to 51 at tick 480. The trace records actor state and HP.
It does not identify the attacker on a damage event or record projectile positions.

## Calculation from the English edition

1. Read the rectangle at `.chr` offset `0x360`. Add half its width and height, rounded down, to the
   left and top offsets. The Mutant's centre is (−1, −42) from its position. The Galimimus's is (0, −4).
   Relative to the Mutant's position, the intended impact point is (94, −68).
2. At `0x4579e1`, the attack routine calls `0x459147` with both actors. Their centres differ by
   (95, −26). Look up row 26, column 95 in the 160-wide `Dir08.scr` table in `JW2_07` record 1
   and mirror the result across the horizontal axis (`0x40e350`). This yields east. Using the actor
   positions would give northeast.
3. With east selected, `0x47ac00` starts the shot at (57, −40). Weapon 25 has mode 2 and speed 18.
   The tracking loop at `0x477347` calls `0x47aee5` before each two-pixel step at `0x47acd6`.
   Step 18 reaches (93, −68). Step 19 ties its distance. At `0x47ae8a` the routine restores step 18.
4. At distance 1, attack 100 after armour and radius 64, `0x45812b` through `0x45814d` give
   `100 - floor(100 × 1 / 64) = 99`. The calculated loss matches the observation.

## Regression checks

The Null probe places the target once at (+94, −64) before a direct order. The candidate's first hit
changed from 100 to 99. At (+96, 0) it still deals 99 to Galimimus and 100 to Pteranodon.
`combat-test` also checks (+96, −64) against Galimimus and (+128, −96) against Pteranodon.
The latter distinguishes the original table from rounding to the nearest 45 degrees.
These checks cover damage. They do not establish matching flight time or motion for tracking shots.

The executable SHA-256 is `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`.
The capture SHA-256 is `5ce87ec619c1516eb6d009995d9699a2876217400c7a243ca8d3c82f0c525f4c`.
The OPW-45af12 receipt indexes the archive hashes, derived paths and Null traces.
