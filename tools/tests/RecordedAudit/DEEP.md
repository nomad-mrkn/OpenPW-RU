# Recorded presentation checks

Run `python archive.py PATH_TO_RUNTIME` with the coordinator's .runtime directory.
The checks verify the reported differences from the retained V10 measurements.
They cannot certify v0.7.2 pixels or sound. The script reads only CSV files.

## DEEP-004 · persisting in the archive

The two stock masks agree outside the beam at all 38 shared ages. At RGB minimum
above 235, V10 has 689 extra and 239 missing pixels in total. No tested fixed
translation explains the residual. Lowering the threshold to 230 reverses the
net area difference. In mods/pw/rules/elf/buildings.yaml the Tree starts at
MinAlpha 0 with sparks offset (1,-9). PwConjured.cs fades the building and draws
sparks as a separate decoration. A composite white mask cannot identify which
layer differs. Keep the shared RGB565 conversion unchanged until isolated layer
measurements distinguish opacity, registration and blending.

## DEEP-026 · partial

The four long D01 EN/RU captures each show one radar episode and one caption.
The recorded V10 caption ends sooner. That is a separate duration issue.
In the older paced_A overlay admissions occur at 2046 and 13545 ms. Paced_B
records one. MinimapAttackIndicator exercises those times on PwAttackAnnouncement
at a controlled position, including the instant before the cooldown expires.
An expired marker alone cannot rearm the warning. The Null runs cannot establish
wall time or confirm audible repeats. Keep the ten-second gate.

## DEEP-027 · persisting in the archive

The Dec 26 cloud peaks differ by +46, +13, +57 and +76 pixels. The second
window contains only 10 clean samples. The first peak is six ticks early
against Dec 26 but aligned against Dec 22. PwImpactWarhead queues the sprite
at frame end. PwSpriteEffect skips a frame on casting only. The throw-bomb
impact starts at frame 1 after the flight frame, with 20 frames at Tick 80.
Both one-tick shifts increase whole-window XOR. The four-pixel approach
difference and compositing remain possible causes.
