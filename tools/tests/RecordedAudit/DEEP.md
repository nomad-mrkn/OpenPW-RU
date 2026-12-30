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
The recorded V10 caption ends sooner. In
`audit4-full-20261226/lanes/audio/episodes.csv`, the original D01 text intervals
span 5376 to 5976 ms in EN and 5109 to 5691 ms in RU. Both include the 5683 ms
normal-speed radar duration. OpenPW uses that wall-clock duration for attack
feedback and keeps the 4000 ms default for other notices. A full log still
evicts the oldest row. CompletionIndicators checks the damage and training
paths. NotificationBounds checks independent expiry and row layout.
Post-change paired capture and synchronized audio checks remain open.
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

## DEEP-028 · persisting in the archive

The three dragon fire peaks move one tick earlier. Their signed areas change
by +57, +83 and -72 pixels. The 20 impact frames use odd indices 3 through 41
at Tick 80. Shifting all frames by one tick worsens the 63 interior comparisons.
Only the first Dec 22 hit controls victim facing. The two reference masks
differ by 6663 pixels over the 34 shared samples, and V10 differs on 5788
pixels where the references agree. Isolate facing, palette and neighbors
before changing the screen blend or the impact sequence.
