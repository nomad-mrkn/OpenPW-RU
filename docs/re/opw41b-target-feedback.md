# Gather and attack target feedback

The tick 1446 reference was the opening Primitive campaign mission in a verified
private stock copy. The window driver posted mouse messages to the owned client.
Read-only probes took samples around those messages and recorded dispatch at
`0x46D93F`. The command code and actor offsets are runtime observations from
that mission. The screenshots record the cursor and sprite separately.

| Input | Cursor and target | Dispatch |
| --- | --- | --- |
| BuildMan over berries | Sickle and berry tooltip. Right-click makes the bush pulse blue-violet twice, with its normal color between pulses. The second pulse is visible after the pointer moves away. | Hover dispatches nothing. Right-button down sent code 7 from offset 16240 to bush offset 3072. The worker entered action 42 with that same target. |
| PowerMan, Attack armed, over wildlife | Red arrow on the sprite. The cursor goes back to the ground branch when the pointer misses the actor. | Hover dispatches nothing. Left-button down sent code 5 from offset 17168 to actor offset 83056. The target flashed red twice and the unit began action 30. |
| Right-click while Attack is armed | The red cursor can still be sampled during the right-button press. The target retains its ordinary appearance. | Mode 5 returned to mode 0 by release, with no command dispatch. The first run still sampled mode 5 on press, while the second sampled mode 0. |
| PowerMan, contextual right-click | The attack cursor can appear during hover and disappear as a wild actor moves away. | In the first run the ground click sent code 4 with target zero. In the second run a successful contextual click sent code 5 to the same live actor as the armed attack. |

The first successful gather dispatch was at tick 26. The tint was visible in
the sample spanning ticks 29–30, absent at 31–33, present at 35–38, and gone
by tick 40. The armed attack dispatched at tick 287. Its red tint was visible
in the sample at 289–290, absent at 291, present at 293–294, and gone by 295.
Images span client rendering and simulation updates. These samples establish
the sequence and approximate cadence. They leave the exact pulse boundaries
and whether the reference uses elapsed time or a tick counter undetermined.

One possible reading is a rollover highlight that stays active until the
worker or attacker reaches its destination. The normal-color hover frames,
the cancel control, and the second pulse after leaving the target support
click acknowledgement with a short independent lifetime. A retained target
field alone is also insufficient to identify an Attack: one subsequent Move
packet had code 4 with a stale nonzero target slot.

OpenPW uses a cyan overlay on the bush and a coral overlay on an attackable
actor, using its own existing renderables. Each cue uses a nominal 110 ms
first pulse, 110 ms gap and 110 ms second pulse, rounded to simulation
updates. The cue follows the actor, restarts on a repeated confirmation,
and ends if the actor dies, leaves the world or goes out of view.
Contextual gather and attack keep their existing cursor and order targeters.
Armed Attack asks the engine's actor attack targeter for its cursor, with
the existing attack-move cursor on ground. OpenPW still confirms on
mouse release and still issues its grouped, cell-targeted AttackMove or
AssaultMove. The actor drawn by the armed cue is a presentation target.

The paired desktop captures show both OpenPW pulses for each confirmation
and ordinary actor color throughout right-click cancellation. The candidate
worker entered `GatherBerries` after release. The selected PowerMan stayed
idle during cancellation and entered `AttackMoveActivity` after confirmation.
The candidate screen captures omit the hardware cursor. The focused fixture
checks the cursor branch and exact order payload in both control styles.

The lane receipt identifies the verified stock copy, probe, captures and
engine build and records the focused fixture command.

## Combined Wave 2 offline check (tick 1611)

The stock observations and paired captures above come from the earlier
staging lane. The combined fork at `7428281a` uses OpenRA `c544bb83`.
Pass `--wave2-engine-inventory` with the tick 1608 inventory to select that
engine profile. The runner verifies the inventory and every listed file
before using those binaries. Without the option it uses the original
`a539bcd5` profile. Both profiles verify the retained CompileMod recipe.

The tick 1608 inventory contains binaries and no GLSL directory. The
combined profile creates two empty shader files in the fixture output.
The renderer reads them during initialization and the Null backend ignores
their contents. The focused check inspects the constructed renderables
and submitted orders. Pixel output on the combined build remains part of
paired desktop acceptance.
