# Selection portrait level badges

The tick 1552 frame receipt ties all twenty operator PNGs to `Jw2_02.trc` palette member 256 and the SPZ frames below. Region names are the displayed levels.

| Slot | Portrait | Members for levels 1–10 | Badge | Offset from portrait art |
| --- | --- | --- | --- | --- |
| Group | 38×38 | 257–266 | 15×15 | (23, 24) |
| Single | 50×50 | 267–276 | 17×17 | (30, 30) |

The badge colors could be taken from the legacy display after RGB565 conversion or from the decoded palette. The authenticated frames match the decoded palette byte for byte, so the installer writes those RGB values and preserves transparent SPZ skips. Level 10 uses the last frame in each set, which contains the emblem. Conversion writes the atlas to the local content directory.

The offsets are relative to the fitted portrait sprite. The group sprite starts two layout pixels higher at native size, leaving room for the badge's one-pixel overhang above the mana track. The badge draws independently of the health-tinted portrait and allows clicks through to the group card.

Run the existing SelectionPanel probe with its engine, mod search path, local support, and log arguments, followed by `--capture-portraits --level-badges <authenticated-frame-directory>`. A passing run prints `OPW35A_LEVEL_BADGE_FOCUSED PASS` after checking all 5,140 pixels, placement, per-actor level changes, group click-through, damage tint, and healing. It saves full and 76% HP captures for levels 1 and 10 in both layouts.

The stock capture pair is level 1 in both layouts. The stock WhiteElf has 200 max HP and the candidate has 250. Both damaged states are at 76% HP. The decoded badge comparison is exact. Captured badge channels differ from the reference by up to seven in stock and two in the candidate, and the badge crops are identical at both HP values within each layout and level. The candidate group screenshot tint sample has three green or blue outliers in one column, as recorded in the lane receipt. The probe checks the underlying portrait tint exactly.
