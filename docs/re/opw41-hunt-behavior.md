# OPW-41c Hunt behavior

## Reference observations

The retained tick 1446 Primitive Stage I run used ordinary game input on an isolated copy. The source `Pw.exe` SHA-256 was `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`. The copy used the lane's windowed launcher, whose launch manifest identifies the two startup patches. Live observations came from captures and read-only actor samples. The reference run reached the last observation before its command loop timed out and cleaned up the owned process.

- Clicking Hunt armed both the BuildMan and Jarrmyn without assigning a point or moving either unit immediately. Jarrmyn accepted an ordinary right-click Move, and Hunt stayed active at the destination.
- With Hunt active, an ordinary Move brought Jarrmyn within reach of a Protoceratops. The prey died at reference tick 1082. Jarrmyn carried 81 meat at tick 1110 and stayed at the pickup position through the final sample at tick 1184.
- Entering Attack targeting left Hunt active. Issuing Attack on the ground cleared Hunt and moved Jarrmyn. Guard, Hold, and Patrol retained the Hunt flag when ordered while Hunt was active. Clicking Hunt again in stock left it armed.

The retained static cross-check found the Hunt command writing the high bit of actor flags at `0x00461e73` and the Hunt branch testing that bit at `0x0045d506`. The branch tries the pickup path through `0x004631f6` before the target scan at `0x00458c53`. The pickup path caps the maximum coordinate delta at `0xc0` reference pixels, or six 32-pixel cells. The Hunt branch in the target scan checks CHR classification field `0x14c` at `0x00458d53`. It orders eligible targets by CHR field `0x1c0`, then by distance. The radius reader at `0x00459591` uses CHR `0x19c`. The retained CHR cross-check gives BuildMan 192 pixels, Soldier 256 and Jarrmyn 288.

## OpenPW behavior and assumptions

OpenPW searches from the idle unit's current position. It tries a usable pickup first, then a visible hostile creature classified as prey that an enabled weapon can hit. The candidate uses creature priority, the larger axis delta plus a quarter of the smaller, and actor ID to resolve exact ties. The actor ID tie-break and unreachable-target cooldown are OpenPW choices. Melee Hunt ends its engagement at target loss and gives control back to the Hunt scan for meat or another prey. If the scan finds nothing, the unit stays where it is.

The retained stock command-04 stream clicked Hunt twice at (523, 530) after an Attack on ground. The 28×28 button crop was byte-identical in the rearmed and repeated captures and differed from the post-attack crop. An unchanged crop alone could indicate either retained Hunt or a stale highlight. The sampled Hunt flag in the repeated capture and the static flag write support activation on each click.

OpenPW's player-facing Hunt button requests activation for every live hunter in the selection. An armed hunter stays armed, and AI and fixtures can still issue either value of the Hunt order. Hunt survives Move, Patrol, Guard and Hold. Hold gates the idle scan. Opening the Attack cursor leaves Hunt armed. Resolving a player Attack or Attack Move clears Hunt, and the player can arm it again while the unit is executing that order. The earlier candidate desktop run collected 64 meat. Exact meat yield and timing parity remain open.

## Focused evidence

`tools/tests/test_opw41_hunt_reference.py` reads the retained `original-3` capture directory named by `OPW41_HUNT_REFERENCE`. Its three cases cover BuildMan and Jarrmyn eligibility, ordinary order interactions, and the kill/pickup/settle sequence. The OpenPW `wildlife-test` map checks origin-relative search, rank before distance, the diagonal boundary, post-kill pickup, staying at the pickup, and Move and Attack Move. The `primitive-test` map covers automatic equipment pickup and Hunt surviving the resulting transform. The `combat-test` map checks ordinary combat.

The tick 1452 receipt links the authenticated headless output, original and candidate captures, and the candidate replay orders. Both candidate desktop runs use the first Primitive campaign mission and the normal command panel. The Patrol replay records the same Chief receiving Hunt and Patrol. Consecutive captures show him moving with Hunt still highlighted.

The tick 1533 offline probe in `tools/tests/Opw41HuntRepeat` opens the Primitive mission with the Null platform and sends mouse input to the actual command panel. It checks first and repeated Hunt clicks on two hunters, confirmed ground Attack Move, explicit Attack on a live hostile, and rearming after either attack. It fails at the second click on the tick 1460 delivery and prints `OPW41_HUNT_REPEAT_FOCUSED PASS` with the corrected callback. The lane receipt records the build and probe commands. Desktop confirmation of the changed callback is pending.
