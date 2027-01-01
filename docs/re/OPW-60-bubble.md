# OPW-60 Bubble overlay

I compared the EN and RU code at 0x47701f–0x47709c, 0x47750f–0x477581
and 0x477eb4–0x477efe. These spans match. The extracted Bubble.wpn
fields and the size values in the 119 named character files also match.

The hit handler checks for death, attaches the effect to the target,
resets the index at 0x477057 and grants flag 0x20000. At 0x47750f the
effect follows the target. While the flag is set the counter wraps at
nine. After release it continues from the current frame until the
weapon's +0x228 limit of twelve. It does not restart at frame nine.

The draw path looks up a sprite at +0x630 and adds the target's CHR
+0x180 value times WPN +0x210 times WPN +0x22c. For weapon 39 these
are indices 3 through 14, a stride of 12 and a multiplier of one.
The installed impact sequence starts at 3 and contains 36 frames.
WithPwBubble uses sequence offsets 0, 12 or 24 and the current index.
Equipped units inherit the same sizes as their base forms.

The previous overlay cycled through all sizes and disappeared at once
on release. The [spell test](../../mods/pw/maps/spells-test/test.lua)
now checks the group definitions, a Powerman's actual animation frame
at impact, the last looping frame, the wrap, the release and the end.
The old build lacked WithPwBubble. We also tested release at the wrap
and a tower shot. All 376 checks passed on EN and RU seed 45.
The test samples the engine animation. We did not compare screen pixels.
The first rendered frame after restoring a hidden unit and concurrent
overlays from rapid reapplication have not been compared with stock.
