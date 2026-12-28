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
